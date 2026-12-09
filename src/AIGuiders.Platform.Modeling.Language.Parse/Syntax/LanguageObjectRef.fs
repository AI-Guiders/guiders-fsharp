namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>First-class structural kind of a language object addressed in `texts`, documentation, or dotted expressions (ADR-0130 / ADR-0142), parameterized by L(Sigma).</summary>
[<RequireQualifiedAccess>]
type LanguageObjectKind =
    | Module of kind: string
    | Block of keyword: string
    | Type
    | Field
    | View
    | Rule
    | Port
    | Property
    | Clause
    | Operator
    | Subgrammar
    | Unit
    | Row
    | Custom of kind: string

module LanguageObjectKind =

    let toKeyword (kind: LanguageObjectKind) : string =
        match kind with
        | LanguageObjectKind.Module m -> $"module {m.Trim().ToLowerInvariant()}"
        | LanguageObjectKind.Block b -> b.Trim().ToLowerInvariant()
        | LanguageObjectKind.Type -> "type"
        | LanguageObjectKind.Field -> "field"
        | LanguageObjectKind.View -> "view"
        | LanguageObjectKind.Rule -> "rule"
        | LanguageObjectKind.Port -> "port"
        | LanguageObjectKind.Property -> "property"
        | LanguageObjectKind.Clause -> "clause"
        | LanguageObjectKind.Operator -> "operator"
        | LanguageObjectKind.Subgrammar -> "subgrammar"
        | LanguageObjectKind.Unit -> "unit"
        | LanguageObjectKind.Row -> "row"
        | LanguageObjectKind.Custom c -> c.Trim().ToLowerInvariant()

    let toShortKeyword (kind: LanguageObjectKind) : string =
        match kind with
        | LanguageObjectKind.Module m -> m.Trim().ToLowerInvariant()
        | _ -> toKeyword kind

    let isNavigableSymbol (kind: LanguageObjectKind) : bool =
        match kind with
        | LanguageObjectKind.Clause
        | LanguageObjectKind.Property
        | LanguageObjectKind.Field
        | LanguageObjectKind.Port
        | LanguageObjectKind.Row -> false
        | _ -> true

    let tryParseWith (alphabet: LanguageAlphabet) (raw: string) : LanguageObjectKind option =
        let tokens =
            Lexer.tokenize alphabet raw
            |> Seq.filter (fun t -> t.Kind <> TokenKind.Newline && t.Kind <> TokenKind.Eof)
            |> Seq.map (fun t -> t.Value.ToLowerInvariant())
            |> Seq.toList

        match tokens with
        | [ "module"; kw ] ->
            Some(LanguageObjectKind.Module kw)
        | [ trimmed ] ->
            match trimmed with
            | "type" -> Some LanguageObjectKind.Type
            | "field" | "column" -> Some LanguageObjectKind.Field
            | "view" -> Some LanguageObjectKind.View
            | "rule" | "checker" -> Some LanguageObjectKind.Rule
            | "port" -> Some LanguageObjectKind.Port
            | "property" | "param" -> Some LanguageObjectKind.Property
            | "clause" -> Some LanguageObjectKind.Clause
            | "operator" -> Some LanguageObjectKind.Operator
            | "subgrammar" -> Some LanguageObjectKind.Subgrammar
            | "unit" -> Some LanguageObjectKind.Unit
            | "row" -> Some LanguageObjectKind.Row
            | other when LanguageAlphabet.isModuleKeyword alphabet other ->
                Some(LanguageObjectKind.Module other)
            | other when LanguageAlphabet.isBlockKeyword alphabet other ->
                Some(LanguageObjectKind.Block other)
            | _ -> None
        | _ -> None

    let tryParse (raw: string) : LanguageObjectKind option =
        tryParseWith (LanguageAlphabet.empty "ref") raw

    let ofRawKindWith (alphabet: LanguageAlphabet) (raw: string) : LanguageObjectKind =
        match tryParseWith alphabet raw with
        | Some k -> k
        | None ->
            let norm = raw.Trim().ToLowerInvariant()
            if LanguageAlphabet.isBlockKeyword alphabet norm then
                LanguageObjectKind.Block norm
            elif LanguageAlphabet.isModuleKeyword alphabet norm then
                LanguageObjectKind.Module norm
            else
                LanguageObjectKind.Custom norm

    let ofRawKind (raw: string) : LanguageObjectKind =
        ofRawKindWith (LanguageAlphabet.empty "ref") raw

