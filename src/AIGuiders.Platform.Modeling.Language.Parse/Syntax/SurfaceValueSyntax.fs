namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System

/// <summary>Port selector inside brackets `[port]` or `[innerNode.port]` on a flow arrow endpoint.</summary>
[<RequireQualifiedAccess>]
type PortSelectorSyntax =
    | Port of name: string
    | QualifiedPort of innerNode: string * portName: string

    member this.RawText =
        match this with
        | PortSelectorSyntax.Port name -> name
        | PortSelectorSyntax.QualifiedPort(n, p) -> $"{n}.{p}"

module PortSelectorSyntax =

    let parse (raw: string) : PortSelectorSyntax =
        match DotSyntax.parse raw with
        | DotSyntax.Member(DotSyntax.Ident node, port) -> PortSelectorSyntax.QualifiedPort(node, port)
        | d -> PortSelectorSyntax.Port d.Text

/// <summary>Typed endpoint of a flow arrow (`Source -> Target`).</summary>
type FlowEndpointSyntax =
    { Path: DotSyntax
      Port: PortSelectorSyntax option }

module FlowEndpointSyntax =

    let create (rawNode: string) (rawPort: string option) : FlowEndpointSyntax =
        let path = DotSyntax.parse rawNode
        { Path = path
          Port = rawPort |> Option.map PortSelectorSyntax.parse }

[<RequireQualifiedAccess>]
type PortShapeSyntax =
    | Stream
    | Scalar

[<RequireQualifiedAccess>]
type PortDirection =
    | Input
    | Output

[<RequireQualifiedAccess>]
type ProviderBindingSyntax =
    | Infer
    | Named of id: string

/// <summary>Positional clause family for directive lines without `=` assignment.</summary>
[<RequireQualifiedAccess>]
type ClauseKind =
    | NamespaceClause of name: string
    | ScopeClause of scope: string
    | UseProviderClause of provider: ProviderBindingSyntax
    | UsePresetClause of target: string
    | UseClause of kind: string * target: string
    | DefaultPortClause of direction: PortDirection * portName: string
    | DirectiveClause of keyword: string * args: string[]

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
