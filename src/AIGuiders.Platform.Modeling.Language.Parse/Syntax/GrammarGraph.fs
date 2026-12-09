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
type GrammarExpectation =
    | Keyword of word: string * detail: string
    | PropertyKey of spec: PropertySchemas.PropertySpec * context: string
    | ClosingKeyword of word: string
    | UnitKindKeyword
    | ImportKindKeyword
    | SymbolRef of kind: string
    | ValueDomain of propertyKey: string * values: string list

type GrammarQueryResult =
    { Scope: GrammarScope
      EnclosingBlock: BlockDeclarationSyntax option
      Prefix: string
      Expectations: GrammarExpectation list }

/// <summary>Language-supplied completion and transition configuration over L(Sigma).</summary>
type GrammarConfig =
    { ModuleStarters: string -> GrammarExpectation list
      BlockStarters: string -> GrammarExpectation list
      PropertyValueDomains: Map<string, string list>
      CustomTransitions: (GrammarScope -> SyntaxToken list -> GrammarExpectation list option) list }

module GrammarConfig =

    let empty : GrammarConfig =
        { ModuleStarters = fun _ -> []
          BlockStarters = fun _ -> []
          PropertyValueDomains = Map.empty
          CustomTransitions = [] }

/// <summary>Parametric syntax grammar graph over <see cref="LanguageAlphabet"/> and <see cref="ParseTree"/>.</summary>
module GrammarGraph =

    let private kw word detail = GrammarExpectation.Keyword(word, detail)

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let describeExpectation (exp: GrammarExpectation) : string * string * string =
        match exp with
        | GrammarExpectation.Keyword(word, detail) -> word, "Keyword", detail
        | GrammarExpectation.PropertyKey(spec, ctx) -> spec.Name, "Property", $"{ctx} property"
        | GrammarExpectation.ClosingKeyword word -> $"end {word}", "Keyword", $"Close {word}"
        | GrammarExpectation.UnitKindKeyword -> "<unit-kind>", "Keyword", "Unit module kind"
        | GrammarExpectation.ImportKindKeyword -> "<import-kind>", "Keyword", "Import unit kind"
        | GrammarExpectation.SymbolRef kind -> $"<{kind}>", "Reference", $"Symbol reference ({kind})"
        | GrammarExpectation.ValueDomain(propKey, values) ->
            let joined = String.Join(" | ", values)
            joined, "Value", $"Allowed values for '{propKey}'"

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
            headerStarters @ config.ModuleStarters kind @ blockStarters @ anonStarters
        | GrammarScope.Block(keyword, _, _) ->
            let custom = config.BlockStarters keyword
            let coreBlock =
                if eqCI keyword "type" then
                    [ kw "int" "Integer field"
                      kw "string" "String field"
                      kw "decimal" "Decimal field"
                      kw "bool" "Boolean field"
                      kw "optional" "Optional field modifier"
                      kw "array" "Fixed primitive array" ]
                elif eqCI keyword "ports" then
                    [ kw "input" "Declare input port"
                      kw "output" "Declare output port"
                      kw "param" "Declare parameter port"
                      kw "default" "Declare default input/output port" ]
                else
                    []
            custom @ coreBlock @ [ GrammarExpectation.ClosingKeyword keyword ]

    let lineTransitions (alphabet: LanguageAlphabet) (config: GrammarConfig) (scope: GrammarScope) (lineTokens: SyntaxToken list) : GrammarExpectation list =
        match config.CustomTransitions |> List.tryPick (fun f -> f scope lineTokens) with
        | Some custom -> custom
        | None ->
            match lineTokens with
            | [] -> containerStarters alphabet config scope
            | [ t ] when eqCI t.Text "module" ->
                alphabet.ModuleKeywords
                |> Set.toList
                |> List.sort
                |> List.map (fun m -> kw m $"{m} module")
            | [ t ] when eqCI t.Text "import" ->
                UnitManifest.definitions alphabet.Units
                |> Array.map (fun d -> kw d.Keyword $"Import {d.ModuleKeyword} units")
                |> Array.toList
            | [ t; _ ] when eqCI t.Text "import" ->
                [ kw "from" "Source namespace" ]
            | [ t; _; f ] when eqCI t.Text "import" && eqCI f.Text "from" ->
                [ GrammarExpectation.SymbolRef "namespace" ]
            | [ keyTok; eqTok ] when eqTok.LexKind = TokenKind.Eq ->
                let k = keyTok.Text.Trim().ToLowerInvariant()
                match config.PropertyValueDomains |> Map.tryFind k with
                | Some values -> [ GrammarExpectation.ValueDomain(keyTok.Text, values) ]
                | None -> []
            | _ -> []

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
        let mutable lineStart = clamped
        while lineStart > 0 && text.[lineStart - 1] <> '\n' do
            lineStart <- lineStart - 1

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
                let prefix = if len <= 0 then "" else last.Text.[0 .. len - 1]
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
