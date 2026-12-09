namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>Nominal UDT registry with structural equality and recursive flattening.</summary>
type TypeCatalog =
    { Definitions: IReadOnlyDictionary<string, RowTypeDef> }

[<RequireQualifiedAccess>]
type TypePathSegment = Field of name: string

type FlatRowField =
    { Path: string
      Kind: SchemaPrimitive
      Optional: bool
      Format: string option
      Label: string option }

module TypeCatalog =

    let empty =
        { Definitions = Map.empty :> IReadOnlyDictionary<_, _> }

    let ofDefinitions (defs: seq<RowTypeDef>) =
        let map = Dictionary<string, RowTypeDef>(StringComparer.OrdinalIgnoreCase)

        for def in defs do
            if String.IsNullOrWhiteSpace def.Name then
                invalidArg "defs" "Type name is required."

            if map.ContainsKey def.Name then
                raise (LanguageParseException($"Duplicate type '{def.Name}'."))

            map.[def.Name] <- def

        { Definitions = map :> IReadOnlyDictionary<_, _> }

    let tryGet (catalog: TypeCatalog) (typeName: string) =
        match catalog.Definitions.TryGetValue typeName with
        | true, def -> Some def
        | false, _ -> None

    let rowTypesStructurallyEqual (left: RowTypeDef) (right: RowTypeDef) =
        let fieldKey (field: RowFieldDef) =
            (field.Name.ToLowerInvariant(), field.Optional, field.Type)

        let leftFields = left.Fields |> Array.map fieldKey |> Set.ofArray
        let rightFields = right.Fields |> Array.map fieldKey |> Set.ofArray
        Set.count leftFields = left.Fields.Length
        && Set.count rightFields = right.Fields.Length
        && leftFields = rightFields

    let withInferred
        (sourceLabel: string)
        (inferred: seq<RowTypeDef>)
        (catalog: TypeCatalog)
        : TypeCatalog =
        let map = Dictionary<string, RowTypeDef>(catalog.Definitions, StringComparer.OrdinalIgnoreCase)

        for def in inferred do
            match map.TryGetValue def.Name with
            | true, existing when not (rowTypesStructurallyEqual existing def) ->
                raise (
                    LanguageParseException(
                        $"{sourceLabel}: inferred row type '{def.Name}' collides with a declared type of a different structure."))
            | true, _ -> ()
            | false, _ -> map.[def.Name] <- def

        { Definitions = map :> IReadOnlyDictionary<string, RowTypeDef> }

    let rec private visitType
        (catalog: TypeCatalog)
        (visiting: HashSet<string>)
        (typeName: string)
        (fieldPath: string)
        (optional: bool)
        (format: string option)
        (label: string option)
        (schemaType: SchemaType)
        (acc: FlatRowField list)
        =
        match schemaType with
        | SchemaType.Primitive kind ->
            { Path = fieldPath
              Kind = kind
              Optional = optional
              Format = format
              Label = label } :: acc

        | SchemaType.FixedArray(element, length) ->
            let mutable fields = acc

            for index in 0 .. length - 1 do
                let segment = $"{fieldPath}_{index}"

                fields <-
                    { Path = segment
                      Kind = element
                      Optional = optional
                      Format = format
                      Label = label }
                    :: fields

            fields

        | SchemaType.Named nested ->
            if visiting.Contains nested then
                raise (LanguageParseException($"Cyclic type reference involving '{nested}'."))

            match tryGet catalog nested with
            | None -> raise (LanguageParseException($"Unknown type '{nested}' (referenced from '{typeName}')."))
            | Some nestedDef ->
                visiting.Add nested |> ignore

                let mutable fields = acc

                for field in nestedDef.Fields do
                    let childPath =
                        if String.IsNullOrEmpty fieldPath then field.Name
                        else $"{fieldPath}.{field.Name}"

                    fields <-
                        visitType catalog visiting nested childPath field.Optional field.Format field.Label field.Type fields

                visiting.Remove nested |> ignore
                fields

    let flattenRowType (catalog: TypeCatalog) (typeName: string) =
        match tryGet catalog typeName with
        | None -> Result.Error $"Row type '{typeName}' is not defined."
        | Some def ->
            let visiting = HashSet<string>(StringComparer.OrdinalIgnoreCase)
            visiting.Add def.Name |> ignore
            let fields = List<FlatRowField>()

            for field in def.Fields do
                visitType catalog visiting def.Name field.Name field.Optional field.Format field.Label field.Type []
                |> List.iter (fun flat -> fields.Add flat)

            if fields.Count = 0 then
                Result.Error $"Type '{typeName}' has no primitive fields."
            else
                Result.Ok(fields |> Seq.toList)

    let validate (catalog: TypeCatalog) =
        let errors = ResizeArray<string>()

        for KeyValue(typeName, _) in catalog.Definitions do
            try
                match flattenRowType catalog typeName with
                | Result.Ok _ -> ()
                | Result.Error message -> errors.Add($"{typeName}: {message}")
            with :? LanguageParseException as ex ->
                errors.Add($"{typeName}: {ex.Message}")

        for lawError in TypeInvariantLaws.validate catalog.Definitions do
            errors.Add(lawError)

        if errors.Count = 0 then Result.Ok() else Result.Error(errors |> Seq.toList)

    let tryResolveFieldPath (catalog: TypeCatalog) (rowTypeName: string) (path: string) =
        if String.IsNullOrWhiteSpace path then
            None
        else
            let segments = PipeTable.splitDotSegments path

            let rec walk (currentType: string) (index: int) =
                if index >= segments.Length then
                    Some currentType
                else
                    match tryGet catalog currentType with
                    | None -> None
                    | Some def ->
                        let segment = segments.[index]

                        match def.Fields |> Array.tryFind (fun f -> String.Equals(f.Name, segment, StringComparison.OrdinalIgnoreCase)) with
                        | None -> None
                        | Some field ->
                            match field.Type with
                            | SchemaType.Named next -> walk next (index + 1)
                            | SchemaType.Primitive _
                            | SchemaType.FixedArray _ ->
                                if index = segments.Length - 1 then Some currentType else None

            walk rowTypeName 0

    let portTypesCompatible (left: PortType) (right: PortType) =
        match left, right with
        | PortType.Stream a, PortType.Stream b -> String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        | PortType.Scalar a, PortType.Scalar b -> String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        | _ -> false
