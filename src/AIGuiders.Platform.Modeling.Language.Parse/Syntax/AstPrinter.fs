namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open System.Text
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Formatting
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Types

/// <summary>Pure AST synthesis, AST-level member merge, HTML token highlighting, and AST -> text projection for L(Sigma) (ADR-0128 / ADR-0143).</summary>
module AstPrinter =

    let private emptySpan = TextSpan.Create 0 0

    let mkToken (kind: LanguageSyntaxKind) (lexKind: TokenKind) (kw: CoreKeyword option) (text: string) (value: string) : SyntaxToken =
        { Kind = kind
          LexKind = lexKind
          Keyword = kw
          Text = text
          Value = value
          Span = emptySpan }

    let keyword (alphabet: LanguageAlphabet) (text: string) : SyntaxToken =
        mkToken LanguageSyntaxKind.Keyword TokenKind.Ident (CoreKeyword.tryParse alphabet text) text text

    let ident (text: string) : SyntaxToken =
        mkToken LanguageSyntaxKind.Identifier TokenKind.Ident None text text

    let stringLit (value: string) : SyntaxToken =
        let escaped = value.Replace("\"", "\\\"")
        mkToken LanguageSyntaxKind.String TokenKind.String None $"\"{escaped}\"" value

    let eqTok () : SyntaxToken =
        mkToken LanguageSyntaxKind.Operator TokenKind.Eq None "=" "="

    let synthesizeEndBlock (alphabet: LanguageAlphabet) (nextId: unit -> NodeId) (endKeyword: string) (endId: string option) : SurfaceAstNode =
        let tokens =
            match endId with
            | Some eid -> [| keyword alphabet "end"; keyword alphabet endKeyword; ident eid |]
            | None -> [| keyword alphabet "end"; keyword alphabet endKeyword |]

        SurfaceAstNode.EndBlock
            { Id = nextId ()
              Span = emptySpan
              EndKeyword = endKeyword
              EndId = endId
              Tokens = tokens }

    let synthesizeProperty (nextId: unit -> NodeId) (key: string) (valueTokens: SyntaxToken[]) (value: PropertyValueSyntax) : SurfaceAstNode =
        let keyToks = [| ident key |]
        let eq = eqTok ()
        let allToks = Array.concat [ keyToks; [| eq |]; valueTokens ]
        SurfaceAstNode.PropertyAssignment
            { Id = nextId ()
              Span = emptySpan
              KeyPath = DotSyntax.parse key
              Key = key
              Value = value
              ValueText = value.Text
              KeyTokens = keyToks
              EqualsToken = eq
              ValueTokens = valueTokens
              Tokens = allToks }

    let synthesizeBlock
        (alphabet: LanguageAlphabet)
        (nextId: unit -> NodeId)
        (opener: BlockOpener)
        (children: SurfaceAstNode[])
        (includeEnd: bool)
        : SurfaceAstNode =
        let headerTokens =
            match opener with
            | BlockOpener.Named(kw, bid) -> [| keyword alphabet kw; ident bid |]
            | BlockOpener.Anonymous kw -> [| keyword alphabet kw |]

        let members =
            if includeEnd then
                Array.append children [| synthesizeEndBlock alphabet nextId opener.Keyword opener.Identifier |]
            else
                children

        SurfaceAstNode.BlockDeclaration
            { Id = nextId ()
              Span = emptySpan
              Opener = opener
              Bodyless = false
              HeaderSpan = emptySpan
              Tokens = headerTokens
              Members = members }

    let synthesizeModule
        (alphabet: LanguageAlphabet)
        (nextId: unit -> NodeId)
        (kind: string)
        (moduleId: string)
        (members: SurfaceAstNode[])
        : SurfaceAstNode =
        SurfaceAstNode.ModuleDeclaration
            { Id = nextId ()
              Span = emptySpan
              Directive = ModuleDirective.Module(kind, moduleId)
              HeaderSpan = emptySpan
              Tokens =
                  [| mkToken LanguageSyntaxKind.ModuleHeader TokenKind.Ident (Some CoreKeyword.Module) "module" "module"
                     keyword alphabet kind
                     ident moduleId |]
              Members = members }

    let private fieldTokens (alphabet: LanguageAlphabet) (field: RowFieldDef) : SyntaxToken[] =
        let typeTokens =
            match field.Type with
            | SchemaType.Primitive primitive -> [| ident (SchemaPrimitive.toString primitive) |]
            | SchemaType.Named name -> [| ident name |]
            | SchemaType.FixedArray(element, length) ->
                [| keyword alphabet "array"
                   ident (SchemaPrimitive.toString element)
                   ident (string length) |]

        let prefix =
            if field.Optional then [| keyword alphabet "optional" |] else [||]

        let labelSuffix =
            match field.Label with
            | Some lbl when not (String.IsNullOrWhiteSpace lbl) ->
                [| keyword alphabet "as"; stringLit lbl |]
            | _ -> [||]

        let formatSuffix =
            match field.Format with
            | Some fmt when not (String.IsNullOrWhiteSpace fmt) ->
                [| ident "format"; eqTok (); stringLit fmt |]
            | _ -> [||]

        Array.concat [ prefix; typeTokens; [| ident field.Name |]; labelSuffix; formatSuffix ]

    let synthesizeFieldNode (alphabet: LanguageAlphabet) (nextId: unit -> NodeId) (field: RowFieldDef) : SurfaceAstNode =
        SurfaceAstNode.TypeFieldDeclaration
            { Id = nextId ()
              Span = emptySpan
              Optional = field.Optional
              FieldType = field.Type
              FieldPath = DotSyntax.parse field.Name
              FieldName = field.Name
              Tokens = fieldTokens alphabet field }

    /// Synthesize one `type <Name> … end type` AST block node from IR.
    let synthesizeTypeBlock (alphabet: LanguageAlphabet) (nextId: unit -> NodeId) (def: RowTypeDef) : SurfaceAstNode =
        let fieldNodes = def.Fields |> Array.map (synthesizeFieldNode alphabet nextId)
        let endNode = synthesizeEndBlock alphabet nextId "type" None

        SurfaceAstNode.BlockDeclaration
            { Id = nextId ()
              Span = emptySpan
              Opener = BlockOpener.Named("type", def.Name)
              Bodyless = false
              HeaderSpan = emptySpan
              Tokens = [| keyword alphabet "type"; ident def.Name |]
              Members = Array.append fieldNodes [| endNode |] }

    let private blankLine (nextId: unit -> NodeId) : SurfaceAstNode =
        SurfaceAstNode.BlankLine { Id = nextId (); Span = emptySpan }

    /// Synthesize the AST of a types-unit (`module types <id>` with optional `namespace <ns>`
    /// and one `BlockDeclaration` per row type) without any intermediate string construction.
    let synthesizeTypesUnit
        (alphabet: LanguageAlphabet)
        (moduleId: string)
        (ns: string option)
        (definitions: RowTypeDef seq)
        : SurfaceAstNode =
        let mutable counter = 0L

        let nextId () =
            counter <- counter + 1L
            NodeId.mint (NumericId.ofCounter counter)

        let preamble =
            match ns with
            | Some nsValue when not (String.IsNullOrWhiteSpace nsValue) ->
                let trimmed = nsValue.Trim()
                [| SurfaceAstNode.ClauseDeclaration
                       { Id = nextId ()
                         Span = emptySpan
                         Kind = ClauseKind.NamespaceClause trimmed
                         Tokens = [| keyword alphabet "namespace"; ident trimmed |] }
                   blankLine nextId |]
            | _ -> [| blankLine nextId |]

        let defs = Array.ofSeq definitions

        let blocksWithSpacing =
            defs
            |> Array.mapi (fun index def ->
                let block = synthesizeTypeBlock alphabet nextId def
                if index < defs.Length - 1 then [| block; blankLine nextId |] else [| block |])
            |> Array.concat

        SurfaceAstNode.CompilationUnit
            { Id = nextId ()
              Span = emptySpan
              Members =
                [| synthesizeModule alphabet nextId "types" moduleId (Array.append preamble blocksWithSpacing) |] }

    let private maxNodeId (root: SurfaceAstNode) : int64 =
        let mutable maxVal = NumericId.value (NodeId.carrier (SurfaceAst.id root))
        for node in SurfaceAst.descendants root do
            let v = NumericId.value (NodeId.carrier (SurfaceAst.id node))
            if v > maxVal then maxVal <- v
        maxVal

    let private isTypeBlockNamed (expectedName: string) (node: SurfaceAstNode) : bool =
        match node with
        | SurfaceAstNode.BlockDeclaration block ->
            match block.Opener with
            | BlockOpener.Named(kw, name) ->
                String.Equals(kw, "type", StringComparison.OrdinalIgnoreCase)
                && String.Equals(name, expectedName, StringComparison.OrdinalIgnoreCase)
            | _ -> false
        | _ -> false

    let private hasAnyBlock (members: SurfaceAstNode[]) : bool =
        members
        |> Array.exists (function
            | SurfaceAstNode.BlockDeclaration _ -> true
            | _ -> false)

    /// Mutate an in-memory CompilationUnit AST by merging a RowTypeDef:
    /// if `type <Name>` exists, only its field nodes are updated in-place (preserving
    /// surrounding blocks, order, and headers); otherwise a new BlockDeclaration is appended.
    let mergeTypeIntoUnit (alphabet: LanguageAlphabet) (unit: SurfaceAstNode) (candidate: RowTypeDef) : SurfaceAstNode =
        let mutable counter = maxNodeId unit

        let nextId () =
            counter <- counter + 1L
            NodeId.mint (NumericId.ofCounter counter)

        match unit with
        | SurfaceAstNode.CompilationUnit cu ->
            let updatedCuMembers =
                cu.Members
                |> Array.map (function
                    | SurfaceAstNode.ModuleDeclaration md ->
                        let exists = md.Members |> Array.exists (isTypeBlockNamed candidate.Name)

                        let updatedMembers =
                            if exists then
                                md.Members
                                |> Array.map (fun memberNode ->
                                    if isTypeBlockNamed candidate.Name memberNode then
                                        match memberNode with
                                        | SurfaceAstNode.BlockDeclaration block ->
                                            let existingEnd =
                                                block.Members
                                                |> Array.tryFind SurfaceAst.isEndBlock
                                                |> Option.defaultWith (fun () -> synthesizeEndBlock alphabet nextId "type" None)

                                            let newFields = candidate.Fields |> Array.map (synthesizeFieldNode alphabet nextId)
                                            SurfaceAstNode.BlockDeclaration
                                                { block with Members = Array.append newFields [| existingEnd |] }
                                        | other -> other
                                    else
                                        memberNode)
                            else
                                let newBlock = synthesizeTypeBlock alphabet nextId candidate
                                if hasAnyBlock md.Members then
                                    Array.append md.Members [| blankLine nextId; newBlock |]
                                else
                                    Array.append md.Members [| newBlock |]

                        SurfaceAstNode.ModuleDeclaration { md with Members = updatedMembers }
                    | other -> other)

            SurfaceAstNode.CompilationUnit { cu with Members = updatedCuMembers }
        | other -> other

    let print (root: SurfaceAstNode) (options: FormatOptions) : string =
        let rendered = BlockFormatter.formatNode root options
        let nl = FormatOptions.newLine options
        if String.IsNullOrEmpty rendered then ""
        elif options.InsertFinalNewline && not (rendered.EndsWith(nl, StringComparison.Ordinal)) then rendered + nl
        else rendered

    let printTypesUnit (unit: SurfaceAstNode) (_ns: string option) : string =
        print unit FormatOptions.defaultOptions

    let private syntaxKindCssClass (kind: LanguageSyntaxKind) : string =
        match kind with
        | LanguageSyntaxKind.Comment -> "lang-tok-comment"
        | LanguageSyntaxKind.ModuleHeader -> "lang-tok-module"
        | LanguageSyntaxKind.Keyword -> "lang-tok-keyword"
        | LanguageSyntaxKind.EndKeyword -> "lang-tok-end"
        | LanguageSyntaxKind.String -> "lang-tok-string"
        | LanguageSyntaxKind.Number -> "lang-tok-number"
        | LanguageSyntaxKind.Operator -> "lang-tok-operator"
        | LanguageSyntaxKind.Identifier -> "lang-tok-ident"
        | LanguageSyntaxKind.Punctuation -> "lang-tok-punct"
        | LanguageSyntaxKind.Table -> "lang-tok-table"
        | _ -> "lang-tok-ident"

    /// Print a code snippet into syntax-highlighted HTML from its token stream over L(Sigma) (ADR-0143).
    let printHighlightedHtml (alphabet: LanguageAlphabet) (languageLabel: string) (cssLanguageClass: string) (code: string) : string =
        let trimmed = code.Trim('\r', '\n')
        let encodedLabel = Net.WebUtility.HtmlEncode languageLabel
        let encodedCss = Net.WebUtility.HtmlEncode cssLanguageClass
        let header = $"<div class=\"lang-fenced-block lang-code-{encodedCss}\" data-testid=\"lang-fenced-{encodedCss}\"><div class=\"lang-code-header\"><span class=\"lang-code-lang\">{encodedLabel}</span></div><pre class=\"lang-pre\"><code class=\"language-{encodedCss}\">"
        let footer = "</code></pre></div>"
        if String.IsNullOrWhiteSpace trimmed then
            header + footer
        else
            try
                let allTokens = Lexer.tokenize alphabet trimmed |> Array.ofSeq
                let sb = StringBuilder(header)
                for idx in 0 .. allTokens.Length - 1 do
                    let tok = allTokens.[idx]
                    match tok.Kind with
                    | TokenKind.Eof -> ()
                    | TokenKind.Newline -> sb.Append('\n') |> ignore
                    | _ ->
                        if idx > 0 then
                            let prev = allTokens.[idx - 1]
                            if prev.Kind <> TokenKind.Newline then
                                let prevEnd = prev.Start + prev.Length
                                let gap = max 0 (tok.Start - prevEnd)
                                if gap > 0 then
                                    sb.Append(System.String(' ', gap)) |> ignore
                        let st = SyntaxTokenClassifier.toSyntaxToken alphabet trimmed allTokens idx tok
                        let css = syntaxKindCssClass st.Kind
                        let encoded = Net.WebUtility.HtmlEncode st.Text
                        sb.Append($"<span class=\"{css}\">{encoded}</span>") |> ignore
                sb.Append(footer) |> ignore
                sb.ToString()
            with _ ->
                header + Net.WebUtility.HtmlEncode trimmed + footer

    /// The round-trip law (ADR-0128 §2): printed text reparses to the same type
    /// definitions — structural equality on every member. Broken law = printer bug.
    let roundTripHolds (alphabet: LanguageAlphabet) (moduleId: string) (definitions: RowTypeDef array) : bool =
        let printed = print (synthesizeTypesUnit alphabet moduleId None definitions) FormatOptions.defaultOptions
        let tree =
            SurfaceSyntax.parseWithGrammars
                (Wave2LineGrammars.standard alphabet.ControlKeywords)
                alphabet
                printed
        let reparsed = TypeProjector.projectTypesFromAst alphabet tree.Root
        let reparsedByName = reparsed |> Seq.map (fun d -> d.Name, d) |> Map.ofSeq

        definitions
        |> Array.forall (fun def ->
            match Map.tryFind def.Name reparsedByName with
            | Some again -> TypeCatalog.rowTypesStructurallyEqual def again
            | None -> false)
