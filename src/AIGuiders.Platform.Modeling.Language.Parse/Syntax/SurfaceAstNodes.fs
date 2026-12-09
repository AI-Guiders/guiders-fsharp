namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Domain-neutral typed syntax tree for L(Sigma) block and flow surfaces.
[<RequireQualifiedAccess>]
type SurfaceAstNode =
    | CompilationUnit of CompilationUnitSyntax
    | ModuleDeclaration of ModuleDeclarationSyntax
    | BlockDeclaration of BlockDeclarationSyntax
    | EndBlock of EndBlockSyntax
    | Line of LineSyntax
    | BlankLine of BlankLineSyntax
    | ImportDeclaration of ImportDeclarationSyntax
    | TypeFieldDeclaration of TypeFieldSyntax
    | PropertyAssignment of PropertySyntax
    | PortDeclaration of PortDeclarationSyntax
    | FlowLinkDeclaration of FlowLinkSyntax
    | ClauseDeclaration of ClauseSyntax
    | TableRowDeclaration of TableRowSyntax
    | CustomNode of CustomNodeSyntax

and CompilationUnitSyntax =
    { Id: NodeId
      Span: TextSpan
      Members: SurfaceAstNode[] }

and ModuleDeclarationSyntax =
    { Id: NodeId
      Span: TextSpan
      Directive: ModuleDirective
      HeaderSpan: TextSpan
      Tokens: SyntaxToken[]
      Members: SurfaceAstNode[] }

and BlockDeclarationSyntax =
    { Id: NodeId
      Span: TextSpan
      Opener: BlockOpener
      Bodyless: bool
      HeaderSpan: TextSpan
      Tokens: SyntaxToken[]
      Members: SurfaceAstNode[] }

and EndBlockSyntax =
    { Id: NodeId
      Span: TextSpan
      EndKeyword: string
      EndId: string option
      Tokens: SyntaxToken[] }

and LineSyntax =
    { Id: NodeId
      Span: TextSpan
      Tokens: SyntaxToken[] }

and BlankLineSyntax = { Id: NodeId; Span: TextSpan }

and ImportDeclarationSyntax =
    { Id: NodeId
      Span: TextSpan
      Keyword: string
      Kind: string option
      ImportDef: ImportKindDefinition option
      TargetPath: DotSyntax
      Target: string
      Alias: string option
      Tokens: SyntaxToken[] }

and TypeFieldSyntax =
    { Id: NodeId
      Span: TextSpan
      Optional: bool
      FieldType: SchemaType
      FieldPath: DotSyntax
      FieldName: string
      Tokens: SyntaxToken[] }

and PropertySyntax =
    { Id: NodeId
      Span: TextSpan
      KeyPath: DotSyntax
      Key: string
      Value: PropertyValueSyntax
      ValueText: string
      KeyTokens: SyntaxToken[]
      EqualsToken: SyntaxToken
      ValueTokens: SyntaxToken[]
      Tokens: SyntaxToken[] }

    member this.Operator : Operator =
        this.EqualsToken.Operator |> Option.defaultValue Operator.eq

and PortDeclRole =
    | PortInput
    | PortOutput
    | PortParam

and PortDeclarationSyntax =
    { Id: NodeId
      Span: TextSpan
      Role: PortDeclRole
      PortShape: PortShapeSyntax option
      PortName: string
      ValueType: string option
      DefaultValue: string option
      ColumnBinding: string option
      Tokens: SyntaxToken[] }

and FlowLinkSyntax =
    { Id: NodeId
      Span: TextSpan
      Source: FlowEndpointSyntax
      Target: FlowEndpointSyntax
      FromPath: DotSyntax
      FromNode: string
      FromPort: string option
      ToPath: DotSyntax
      ToNode: string
      ToPort: string option
      Tokens: SyntaxToken[] }

    member this.Operator : Operator =
        this.Tokens
        |> Array.tryPick (fun t ->
            match t.Operator with
            | Some op when Operator.isFlowArrow op -> Some op
            | _ -> None)
        |> Option.defaultValue Operator.flowArrow

and ClauseSyntax =
    { Id: NodeId
      Span: TextSpan
      Kind: ClauseKind
      Tokens: SyntaxToken[] }

and TableRowSyntax =
    { Id: NodeId
      Span: TextSpan
      Kind: TableRowKind
      Cells: string[]
      Tokens: SyntaxToken[] }

and CustomNodeSyntax =
    { Id: NodeId
      Span: TextSpan
      Kind: string
      Payload: obj
      OutlineLabel: string
      Tokens: SyntaxToken[] }

[<CLIMutable>]
type ParseTree =
    { AlphabetName: string
      Text: string
      Root: SurfaceAstNode
      Tokens: SyntaxToken[] }

type SurfaceAstNodeKind =
    | CompilationUnit = 0
    | ModuleDeclaration = 1
    | BlockDeclaration = 2
    | EndBlock = 3
    | Line = 4
    | BlankLine = 5
    | ImportDeclaration = 6
    | TypeFieldDeclaration = 7
    | PropertyAssignment = 8
    | PortDeclaration = 9
    | FlowLinkDeclaration = 10
    | ClauseDeclaration = 11
    | TableRowDeclaration = 12
    | CustomNode = 13
