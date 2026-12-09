namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Domain-neutral typed syntax tree for L(Sigma) block surfaces.
[<RequireQualifiedAccess>]
type SurfaceAstNode =
    | CompilationUnit of CompilationUnitSyntax
    | ModuleDeclaration of ModuleDeclarationSyntax
    | BlockDeclaration of BlockDeclarationSyntax
    | EndBlock of EndBlockSyntax
    | Line of LineSyntax
    | BlankLine of BlankLineSyntax
    | ImportDeclaration of ImportDeclarationSyntax
    | PropertyAssignment of PropertySyntax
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
    | PropertyAssignment = 7
    | TableRowDeclaration = 8
    | CustomNode = 9
