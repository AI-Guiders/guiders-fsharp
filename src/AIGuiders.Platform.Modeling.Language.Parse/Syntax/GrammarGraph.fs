namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

[<RequireQualifiedAccess>]
type GrammarScope =
    | Root
    | Module of kind: string
    | Block of keyword: string * blockId: string option * parent: GrammarScope

[<RequireQualifiedAccess>]
type GrammarSymbolKind =
    | UnitOfKind of unitKeyword: string
    | Namespace
    | RowType
    | DeclaredBlock of keyword: string
    | DeclaredFlowNode
    | DeclaredPort of role: PortDeclRole

[<RequireQualifiedAccess>]
type GrammarExpectation =
    | Keyword of word: string * detail: string
    | PropertyKey of spec: PropertySchemas.PropertySpec * context: string
    | ClosingKeyword of word: string
    | UnitKindKeyword
    | ImportKindKeyword
    | CustomId of kind: string * label: string
    | SymbolRef of kind: GrammarSymbolKind
    | ValueDomain of propertyKey: string * values: string list

type GrammarQueryResult =
    { Scope: GrammarScope
      EnclosingBlock: BlockDeclarationSyntax option
      Prefix: string
      Expectations: GrammarExpectation list }

/// <summary>Language-supplied completion, container, and transition configuration over L(Sigma).</summary>
type GrammarConfig =
    { ModuleStarters: string -> GrammarExpectation list
      BlockStarters: string -> GrammarScope -> GrammarExpectation list
      PropertyValueDomains: Map<string, string list>
      CustomTransitions: (GrammarScope -> SyntaxToken list -> GrammarExpectation list option) list
      CustomMatchers: (string -> SyntaxToken -> bool) list }

module GrammarConfig =

    let empty : GrammarConfig =
        { ModuleStarters = fun _ -> []
          BlockStarters = fun _ _ -> []
          PropertyValueDomains = Map.empty
          CustomTransitions = []
          CustomMatchers = [] }

