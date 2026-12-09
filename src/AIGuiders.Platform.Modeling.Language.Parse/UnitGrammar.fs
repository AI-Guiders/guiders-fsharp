namespace AIGuiders.Platform.Modeling.Language.Parse

open System
open System.IO
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>Unified container and unit grammar over <see cref="SurfaceAstNode"/>.</summary>
module UnitGrammar =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    type ContainerView =
        { Properties: PropertySyntax[]
          Clauses: ClauseSyntax[]
          Blocks: BlockDeclarationSyntax[]
          CustomNodes: CustomNodeSyntax[]
          TableRows: TableRowSyntax[]
          FlowLinks: FlowLinkSyntax[]
          TypeFields: TypeFieldSyntax[]
          Ports: PortDeclarationSyntax[]
          Body: SurfaceAstNode[] }

    type UnitEnvelope =
        { Kind: string
          Id: string
          Namespace: string option
          Imports: ImportDeclarationSyntax[]
          Body: SurfaceAstNode[]
          View: ContainerView
          ModuleNode: ModuleDeclarationSyntax }

    let view (members: SurfaceAstNode[]) : ContainerView =
        let properties = ResizeArray<PropertySyntax>()
        let clauses = ResizeArray<ClauseSyntax>()
        let blocks = ResizeArray<BlockDeclarationSyntax>()
        let customNodes = ResizeArray<CustomNodeSyntax>()
        let tableRows = ResizeArray<TableRowSyntax>()
        let flowLinks = ResizeArray<FlowLinkSyntax>()
        let typeFields = ResizeArray<TypeFieldSyntax>()
        let ports = ResizeArray<PortDeclarationSyntax>()
        let body = ResizeArray<SurfaceAstNode>()

        for node in members do
            match node with
            | SurfaceAstNode.BlankLine _
            | SurfaceAstNode.EndBlock _ -> ()
            | n when SurfaceAst.isTrivia n -> ()
            | SurfaceAstNode.PropertyAssignment p ->
                properties.Add p
                body.Add node
            | SurfaceAstNode.ClauseDeclaration c ->
                clauses.Add c
                body.Add node
            | SurfaceAstNode.BlockDeclaration b ->
                blocks.Add b
                body.Add node
            | SurfaceAstNode.CustomNode cn ->
                customNodes.Add cn
                body.Add node
            | SurfaceAstNode.TableRowDeclaration t ->
                tableRows.Add t
                body.Add node
            | SurfaceAstNode.FlowLinkDeclaration l ->
                flowLinks.Add l
                body.Add node
            | SurfaceAstNode.TypeFieldDeclaration f ->
                typeFields.Add f
                body.Add node
            | SurfaceAstNode.PortDeclaration p ->
                ports.Add p
                body.Add node
            | other ->
                body.Add other

        { Properties = properties.ToArray()
          Clauses = clauses.ToArray()
          Blocks = blocks.ToArray()
          CustomNodes = customNodes.ToArray()
          TableRows = tableRows.ToArray()
          FlowLinks = flowLinks.ToArray()
          TypeFields = typeFields.ToArray()
          Ports = ports.ToArray()
          Body = body.ToArray() }

    let unwrapOptionalBlock (keyword: string) (members: SurfaceAstNode[]) : SurfaceAstNode[] =
        members
        |> Array.collect (function
            | SurfaceAstNode.BlockDeclaration b when
                b.Opener.Identifier.IsNone && eqCI b.Opener.Keyword keyword ->
                b.Members
            | other -> [| other |])

    let private buildEnvelope (alphabet: LanguageAlphabet) (m: ModuleDeclarationSyntax) : UnitEnvelope =
        let actualKind = m.Directive.Kind
        let id = m.Directive.Identifier
        if String.IsNullOrWhiteSpace id then
            raise (LanguageUnitHeaderException($"'module {actualKind}' requires an identifier.", m.Span.Start))

        let mutable ns: string option = None
        let imports = ResizeArray<ImportDeclarationSyntax>()
        let body = ResizeArray<SurfaceAstNode>()

        for child in m.Members do
            match child with
            | SurfaceAstNode.ClauseDeclaration c ->
                match c.Kind with
                | ClauseKind.NamespaceClause n ->
                    if ns.IsNone then
                        ns <- Some n
                | _ -> body.Add child
            | SurfaceAstNode.ImportDeclaration imp ->
                imports.Add imp
            | SurfaceAstNode.BlockDeclaration b when
                (match b.Opener with
                 | BlockOpener.Named(kw, _) -> eqCI kw "import"
                 | _ -> false) ->
                let nsTarget =
                    match b.Opener with
                    | BlockOpener.Named(_, nsName) -> nsName
                    | _ -> ""
                for memberNode in b.Members do
                    match memberNode with
                    | SurfaceAstNode.PropertyAssignment p ->
                        imports.Add(
                            { Id = p.Id
                              Span = p.Span
                              Keyword = "import"
                              Kind = Some p.Key
                              ImportDef = UnitManifest.tryFindByImportKeyword alphabet.Units p.Key
                              TargetPath = DotSyntax.parse nsTarget
                              Target = nsTarget
                              Alias = Some p.ValueText
                              Tokens = p.Tokens }
                        )
                    | SurfaceAstNode.Line l ->
                        let identTokens =
                            l.Tokens
                            |> Array.filter (fun t -> t.LexKind = TokenKind.Ident)
                        if identTokens.Length >= 1 then
                            let k = identTokens.[0].Text
                            imports.Add(
                                { Id = l.Id
                                  Span = l.Span
                                  Keyword = "import"
                                  Kind = Some k
                                  ImportDef = UnitManifest.tryFindByImportKeyword alphabet.Units k
                                  TargetPath = DotSyntax.parse nsTarget
                                  Target = nsTarget
                                  Alias = None
                                  Tokens = l.Tokens }
                            )
                    | _ -> ()
            | SurfaceAstNode.BlankLine _
            | SurfaceAstNode.EndBlock _ -> ()
            | c when SurfaceAst.isTrivia c -> ()
            | other -> body.Add other

        let bodyArr = body.ToArray()

        { Kind = actualKind
          Id = id
          Namespace = ns
          Imports = imports.ToArray()
          Body = bodyArr
          View = view bodyArr
          ModuleNode = m }

    let tryUnwrapAny (alphabet: LanguageAlphabet) (root: SurfaceAstNode) : UnitEnvelope option =
        SurfaceAst.descendants root
        |> Seq.tryPick (function
            | SurfaceAstNode.ModuleDeclaration m -> Some(buildEnvelope alphabet m)
            | _ -> None)

    let unwrap (alphabet: LanguageAlphabet) (expectedKind: string) (root: SurfaceAstNode) : UnitEnvelope =
        match tryUnwrapAny alphabet root with
        | None ->
            raise (LanguageUnitHeaderException($"Module requires 'module {expectedKind} <id>'."))
        | Some env ->
            if eqCI expectedKind env.Kind then
                env
            else
                raise (
                    LanguageUnitHeaderException(
                        $"Expected 'module {expectedKind} <id>', got 'module {env.Kind} {env.Id}'.",
                        env.ModuleNode.Span.Start))

    let tryUnwrap (alphabet: LanguageAlphabet) (expectedKind: string) (root: SurfaceAstNode) : UnitEnvelope option =
        try
            Some(unwrap alphabet expectedKind root)
        with _ ->
            None

    let parseUnitWithGrammars
        (grammars: LineGrammarDescriptor list)
        (alphabet: LanguageAlphabet)
        (expectedKind: string)
        (project: UnitEnvelope -> 'T)
        (text: string)
        : 'T =
        if String.IsNullOrWhiteSpace text then
            invalidArg "text" $"{expectedKind} module text is required."
        let tree = SurfaceSyntax.parseWithGrammars grammars alphabet text
        let env = unwrap alphabet expectedKind tree.Root
        project env

    let parseUnit (alphabet: LanguageAlphabet) (expectedKind: string) (project: UnitEnvelope -> 'T) (text: string) : 'T =
        parseUnitWithGrammars (Wave2LineGrammars.standard alphabet.ControlKeywords) alphabet expectedKind project text

    let parseUnitFileWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (expectedKind: string)
        (project: UnitEnvelope -> 'T)
        (path: string)
        : 'T =
        match source.TryReadText path with
        | None -> raise (FileNotFoundException($"{expectedKind} file not found.", path))
        | Some text -> parseUnit alphabet expectedKind project text

    let parseUnitFile (alphabet: LanguageAlphabet) (expectedKind: string) (project: UnitEnvelope -> 'T) (path: string) : 'T =
        parseUnitFileWithSource (LanguageWorkspaceSource.active ()) alphabet expectedKind project path