/// <summary>Typed reference to a language object (`<kind>.<path>` or `<path>`), built directly from <see cref="DotSyntax"/>
/// with built-in case-insensitive equality and comparison across F# and C# (ADR-0142).</summary>
[<CustomEquality; CustomComparison>]
type LanguageObjectRef =
    { Kind: LanguageObjectKind option
      Path: DotSyntax }

    member this.LeafName = this.Path.MemberName

    member this.CanonicalKey : string =
        let p = this.Path.Text.ToLowerInvariant()
        match this.Kind with
        | Some k -> $"{(LanguageObjectKind.toShortKeyword k).ToLowerInvariant()}.{p}"
        | None -> p

    override this.ToString() =
        match this.Kind with
        | Some k -> $"{LanguageObjectKind.toShortKeyword k}.{this.Path.Text}"
        | None -> this.Path.Text

    override this.GetHashCode() =
        StringComparer.OrdinalIgnoreCase.GetHashCode(this.CanonicalKey)

    override this.Equals(obj: obj) =
        match obj with
        | :? LanguageObjectRef as other ->
            StringComparer.OrdinalIgnoreCase.Equals(this.CanonicalKey, other.CanonicalKey)
        | _ -> false

    interface IEquatable<LanguageObjectRef> with
        member this.Equals(other: LanguageObjectRef) =
            StringComparer.OrdinalIgnoreCase.Equals(this.CanonicalKey, other.CanonicalKey)

    interface IComparable<LanguageObjectRef> with
        member this.CompareTo(other: LanguageObjectRef) =
            StringComparer.OrdinalIgnoreCase.Compare(this.CanonicalKey, other.CanonicalKey)

    interface IComparable with
        member this.CompareTo(obj: obj) =
            match obj with
            | :? LanguageObjectRef as other ->
                StringComparer.OrdinalIgnoreCase.Compare(this.CanonicalKey, other.CanonicalKey)
            | _ -> 1

module LanguageObjectRef =

    let create (kind: LanguageObjectKind option) (path: DotSyntax) : LanguageObjectRef =
        { Kind = kind; Path = path }

    let ofKindAndId (kind: LanguageObjectKind) (id: string) : LanguageObjectRef =
        { Kind = Some kind; Path = DotSyntax.parse id }

    let ofId (id: string) : LanguageObjectRef =
        { Kind = None; Path = DotSyntax.parse id }

    let ofDotSyntaxWith (alphabet: LanguageAlphabet) (dot: DotSyntax) : LanguageObjectRef =
        match dot.Segments with
        | [||] -> { Kind = None; Path = DotSyntax.Ident "" }
        | [| single |] -> { Kind = None; Path = DotSyntax.Ident single }
        | segs ->
            match LanguageObjectKind.tryParseWith alphabet segs.[0] with
            | Some kind -> { Kind = Some kind; Path = DotSyntax.ofSegments segs.[1..] }
            | None -> { Kind = None; Path = dot }

    let ofDotSyntax (dot: DotSyntax) : LanguageObjectRef =
        ofDotSyntaxWith (LanguageAlphabet.empty "ref") dot

    let parseWith (alphabet: LanguageAlphabet) (raw: string) : LanguageObjectRef =
        ofDotSyntaxWith alphabet (DotSyntax.parse raw)

    let parse (raw: string) : LanguageObjectRef =
        parseWith (LanguageAlphabet.empty "ref") raw

type LanguageObjectRef with
    static member op_Implicit(raw: string) : LanguageObjectRef =
        LanguageObjectRef.parse raw