/// <summary>
/// Declarative parametric syntax grammar graph over <see cref="LanguageAlphabet"/> and <see cref="ParseTree"/> (ADR-0134):
/// container starters, token-by-token line transitions, and exact statement token diagnostics.
/// </summary>
module GrammarGraph =

    let private kw word detail = GrammarExpectation.Keyword(word, detail)

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let describeExpectation (exp: GrammarExpectation) : string * string * string =
        match exp with
        | GrammarExpectation.Keyword(word, detail) -> word, "Keyword", detail
        | GrammarExpectation.PropertyKey(spec, ctx) -> spec.Name, "Property", $"{ctx} property"
        | GrammarExpectation.ClosingKeyword word -> $"end {word}", "Keyword", $"Close {word}"
        | GrammarExpectation.UnitKindKeyword -> "<unit_kind>", "Keyword", "Unit module kind"
        | GrammarExpectation.ImportKindKeyword -> "<import_kind>", "Keyword", "Import unit kind"
        | GrammarExpectation.CustomId(kind, label) -> $"<{kind}>", "Identifier", label
        | GrammarExpectation.ValueDomain(propKey, values) ->
            let joined = String.Join(" | ", values)
            joined, "Value", $"Allowed values for '{propKey}'"
        | GrammarExpectation.SymbolRef sym ->
            match sym with
            | GrammarSymbolKind.Namespace -> "<Namespace>", "Reference", "Namespace reference"
            | GrammarSymbolKind.UnitOfKind kind -> $"<{kind}_id>", "Reference", $"Unit of kind '{kind}'"
            | GrammarSymbolKind.RowType -> "<RowType>", "Reference", "Row type reference"
            | GrammarSymbolKind.DeclaredBlock bkw -> $"<{bkw}_id>", "Reference", $"Declared {bkw} identifier"
            | GrammarSymbolKind.DeclaredFlowNode -> "<node_id>", "Reference", "Declared flow node identifier"
            | GrammarSymbolKind.DeclaredPort role ->
                let portLabel =
                    match role with
                    | PortDeclRole.PortInput -> "<input_port>"
                    | PortDeclRole.PortOutput -> "<output_port>"
                    | PortDeclRole.PortParam -> "<param_port>"
                portLabel, "Reference", "Declared port identifier"

    let describeExpectationToken (exp: GrammarExpectation) : string =
        match exp with
        | GrammarExpectation.Keyword(word, _)
        | GrammarExpectation.ClosingKeyword word -> $"'{word}'"
        | GrammarExpectation.PropertyKey(spec, _) -> $"'{spec.Name}'"
        | GrammarExpectation.ValueDomain(_, values) ->
            values |> List.map (fun v -> $"'{v}'") |> String.concat " | "
        | _ ->
            let label, _, _ = describeExpectation exp
            label

    let private isFlowModuleScope (scope: GrammarScope) =
        let rec loop s =
            match s with
            | GrammarScope.Module kind -> eqCI kind "flow"
            | GrammarScope.Block(_, _, parent) -> loop parent
            | GrammarScope.Root -> false
        loop scope

    let propertyValueDomain (config: GrammarConfig) (propertyKey: string) : GrammarExpectation list =
        let keyNorm = propertyKey.Trim().ToLowerInvariant()
        match config.PropertyValueDomains |> Map.tryFind keyNorm with
        | Some values -> [ GrammarExpectation.ValueDomain(propertyKey, values) ]
        | None ->
            let altKey =
                config.PropertyValueDomains
                |> Map.tryPick (fun k v -> if eqCI k keyNorm then Some v else None)
            match altKey with
            | Some values -> [ GrammarExpectation.ValueDomain(propertyKey, values) ]
            | None -> []

    let containerStarters (alphabet: LanguageAlphabet) (config: GrammarConfig) (scope: GrammarScope) : GrammarExpectation list =
        match scope with
        | GrammarScope.Root ->
            let moduleEntries =
                alphabet.ModuleKeywords
                |> Set.toList
                |> List.sort
                |> List.map (fun m -> kw $"module {m}" $"Declare {m} unit")
            kw "module" "Declare module unit" :: moduleEntries
        | GrammarScope.Module kind ->
            let headerStarters =
                [ kw "namespace" "Module namespace"
                  kw "import" "import <kind> from <Namespace>"
                  kw "from" "from <Namespace> import <kind>"
                  GrammarExpectation.ClosingKeyword kind ]
            let blockStarters =
                alphabet.NamedBlockKeywords
                |> Set.toList
                |> List.sort
                |> List.filter (fun b -> LanguageAlphabet.allowsChildBlock alphabet (Some kind) b)
                |> List.map (fun b -> kw b $"Open {b} block")
            let anonStarters =
                alphabet.AnonymousBlockKeywords
                |> Set.toList
                |> List.sort
                |> List.filter (fun b -> LanguageAlphabet.allowsChildBlock alphabet (Some kind) b)
                |> List.map (fun b -> kw b $"Open {b} block")
            let coreModuleStarters =
                if eqCI kind "types" then [ kw "type" "Row type definition" ]
                elif eqCI kind "texts" then [ kw "language" "Locale language tag" ]
                elif eqCI kind "project" then
                    [ kw "source_roots" "Project source roots list"
                      kw "files" "Project included files globs"
                      kw "exclude" "Project excluded files globs" ]
                elif eqCI kind "flow" then
                    [ kw "defaults" "Flow defaults block"
                      kw "source" "Flow data source"
                      kw "transformer" "Flow transformer"
                      kw "flow" "Nested flow block"
                      GrammarExpectation.SymbolRef GrammarSymbolKind.DeclaredFlowNode ]
                else
                    []
            headerStarters @ coreModuleStarters @ config.ModuleStarters kind @ blockStarters @ anonStarters
        | GrammarScope.Block(keyword, _, _) ->
            let custom = config.BlockStarters keyword scope
            let coreBlock =
                if eqCI keyword "type" then
                    [ kw "int" "Integer field"
                      kw "string" "String field"
                      kw "decimal" "Decimal field"
                      kw "bool" "Boolean field"
                      kw "date" "Date field"
                      kw "datetime" "DateTime field"
                      kw "optional" "Optional field modifier"
                      kw "array" "Fixed primitive array" ]
                elif eqCI keyword "ports" then
                    [ kw "input" "Declare input port"
                      kw "output" "Declare output port"
                      kw "param" "Declare parameter port"
                      kw "default" "Declare default input/output port" ]
                else
                    []
            let subBlocks =
                alphabet.NamedBlockKeywords
                |> Set.toList
                |> List.sort
                |> List.filter (fun b -> LanguageAlphabet.allowsChildBlock alphabet (Some keyword) b)
                |> List.map (fun b -> kw b $"Open {b} block")
            let subAnon =
                alphabet.AnonymousBlockKeywords
                |> Set.toList
                |> List.sort
                |> List.filter (fun b -> LanguageAlphabet.allowsChildBlock alphabet (Some keyword) b)
                |> List.map (fun b -> kw b $"Open {b} block")
            custom @ coreBlock @ subBlocks @ subAnon @ [ GrammarExpectation.ClosingKeyword keyword ]

    let lineTransitions (alphabet: LanguageAlphabet) (config: GrammarConfig) (scope: GrammarScope) (lineTokens: SyntaxToken list) : GrammarExpectation list =
        match config.CustomTransitions |> List.tryPick (fun f -> f scope lineTokens) with
        | Some custom -> custom
        | None ->
            match lineTokens with
            | [] -> containerStarters alphabet config scope
            | tokens ->
                let lastTok = List.last tokens
                let secondLastTok = if tokens.Length >= 2 then Some tokens.[tokens.Length - 2] else None
                let eqIdx = tokens |> List.tryFindIndex (fun t -> t.LexKind = TokenKind.Eq)

                match eqIdx with
                | Some idx when idx > 0 ->
                    let keyName = tokens |> List.take idx |> List.map (fun t -> t.Text) |> String.concat ""
                    propertyValueDomain config keyName
                | _ ->
                    if lastTok.LexKind = TokenKind.Colon
                       || (secondLastTok.IsSome && secondLastTok.Value.LexKind = TokenKind.Colon) then
                        [ GrammarExpectation.SymbolRef GrammarSymbolKind.RowType ]
                    elif tokens |> List.exists (fun t -> t.LexKind = TokenKind.FlowArrow) then
                        if isFlowModuleScope scope then
                            [ GrammarExpectation.SymbolRef GrammarSymbolKind.DeclaredFlowNode ]
                        else
                            [ GrammarExpectation.SymbolRef(GrammarSymbolKind.DeclaredBlock "node") ]
                    else
                        let words = tokens |> List.map (fun t -> t.Text.ToLowerInvariant())
                        match scope, words with
                        | _, [ "module" ] ->
                            let modKws =
                                alphabet.ModuleKeywords
                                |> Set.toList
                                |> List.sort
                                |> List.map (fun m -> kw m $"{m} module")
                            if modKws.IsEmpty then [ GrammarExpectation.UnitKindKeyword ] else modKws
                        | GrammarScope.Block(blkKw, _, _), [ "end" ] ->
                            [ GrammarExpectation.ClosingKeyword blkKw ]
                        | GrammarScope.Module modKind, [ "end" ] ->
                            [ GrammarExpectation.ClosingKeyword modKind ]
                        | _, [ "import" ] ->
                            let impKws =
                                UnitManifest.definitions alphabet.Units
                                |> Array.map (fun d -> kw d.Keyword $"Import {d.ModuleKeyword} units")
                                |> Array.toList
                            if impKws.IsEmpty then [ GrammarExpectation.ImportKindKeyword ] else impKws
                        | _, [ "import"; _ ] ->
                            [ kw "from" "from <Namespace>" ]
                        | _, "import" :: _ :: "from" :: _ ->
                            [ GrammarExpectation.SymbolRef GrammarSymbolKind.Namespace ]
                        | _, [ "from" ] ->
                            [ GrammarExpectation.SymbolRef GrammarSymbolKind.Namespace ]
                        | _, [ "from"; _ ] ->
                            [ kw "import" "import <kind>" ]
                        | _, [ "from"; _; "import" ] ->
                            let impKws =
                                UnitManifest.definitions alphabet.Units
                                |> Array.map (fun d -> kw d.Keyword $"Import {d.ModuleKeyword} units")
                                |> Array.toList
                            if impKws.IsEmpty then [ GrammarExpectation.ImportKindKeyword ] else impKws
                        | GrammarScope.Block(blkKw, _, _), [ "default" ] when eqCI blkKw "ports" ->
                            [ kw "input" "Default input port"
                              kw "output" "Default output port" ]
                        | GrammarScope.Block(blkKw, _, _), [ "default"; "input" ] when eqCI blkKw "ports" ->
                            [ GrammarExpectation.SymbolRef(GrammarSymbolKind.DeclaredPort PortDeclRole.PortInput) ]
                        | GrammarScope.Block(blkKw, _, _), [ "default"; "output" ] when eqCI blkKw "ports" ->
                            [ GrammarExpectation.SymbolRef(GrammarSymbolKind.DeclaredPort PortDeclRole.PortOutput) ]
                        | GrammarScope.Block(blkKw, _, _), [ "input" ] when eqCI blkKw "ports" ->
                            [ kw "stream" "Stream input port"
                              kw "scalar" "Scalar input port" ]
                        | GrammarScope.Block(blkKw, _, _), [ "output" ] when eqCI blkKw "ports" ->
                            [ kw "stream" "Stream output port" ]
                        | _, [ "use"; kind ] ->
                            [ GrammarExpectation.SymbolRef(GrammarSymbolKind.UnitOfKind kind) ]
                        | _ -> []

    let diagnoseStatementTokens
        (alphabet: LanguageAlphabet)
        (config: GrammarConfig)
        (scope: GrammarScope)
        (node: SurfaceAstNode)
        : TextSpan * string =
        let tokens =
            SurfaceAst.tokens node
            |> Array.filter (fun t ->
                t.LexKind <> TokenKind.LineComment
                && t.LexKind <> TokenKind.DocComment
                && t.LexKind <> TokenKind.BlockComment
                && t.LexKind <> TokenKind.Newline
                && t.LexKind <> TokenKind.Eof)

        if tokens.Length = 0 then
            SurfaceAst.span node, "Unexpected empty statement."
        else
            let matchesExpectation (tok: SyntaxToken) (exp: GrammarExpectation) =
                match exp with
                | GrammarExpectation.Keyword(word, _)
                | GrammarExpectation.ClosingKeyword word ->
                    eqCI tok.Text word
                | GrammarExpectation.PropertyKey(spec, _) ->
                    eqCI tok.Text spec.Name
                | GrammarExpectation.ValueDomain(_, values) ->
                    values |> List.exists (fun v -> eqCI tok.Text v)
                | GrammarExpectation.UnitKindKeyword ->
                    LanguageAlphabet.isModuleKeyword alphabet tok.Text || tok.LexKind = TokenKind.Ident
                | GrammarExpectation.ImportKindKeyword ->
                    UnitManifest.tryFindByImportKeyword alphabet.Units tok.Text |> Option.isSome
                    || tok.LexKind = TokenKind.Ident
                | GrammarExpectation.CustomId(kind, _) ->
                    config.CustomMatchers |> List.exists (fun f -> f kind tok)
                | GrammarExpectation.SymbolRef _ ->
                    tok.LexKind = TokenKind.Ident

            let rec walkPrefix (prefix: SyntaxToken list) (idx: int) =
                let expected = lineTransitions alphabet config scope prefix
                if idx >= tokens.Length then
                    let lastTok = tokens.[tokens.Length - 1]
                    if expected.IsEmpty then
                        let lineText = tokens |> Array.map (fun t -> t.Text) |> String.concat " "
                        SurfaceAst.span node, $"Incomplete or unexpected statement '{lineText}'."
                    else
                        let expStr = expected |> List.map describeExpectationToken |> List.distinct |> String.concat " or "
                        lastTok.Span, $"Incomplete statement after '{lastTok.Text}' (expected {expStr})."
                else
                    let current = tokens.[idx]
                    if expected |> List.exists (matchesExpectation current) then
                        walkPrefix (prefix @ [ current ]) (idx + 1)
                    elif not expected.IsEmpty then
                        let expStr = expected |> List.map describeExpectationToken |> List.distinct |> String.concat " or "
                        let afterCtx =
                            if prefix.IsEmpty then ""
                            else
                                let prevText = prefix |> List.map (fun t -> t.Text) |> String.concat " "
                                $" after '{prevText}'"
                        current.Span, $"Unexpected '{current.Text}'{afterCtx} (expected {expStr})."
                    else
                        let lineText = tokens |> Array.map (fun t -> t.Text) |> String.concat " "
                        current.Span, $"Unexpected token '{current.Text}' in '{lineText}'."

            walkPrefix [] 0

    let private resolveScopeAndEnclosingBlock (tree: ParseTree) (caretOffset: int) : GrammarScope * BlockDeclarationSyntax option =
        let probe = max 0 (caretOffset - 1)
        let mutable scope = GrammarScope.Root
        let mutable enclosingBlock: BlockDeclarationSyntax option = None

        let rec walk (node: SurfaceAstNode) =
            let span = SurfaceAst.span node
            if (span.Start <= caretOffset && caretOffset <= span.End)
               || (span.Start <= probe && probe <= span.End) then
                match node with
                | SurfaceAstNode.ModuleDeclaration m when caretOffset > m.HeaderSpan.End ->
                    scope <- GrammarScope.Module m.Directive.Kind
                | SurfaceAstNode.BlockDeclaration b when caretOffset > b.HeaderSpan.End ->
                    scope <- GrammarScope.Block(b.Opener.Keyword, b.Opener.Identifier, scope)
                    enclosingBlock <- Some b
                | _ -> ()

                for child in SurfaceAst.members node do
                    walk child

        walk tree.Root
        scope, enclosingBlock

    let private extractLineTokensAndPrefix (tree: ParseTree) (caretOffset: int) : SyntaxToken list * string =
        let text = tree.Text
        let clamped = max 0 (min caretOffset text.Length)
        let lineStart = PipeTable.lineStartOffset text clamped

        let lineTokens =
            tree.Tokens
            |> Array.filter (fun t ->
                t.Span.Start >= lineStart
                && t.Span.Start < clamped
                && t.LexKind <> TokenKind.LineComment
                && t.LexKind <> TokenKind.DocComment
                && t.LexKind <> TokenKind.BlockComment)
            |> Array.toList

        match List.rev lineTokens with
        | [] -> [], ""
        | last :: revRest ->
            if (last.LexKind = TokenKind.Ident || last.LexKind = TokenKind.Raw)
               && last.Span.Start < clamped
               && clamped <= last.Span.End then
                let len = max 0 (min (clamped - last.Span.Start) last.Text.Length)
                let prefix = PipeTable.slicePrefix last.Text len
                List.rev revRest, prefix
            else
                lineTokens, ""

    let expectedAt
        (alphabet: LanguageAlphabet)
        (config: GrammarConfig)
        (tree: ParseTree)
        (caretOffset: int)
        : GrammarQueryResult =
        let scope, enclosingBlock = resolveScopeAndEnclosingBlock tree caretOffset
        let completedLineTokens, prefix = extractLineTokensAndPrefix tree caretOffset
        let expectations = lineTransitions alphabet config scope completedLineTokens
        { Scope = scope
          EnclosingBlock = enclosingBlock
          Prefix = prefix
          Expectations = expectations }
