namespace AIGuiders.Platform.Modeling.Language.Parse.Core

/// <summary>Canonical schema primitives.</summary>
type SchemaPrimitive =
    | Bool
    | Int
    | Decimal
    | String
    | Duration
    | Date
    | Time
    | DateTime

/// <summary>Value types on fields and ports.</summary>
[<RequireQualifiedAccess>]
type SchemaType =
    | Primitive of SchemaPrimitive
    | Named of typeName: string
    | FixedArray of element: SchemaPrimitive * length: int

/// <summary>Data-flow port types — <c>stream</c> / <c>scalar</c> surface.</summary>
[<RequireQualifiedAccess>]
type PortType =
    | Stream of rowTypeName: string
    | Scalar of valueTypeName: string

    static member Rows name = PortType.Stream name

[<CLIMutable>]
type RowFieldDef =
    { Name: string
      Type: SchemaType
      Optional: bool
      Format: string option
      Label: string option }

module RowFieldDef =
    let create (name: string) (schemaType: SchemaType) (optional: bool) : RowFieldDef =
        { Name = name
          Type = schemaType
          Optional = optional
          Format = None
          Label = None }

    let withMetadata (format: string option) (label: string option) (field: RowFieldDef) : RowFieldDef =
        { field with
            Format = format |> Option.orElse field.Format
            Label = label |> Option.orElse field.Label }

[<CLIMutable>]
type RowTypeOrigin =
    { UnitId: string
      Namespace: string option
      AssemblyName: string }

module RowTypeOrigin =

    let defaultOrigin =
        { UnitId = "default"
          Namespace = None
          AssemblyName = "Schema.default" }

    let create (unitId: string) (ns: string option) : RowTypeOrigin =
        let cleanId =
            if System.String.IsNullOrWhiteSpace unitId then
                "default"
            else
                unitId.Trim()
        { UnitId = cleanId
          Namespace = ns |> Option.filter (fun s -> not (System.String.IsNullOrWhiteSpace s))
          AssemblyName = $"Schema.{cleanId}" }

/// <summary>UDT / aggregate <c>type … end type</c> (ADR-0079 / ADR-0141).</summary>
[<CLIMutable>]
type RowTypeDef =
    { Name: string
      Fields: RowFieldDef[] }

module RowTypeDef =

    let private originsByRef = System.Runtime.CompilerServices.ConditionalWeakTable<RowTypeDef, RowTypeOrigin>()
    let private originsByName = System.Collections.Concurrent.ConcurrentDictionary<string, RowTypeOrigin>(System.StringComparer.OrdinalIgnoreCase)

    let withOrigin (unitId: string) (ns: string option) (def: RowTypeDef) : RowTypeDef =
        let origin = RowTypeOrigin.create unitId ns
        originsByRef.Remove(def) |> ignore
        originsByRef.Add(def, origin)
        if not (System.String.IsNullOrWhiteSpace def.Name) then
            originsByName.[def.Name] <- origin
        def

    let originOf (def: RowTypeDef) : RowTypeOrigin =
        match originsByRef.TryGetValue(def) with
        | true, o -> o
        | false, _ ->
            match originsByName.TryGetValue(def.Name) with
            | true, o -> o
            | false, _ -> RowTypeOrigin.defaultOrigin

type RowTypeDef with
    member this.Origin : RowTypeOrigin = RowTypeDef.originOf this

module SchemaPrimitive =
    let tryParseFieldKeyword (name: string) =
        match name with
        | "bool" -> Some SchemaPrimitive.Bool
        | "int" -> Some SchemaPrimitive.Int
        | "decimal" -> Some SchemaPrimitive.Decimal
        | "string" -> Some SchemaPrimitive.String
        | "duration" -> Some SchemaPrimitive.Duration
        | "date" -> Some SchemaPrimitive.Date
        | "time" -> Some SchemaPrimitive.Time
        | "datetime" -> Some SchemaPrimitive.DateTime
        | _ -> None

    let tryParse (name: string) =
        tryParseFieldKeyword (name.ToLowerInvariant())

    let toString (primitive: SchemaPrimitive) =
        match primitive with
        | SchemaPrimitive.Bool -> "bool"
        | SchemaPrimitive.Int -> "int"
        | SchemaPrimitive.Decimal -> "decimal"
        | SchemaPrimitive.String -> "string"
        | SchemaPrimitive.Duration -> "duration"
        | SchemaPrimitive.Date -> "date"
        | SchemaPrimitive.Time -> "time"
        | SchemaPrimitive.DateTime -> "datetime"

module SchemaType =
    let primitive kind = SchemaType.Primitive kind

    let isRows (_: SchemaType) = false

    let describe (schemaType: SchemaType) =
        match schemaType with
        | SchemaType.Primitive p -> SchemaPrimitive.toString p
        | SchemaType.Named name -> name
        | SchemaType.FixedArray(element, length) -> $"array {SchemaPrimitive.toString element} {length}"
