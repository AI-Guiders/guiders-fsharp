namespace AIGuiders.Platform.Modeling.Language.Parse.Project

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>Self-describing language specification (<c>module language &lt;name&gt;</c>) projected via <see cref="Construct"/> into <see cref="LanguageAlphabet"/>.</summary>
module LanguageDefinition =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    /// Minimal bootstrap alphabet for parsing `module language <name>` definitions.
    let bootstrapAlphabet : LanguageAlphabet =
        { LanguageAlphabet.empty "language-bootstrap" with
            UnitFileExtensions = [ ".lang" ]
            ModuleKeywords = set [ "language" ]
            AnonymousBlockKeywords =
                set
                    [ "extensions"
                      "literals"
                      "keywords"
                      "units"
                      "blocks"
                      "with"
                      "aliases"
                      "operators"
                      "subgrammars" ]
            SuppressChildBlocksIn =
                set
                    [ "extensions"
                      "literals"
                      "keywords"
                      "units"
                      "with"
                      "aliases"
                      "operators"
                      "subgrammars" ] }
        |> LanguageAlphabet.normalize

    let private parseAliasPattern (raw: string) : HeaderPatternSegment list =
        let tokens =
            Lexer.tokenizeDefault raw
            |> Seq.filter (fun t -> t.Kind <> TokenKind.Newline && t.Kind <> TokenKind.Eof)
            |> Seq.toList

        let rec loop acc (toks: Token list) =
            match toks with
            | [] -> List.rev acc
            | { Token.Kind = TokenKind.Ident; Value = "_" } :: rest ->
                loop (HeaderPatternSegment.WildcardOne :: acc) rest
            | { Token.Kind = TokenKind.DotDot } :: rest ->
                loop (HeaderPatternSegment.Wildcard :: acc) rest
            | { Token.Kind = TokenKind.Ident; Value = word } :: rest ->
                loop (HeaderPatternSegment.Literal word :: acc) rest
            | _ :: rest ->
                loop acc rest

        loop [] tokens

    let private parseAliasTarget (raw: string) : HeaderTarget option =
        let tokens =
            Lexer.tokenizeDefault raw
            |> Seq.filter (fun t -> t.Kind <> TokenKind.Newline && t.Kind <> TokenKind.Eof)
            |> Seq.toList

        match tokens with
        | [ { Token.Kind = TokenKind.Ident; Value = kindKw }; { Token.Kind = TokenKind.Ident; Value = modKind } ]
            when eqCI kindKw "module" ->
            Some(HeaderTarget.OpenModule modKind)
        | [ { Token.Kind = TokenKind.Ident; Value = kindKw }; { Token.Kind = TokenKind.Ident; Value = blkKind } ]
            when eqCI kindKw "block" ->
            Some(HeaderTarget.OpenBlock blkKind)
        | [ { Token.Kind = TokenKind.Ident; Value = blkKind } ] ->
            Some(HeaderTarget.OpenBlock blkKind)
        | _ -> None

    let private extractPropertyItems (prop: PropertySyntax) : string list =
        match prop.Value with
        | PropertyValueSyntax.BracketList items
        | PropertyValueSyntax.CommaList items ->
            items
            |> Array.map (fun item -> PipeTable.unquote item.Text)
            |> Array.filter (fun s -> not (String.IsNullOrWhiteSpace s))
            |> Array.toList
        | PropertyValueSyntax.StringLiteral s when not (String.IsNullOrWhiteSpace s) ->
            [ s.Trim() ]
        | _ ->
            PipeTable.splitBracketOrCommaItems prop.ValueText
            |> Array.toList

    let private parseRole (raw: string) =
        match raw.Trim().ToLowerInvariant() with
        | "declaration" -> UnitManifestRole.Declaration
        | "root" -> UnitManifestRole.Root
        | _ -> UnitManifestRole.Consumer

    let parseWithCompanionTables
        (unitsTable: string option)
        (operatorsTable: string option)
        (subgrammarsTable: string option)
        (langText: string)
        : LanguageAlphabet =
        let env = UnitGrammar.parseUnit bootstrapAlphabet "language" id langText

        let mutable unitExts : string list = []
        let mutable projExts : string list = []
        let mutable entryKws : string list = []
        let headerOnlyModules = ResizeArray<string>()
        let namedBlocks = ResizeArray<string>()
        let anonBlocks = ResizeArray<string>()
        let controlKws = ResizeArray<string>()
        let colonWeighted = ResizeArray<string>()
        let suppressIn = ResizeArray<string>()
        let bodylessBlocks = ResizeArray<string>()
        let allowedByParent = Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
        let triggersByBlock = Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
        let headerRules = ResizeArray<HeaderRule>()
        let prefixClassifiers = ResizeArray<PrefixLiteralClassifier>()
        let identClassifiers = ResizeArray<IdentLiteralClassifier>()
        let asNumberKinds = ResizeArray<string>()
        let asStringKinds = ResizeArray<string>()
        let unitEntries = ResizeArray<UnitManifestEntry>()
        let opEntries = ResizeArray<OperatorManifestEntry>()
        let subEntries = ResizeArray<SubgrammarManifestEntry>()

        let addSetEntry (dict: Dictionary<string, HashSet<string>>) (key: string) (value: string) =
            let k = key.Trim().ToLowerInvariant()
            let v = value.Trim().ToLowerInvariant()
            if k.Length > 0 && v.Length > 0 then
                match dict.TryGetValue k with
                | true, bucket -> bucket.Add v |> ignore
                | false, _ ->
                    let bucket = HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    bucket.Add v |> ignore
                    dict.[k] <- bucket

        let unitsDecl : Construct.Declaration<UnitManifestEntry> =
            { Name = "units"
              Vocabulary = [ "unit"; "import_as"; "role" ]
              CellsToRow = fun m ->
                  { UnitKeyword = Construct.requireCell m "units" "<unit>" "unit"
                    ImportKeyword = Construct.tryCell m "import_as"
                    Role = Construct.tryCell m "role" |> Option.defaultValue "consumer" |> parseRole }
              ConstructRow = unitEntries.Add }

        let blocksDecl : Construct.Declaration<unit> =
            { Name = "blocks"
              Vocabulary = [ "keyword"; "form"; "suppress_children"; "allowed_in"; "bodyless"; "bodyless_when" ]
              CellsToRow = fun m ->
                  let bkw = Construct.requireCell m "blocks" "<block>" "keyword"
                  let form = Construct.tryCell m "form" |> Option.defaultValue "anonymous"
                  if eqCI form "named" then namedBlocks.Add bkw else anonBlocks.Add bkw
                  if Construct.tryCell m "suppress_children" |> Construct.tryParseBool |> Option.defaultValue false then
                      suppressIn.Add bkw
                  if Construct.tryCell m "bodyless" |> Construct.tryParseBool |> Option.defaultValue false then
                      bodylessBlocks.Add bkw
                  match Construct.tryCell m "allowed_in" with
                  | Some raw when not (eqCI raw "any") && raw <> "*" ->
                      for parent in PipeTable.splitCsv raw do
                          addSetEntry allowedByParent parent bkw
                  | _ -> ()
                  match Construct.tryCell m "bodyless_when" with
                  | Some raw ->
                      for trig in PipeTable.splitCsv raw do
                          addSetEntry triggersByBlock bkw trig
                  | None -> ()
              ConstructRow = ignore }

        let aliasesDecl : Construct.Declaration<HeaderRule option> =
            { Name = "aliases"
              Vocabulary = [ "phrase"; "target"; "bodyless" ]
              CellsToRow = fun m ->
                  let pat = Construct.requireCell m "aliases" "<alias>" "phrase" |> parseAliasPattern
                  let targetOpt = Construct.requireCell m "aliases" "<alias>" "target" |> parseAliasTarget
                  let bodyless = Construct.tryCell m "bodyless" |> Construct.tryParseBool |> Option.defaultValue false
                  match pat, targetOpt with
                  | (_ :: _), Some target ->
                      Some { Pattern = pat; Target = target; IdSlot = None; Bodyless = bodyless }
                  | _ -> None
              ConstructRow = Option.iter headerRules.Add }

        let operatorsDecl : Construct.Declaration<OperatorManifestEntry> =
            { Name = "operators"
              Vocabulary = [ "id"; "syntax"; "composition"; "kind"; "scopes" ]
              CellsToRow = fun m ->
                  { Id = Construct.requireCell m "operators" "<operator>" "id"
                    Syntax = Construct.requireCell m "operators" "<operator>" "syntax"
                    Composition = Construct.tryCell m "composition" |> Option.defaultValue ""
                    Kind = Construct.tryCell m "kind" |> Option.defaultValue "atom" |> OperatorManifestKind.parse
                    Scopes = Construct.tryCell m "scopes" |> Option.map PipeTable.splitCsv |> Option.defaultValue [||] }
              ConstructRow = opEntries.Add }

        let subgrammarsDecl : Construct.Declaration<SubgrammarManifestEntry> =
            { Name = "subgrammars"
              Vocabulary = [ "id"; "kind"; "operators"; "scopes"; "ast_node" ]
              CellsToRow = fun m ->
                  { Id = Construct.requireCell m "subgrammars" "<subgrammar>" "id"
                    Kind = Construct.tryCell m "kind" |> Option.defaultValue "construct" |> SubgrammarManifestKind.parse
                    Operators = Construct.tryCell m "operators" |> Option.map PipeTable.splitCsv |> Option.defaultValue [||]
                    Scopes = Construct.tryCell m "scopes" |> Option.map PipeTable.splitCsv |> Option.defaultValue [||]
                    AstNodeName = Construct.tryCell m "ast_node" |> Option.defaultValue "" }
              ConstructRow = subEntries.Add }

        for blk in env.View.Blocks do
            let kw = blk.Opener.Keyword.Trim().ToLowerInvariant()
            let view = UnitGrammar.view blk.Members
            match kw with
            | "extensions" ->
                for p in view.Properties do
                    match p.Key.Trim().ToLowerInvariant() with
                    | "unit" | "units" -> unitExts <- extractPropertyItems p
                    | "project" | "projects" -> projExts <- extractPropertyItems p
                    | "entry" | "entries" -> entryKws <- extractPropertyItems p
                    | _ -> ()
            | "literals" ->
                for p in view.Properties do
                    match p.Key.Trim().ToLowerInvariant() with
                    | "prefix" ->
                        for name in extractPropertyItems p do
                            StandardLiteralClassifiers.tryFindPrefix name |> Option.iter prefixClassifiers.Add
                    | "ident" ->
                        for name in extractPropertyItems p do
                            StandardLiteralClassifiers.tryFindIdent name |> Option.iter identClassifiers.Add
                    | "as_number" -> asNumberKinds.AddRange(extractPropertyItems p)
                    | "as_string" -> asStringKinds.AddRange(extractPropertyItems p)
                    | _ -> ()
            | "keywords" ->
                for p in view.Properties do
                    match p.Key.Trim().ToLowerInvariant() with
                    | "control" -> controlKws.AddRange(extractPropertyItems p)
                    | "header_only_modules" -> headerOnlyModules.AddRange(extractPropertyItems p)
                    | "colon_weighted" -> colonWeighted.AddRange(extractPropertyItems p)
                    | _ -> ()
            | "units" -> Construct.projectAst unitsDecl None "unit" blk.Members
            | "blocks" -> Construct.projectAst blocksDecl None "keyword" blk.Members
            | "aliases" -> Construct.projectAst aliasesDecl None "phrase" blk.Members
            | "operators" -> Construct.projectAst operatorsDecl None "id" blk.Members
            | "subgrammars" -> Construct.projectAst subgrammarsDecl None "id" blk.Members
            | _ -> ()

        let unitsManifest =
            match unitsTable with
            | Some tbl when unitEntries.Count = 0 -> UnitManifest.ofPipeTable tbl
            | _ -> { Entries = unitEntries.ToArray() }

        let subgrammarManifest =
            match operatorsTable, subgrammarsTable with
            | Some opTbl, Some subTbl when opEntries.Count = 0 && subEntries.Count = 0 ->
                SubgrammarRegistry.ofTables opTbl subTbl
            | _ ->
                { Operators = opEntries.ToArray()
                  Subgrammars = subEntries.ToArray() }

        let toMap (dict: Dictionary<string, HashSet<string>>) =
            dict |> Seq.map (fun kv -> kv.Key, Set.ofSeq kv.Value) |> Map.ofSeq

        { LanguageAlphabet.empty env.Id with
            UnitFileExtensions = unitExts
            ProjectFileExtensions = projExts
            EntryKeywords = entryKws
            HeaderOnlyModuleKeywords = Set.ofSeq headerOnlyModules
            NamedBlockKeywords = Set.ofSeq namedBlocks
            AnonymousBlockKeywords = Set.ofSeq anonBlocks
            ControlKeywords = Set.ofSeq controlKws
            ColonWeightedBlockKeywords = Set.ofSeq colonWeighted
            HeaderRules = List.ofSeq headerRules
            SuppressChildBlocksIn = Set.ofSeq suppressIn
            AllowedSubBlocksByContainer = toMap allowedByParent
            BodylessBlockKeywords = Set.ofSeq bodylessBlocks
            BodylessBlockTriggers = toMap triggersByBlock
            PrefixLiterals = List.ofSeq prefixClassifiers
            IdentLiterals = List.ofSeq identClassifiers
            LiteralKindsAsNumberSyntax = Set.ofSeq asNumberKinds
            LiteralKindsAsStringSyntax = Set.ofSeq asStringKinds
            Subgrammars = subgrammarManifest
            Units = unitsManifest }
        |> LanguageAlphabet.normalize

    let parse (langText: string) : LanguageAlphabet =
        parseWithCompanionTables None None None langText
