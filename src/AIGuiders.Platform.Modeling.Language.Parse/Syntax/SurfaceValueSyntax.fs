namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System

/// <summary>First-class typed right-hand-side expression of a `key = value` property assignment.</summary>
[<RequireQualifiedAccess>]
type PropertyValueSyntax =
    | Member of path: DotSyntax
    | StringLiteral of value: string
    | Boolean of value: bool
    | Integer of value: int64
    | Decimal of value: decimal
    | DomainLiteral of kind: string * text: string
    | Range of fromBound: PropertyValueSyntax * toBound: PropertyValueSyntax
    | Call of target: DotSyntax * args: PropertyValueSyntax[]
    | BracketList of items: PropertyValueSyntax[]
    | CommaList of items: PropertyValueSyntax[]
    | Aliased of value: PropertyValueSyntax * title: string
    | Raw of text: string

    member this.Text =
        match this with
        | PropertyValueSyntax.Member d -> d.Text
        | PropertyValueSyntax.StringLiteral s -> s
        | PropertyValueSyntax.Boolean b -> if b then "true" else "false"
        | PropertyValueSyntax.Integer i -> string i
        | PropertyValueSyntax.Decimal m -> string m
        | PropertyValueSyntax.DomainLiteral(_, t) -> t
        | PropertyValueSyntax.Range(a, b) -> $"{a.Text}..{b.Text}"
        | PropertyValueSyntax.Call(t, args) ->
            let argStr = args |> Array.map (fun x -> x.Text) |> String.concat ", "
            $"{t.Text}({argStr})"
        | PropertyValueSyntax.BracketList items ->
            let inner = items |> Array.map (fun x -> x.Text) |> String.concat ", "
            $"[{inner}]"
        | PropertyValueSyntax.CommaList items ->
            items |> Array.map (fun x -> x.Text) |> String.concat ", "
        | PropertyValueSyntax.Aliased(v, title) -> $"{v.Text} as \"{title}\""
        | PropertyValueSyntax.Raw t -> t

[<RequireQualifiedAccess>]
type ModuleDirective =
    | Module of kind: string * identifier: string

    member this.Kind =
        match this with
        | ModuleDirective.Module(kind, _) -> kind

    member this.Identifier =
        match this with
        | ModuleDirective.Module(_, id) -> id

[<RequireQualifiedAccess>]
type BlockOpener =
    | Named of keyword: string * identifier: string
    | Anonymous of keyword: string

    member this.Keyword =
        match this with
        | BlockOpener.Named(kw, _) -> kw
        | BlockOpener.Anonymous kw -> kw

    member this.Identifier =
        match this with
        | BlockOpener.Named(_, id) -> Some id
        | BlockOpener.Anonymous _ -> None

[<RequireQualifiedAccess>]
type TableRowKind =
    | Header of columns: string[]
    | Separator
    | Row of attributes: Map<string, string>
