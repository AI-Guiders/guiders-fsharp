namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Formatting
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Context passed to a registered surface line-grammar plugin.
type LineGrammarContext =
    { Alphabet: LanguageAlphabet
      ContainerOpener: BlockOpener option
      ExistingTableHeader: string[] option
      NodeId: NodeId
      Span: TextSpan
      RawTokens: Token list
      SyntaxTokens: SyntaxToken[] }

type LineGrammarDescriptor =
    { Id: string
      TryParse: LineGrammarContext -> SurfaceAstNode option }

/// Single SSOT entry: lex once with Sigma -> span-preserving <see cref="ParseTree"/>.
module SurfaceSyntax =

    [<RequireQualifiedAccess>]
    type private NodePayload =
        | CompilationUnit
        | Module of directive: ModuleDirective
        | Block of opener: BlockOpener * bodyless: bool
        | End of endKeyword: string * endId: string option
        | Import of keyword: string * kind: string option * target: string * alias: string option
        | Property of key: string * valueText: string * keyTokens: SyntaxToken[] * eqToken: SyntaxToken * valueTokens: SyntaxToken[]
        | TableRow of kind: TableRowKind * cells: string[]
        | CustomNode of node: SurfaceAstNode
        | Line
        | BlankLine

    type private MutableNode =
        { Payload: NodePayload
          Id: NodeId
          Span: TextSpan
          Tokens: SyntaxToken[]
          Children: ResizeArray<MutableNode> }

    let private mkNode payload id span tokens =
        { Payload = payload
          Id = id
          Span = span
          Tokens = tokens
          Children = ResizeArray() }

    let private nextId (counter: int ref) =
        let id = NodeId.mint (NumericId.ofCounter (int64 counter.Value))
        counter.Value <- counter.Value + 1
        id

    let private containerKindAndIsModule (frame: MutableNode) : bool * string option =
        match frame.Payload with
        | NodePayload.Module directive -> true, Some directive.Kind
        | NodePayload.Block(opener, _) -> false, Some opener.Keyword
        | _ -> false, None

    let rec private toImmutable (alphabet: LanguageAlphabet) (node: MutableNode) : SurfaceAstNode =
        let children = node.Children |> Seq.map (toImmutable alphabet) |> Array.ofSeq

        let span =
            if children.Length = 0 then
                node.Span
            else
                let start =
                    children
                    |> Array.map (fun child -> (SurfaceAst.span child).Start)
                    |> Array.append [| node.Span.Start |]
                    |> Array.min

                let stop =
                    children
                    |> Array.map (fun child -> (SurfaceAst.span child).End)
                    |> Array.append [| node.Span.End |]
                    |> Array.max

                TextSpan.Create start (stop - start)

        match node.Payload with
        | NodePayload.CompilationUnit ->
            SurfaceAstNode.CompilationUnit { Id = node.Id; Span = span; Members = children }
        | NodePayload.Module directive ->
            SurfaceAstNode.ModuleDeclaration
                { Id = node.Id
                  Span = span
                  Directive = directive
                  HeaderSpan = node.Span
                  Tokens = node.Tokens
                  Members = children }
        | NodePayload.Block(opener, bodyless) ->
            SurfaceAstNode.BlockDeclaration
                { Id = node.Id
                  Span = span
                  Opener = opener
                  Bodyless = bodyless
                  HeaderSpan = node.Span
                  Tokens = node.Tokens
                  Members = children }
        | NodePayload.End(endKeyword, endId) ->
            SurfaceAstNode.EndBlock
                { Id = node.Id
                  Span = span
                  EndKeyword = endKeyword
                  EndId = endId
                  Tokens = node.Tokens }
        | NodePayload.Import(keyword, kind, target, aliasName) ->
            let resolvedImportDef = kind |> Option.bind (UnitManifest.tryFindByImportKeyword alphabet.Units)
            SurfaceAstNode.ImportDeclaration
                { Id = node.Id
                  Span = span
                  Keyword = keyword
                  Kind = kind
                  ImportDef = resolvedImportDef
                  TargetPath = DotSyntax.parse target
                  Target = target
                  Alias = aliasName
                  Tokens = node.Tokens }
        | NodePayload.Property(key, valueText, keyTokens, eqToken, valueTokens) ->
            SurfaceAstNode.PropertyAssignment
                { Id = node.Id
                  Span = span
                  KeyPath = DotSyntax.parse key
                  Key = key
                  Value = PropertyLineParser.parseValue valueTokens valueText
                  ValueText = valueText
                  KeyTokens = keyTokens
                  EqualsToken = eqToken
                  ValueTokens = valueTokens
                  Tokens = node.Tokens }
        | NodePayload.TableRow(kind, cells) ->
            SurfaceAstNode.TableRowDeclaration
                { Id = node.Id
                  Span = span
                  Kind = kind
                  Cells = cells
                  Tokens = node.Tokens }
        | NodePayload.CustomNode custom -> custom
        | NodePayload.Line -> SurfaceAstNode.Line { Id = node.Id; Span = span; Tokens = node.Tokens }
        | NodePayload.BlankLine -> SurfaceAstNode.BlankLine { Id = node.Id; Span = span }

    let private isTableSeparatorRow (cells: string[]) =
        cells.Length > 0
        && cells |> Array.forall (fun c -> c.Length > 0 && c |> Seq.forall (fun ch -> ch = '-' || ch = ':'))

    let private defaultPipeTableGrammar : LineGrammarDescriptor =
        { Id = "table.pipe_row"
          TryParse = fun ctx ->
              match ctx.RawTokens |> List.tryFind (fun t -> t.Kind = TokenKind.TableRow) with
              | None -> None
              | Some row ->
                  let cells = Lexer.splitTableRowCells row.Value
                  if cells.Length = 0 then
                      None
                  else
                      let rowKind =
                          match ctx.ExistingTableHeader with
                          | None -> TableRowKind.Header(cells |> Array.map (fun c -> c.Trim()))
                          | Some _ when isTableSeparatorRow cells -> TableRowKind.Separator
                          | Some headerCols ->
                              let attrs =
                                  [ for i in 0 .. (min (cells.Length - 1) (headerCols.Length - 1)) do
                                      let key = headerCols.[i].Trim().ToLowerInvariant()
                                      let v = cells.[i].Trim()
                                      if key.Length > 0 && v.Length > 0 && v <> "-" then
                                          yield key, v ]
                                  |> Map.ofList
                              TableRowKind.Row attrs
                      Some(
                          SurfaceAstNode.TableRowDeclaration
                              { Id = ctx.NodeId
                                Span = ctx.Span
                                Kind = rowKind
                                Cells = cells
                                Tokens = ctx.SyntaxTokens }) }

    let private tryExtractInlineBodyAfterOpenBrace (line: TokenReaderPhysicalLines.PhysicalLine) : TokenReaderPhysicalLines.PhysicalLine option =
        let sigTokens = SurfaceLineHelpers.significantTokens line.Tokens
        match sigTokens |> List.tryFindIndex (fun t -> t.Kind = TokenKind.LBrace) with
        | None -> None
        | Some braceIdx ->
            let afterBrace =
                sigTokens
                |> List.skip (braceIdx + 1)
                |> List.filter (fun t -> t.Kind <> TokenKind.RBrace)

            if afterBrace.IsEmpty then
                None
            else
                let first = afterBrace.Head
                let last = List.last afterBrace
                let span = TextSpan.Create first.Start (max 1 (last.Start + max 1 last.Length - first.Start))
                Some { Span = span; Tokens = afterBrace }

    let private blockOpenerHasBody (alphabet: LanguageAlphabet) (kind: string) (lineTokens: Token list) (ruleBodyless: bool) (braceOpens: int) (braceCloses: int) : bool * bool =
        let kindNorm = kind.Trim().ToLowerInvariant()
        let hasBodylessTrigger =
            match alphabet.BodylessBlockTriggers |> Map.tryFind kindNorm with
            | None -> false
            | Some triggers ->
                lineTokens
                |> List.skipWhile (fun t -> t.Kind <> TokenKind.Ident)
                |> List.truncate 6
                |> List.exists (fun t -> t.Kind = TokenKind.Ident && triggers.Contains(t.Value.Trim().ToLowerInvariant()))

        if braceOpens > braceCloses then
            true, true
        elif braceOpens > 0 && braceOpens = braceCloses then
            false, true
        elif ruleBodyless || alphabet.BodylessBlockKeywords.Contains kindNorm || hasBodylessTrigger then
            false, false
        else
            true, false

    let parseWithGrammars (grammars: LineGrammarDescriptor list) (rawAlphabet: LanguageAlphabet) (input: string) : ParseTree =
        let alphabet = LanguageAlphabet.normalize rawAlphabet
        let text = if isNull input then "" else input
        let allTokens = Lexer.tokenize alphabet text |> Array.ofSeq
        let reader = TokenReader(allTokens, text)
        let id = ref 1
        let activeGrammars = grammars @ [ defaultPipeTableGrammar ]

        let appendBlank (parent: MutableNode) (line: TokenReaderPhysicalLines.PhysicalLine) =
            parent.Children.Add(mkNode NodePayload.BlankLine (nextId id) line.Span Array.empty)

        let appendLine (parent: MutableNode) (line: TokenReaderPhysicalLines.PhysicalLine) =
            parent.Children.Add(
                mkNode NodePayload.Line (nextId id) line.Span (SurfaceLineHelpers.lineSyntaxTokens alphabet text allTokens line))

        let appendTriviaOrBlank (parent: MutableNode) (line: TokenReaderPhysicalLines.PhysicalLine) =
            let isComment (token: Token) =
                token.Kind = TokenKind.LineComment || token.Kind = TokenKind.DocComment || token.Kind = TokenKind.BlockComment
            if line.Tokens |> List.exists isComment then appendLine parent line
            else appendBlank parent line

        let appendEndBlock (parent: MutableNode) (line: TokenReaderPhysicalLines.PhysicalLine) (kind: string) (endId: string option) =
            parent.Children.Add(
                mkNode (NodePayload.End(kind, endId)) (nextId id) line.Span (SurfaceLineHelpers.lineSyntaxTokens alphabet text allTokens line))

        let appendImport (parent: MutableNode) (line: TokenReaderPhysicalLines.PhysicalLine) keyword kind target aliasName =
            parent.Children.Add(
                mkNode (NodePayload.Import(keyword, kind, target, aliasName)) (nextId id) line.Span (SurfaceLineHelpers.lineSyntaxTokens alphabet text allTokens line))

        let appendContentNode (container: MutableNode) (line: TokenReaderPhysicalLines.PhysicalLine) =
            let syntaxTokens = SurfaceLineHelpers.lineSyntaxTokens alphabet text allTokens line
            let containerOpener =
                match container.Payload with
                | NodePayload.Block(opener, _) -> Some opener
                | _ -> None

            let existingTableHeader =
                container.Children
                |> Seq.tryPick (fun child ->
                    match child.Payload with
                    | NodePayload.TableRow(TableRowKind.Header cols, _)
                    | NodePayload.CustomNode(SurfaceAstNode.TableRowDeclaration { Kind = TableRowKind.Header cols }) -> Some cols
                    | _ -> None)

            let candidateId = nextId id
            let ctx =
                { Alphabet = alphabet
                  ContainerOpener = containerOpener
                  ExistingTableHeader = existingTableHeader
                  NodeId = candidateId
                  Span = line.Span
                  RawTokens = line.Tokens
                  SyntaxTokens = syntaxTokens }

            let grammarHit = activeGrammars |> List.tryPick (fun g -> g.TryParse ctx)
            match grammarHit with
            | Some customNode ->
                container.Children.Add(mkNode (NodePayload.CustomNode customNode) (SurfaceAst.id customNode) line.Span syntaxTokens)
            | None ->
                match PropertyLineParser.tryParsePropertyLine syntaxTokens with
                | Some(key, valueText, keyTokens, eqToken, valueTokens) ->
                    container.Children.Add(
                        mkNode (NodePayload.Property(key, valueText, keyTokens, eqToken, valueTokens)) candidateId line.Span syntaxTokens)
                | None ->
                    container.Children.Add(mkNode NodePayload.Line candidateId line.Span syntaxTokens)

        let rec parseContainerBody (container: MutableNode) (closeContainer: bool) (closeOnBrace: bool) =
            let mutable continueParsing = true
            let mutable skipPendingUpdate = false
            let mutable pendingInnerBraces = 0

            while continueParsing && not reader.IsEofKeepingTrivia do
                match TokenReaderPhysicalLines.readNext reader with
                | None -> continueParsing <- false
                | Some line ->
                    skipPendingUpdate <- false
                    let lineKind, ruleBodyless = BlockSurfaceLineClassifier.classifyLineTokensDetailed alphabet line.Tokens

                    let braceOpens = line.Tokens |> List.filter (fun t -> t.Kind = TokenKind.LBrace) |> List.length
                    let braceCloses = line.Tokens |> List.filter (fun t -> t.Kind = TokenKind.RBrace) |> List.length

                    let closesThisContainer =
                        closeOnBrace
                        && pendingInnerBraces = 0
                        && braceCloses > braceOpens

                    match lineKind with
                    | BlockSurfaceLineClassifier.Blank -> appendTriviaOrBlank container line
                    | BlockSurfaceLineClassifier.ModuleHeader(kind, moduleId) ->
                        let moduleNode =
                            mkNode
                                (NodePayload.Module(ModuleDirective.Module(kind, moduleId)))
                                (nextId id)
                                line.Span
                                (SurfaceLineHelpers.lineSyntaxTokens alphabet text allTokens line)
                        container.Children.Add moduleNode
                        parseContainerBody moduleNode true false
                    | BlockSurfaceLineClassifier.BlockOpener(kind, blockId) when
                        (let isMod, cKind = containerKindAndIsModule container
                         LanguageAlphabet.allowsChildBlockIn alphabet isMod cKind kind) ->
                        let opener =
                            match blockId with
                            | Some bid -> BlockOpener.Named(kind, bid)
                            | None -> BlockOpener.Anonymous kind
                        let hasBody, braceOpened = blockOpenerHasBody alphabet kind line.Tokens ruleBodyless braceOpens braceCloses
                        let blockNode =
                            mkNode
                                (NodePayload.Block(opener, not hasBody))
                                (nextId id)
                                line.Span
                                (SurfaceLineHelpers.lineSyntaxTokens alphabet text allTokens line)
                        container.Children.Add blockNode

                        match tryExtractInlineBodyAfterOpenBrace line with
                        | Some inlineLine -> appendContentNode blockNode inlineLine
                        | None -> ()

                        if hasBody then
                            parseContainerBody blockNode true braceOpened

                        skipPendingUpdate <- true
                    | BlockSurfaceLineClassifier.End(kind, endId) ->
                        appendEndBlock container line kind endId
                        if closeContainer && not closeOnBrace then
                            continueParsing <- false
                    | BlockSurfaceLineClassifier.BraceOpen -> ()
                    | BlockSurfaceLineClassifier.BraceClose when closesThisContainer -> ()
                    | BlockSurfaceLineClassifier.BraceClose ->
                        appendContentNode container line
                    | BlockSurfaceLineClassifier.BlockOpener _
                    | BlockSurfaceLineClassifier.Content ->
                        match ImportLineParser.tryParseImportLine alphabet line.Tokens with
                        | Some(keyword, kindOpt, target, aliasName) ->
                            appendImport container line keyword kindOpt target aliasName
                        | None ->
                            appendContentNode container line

                    if closeOnBrace && not skipPendingUpdate then
                        pendingInnerBraces <- max 0 (pendingInnerBraces + braceOpens - braceCloses)

                    if closesThisContainer then
                        appendEndBlock container line "}" None
                        continueParsing <- false

        let root =
            mkNode NodePayload.CompilationUnit (nextId id) (TextSpan.Create 0 (max 0 text.Length)) Array.empty

        parseContainerBody root false false

        let syntaxTokens =
            allTokens
            |> Array.choose (fun token ->
                match token.Kind with
                | TokenKind.Newline | TokenKind.Eof -> None
                | _ -> Some token)
            |> Array.map (fun token ->
                SyntaxTokenClassifier.toSyntaxToken alphabet text allTokens (SurfaceLineHelpers.tokenIndex allTokens token) token)

        { AlphabetName = alphabet.Name
          Text = text
          Root = toImmutable alphabet root
          Tokens = syntaxTokens }

    let parse (alphabet: LanguageAlphabet) (text: string) : ParseTree =
        parseWithGrammars [] alphabet text
