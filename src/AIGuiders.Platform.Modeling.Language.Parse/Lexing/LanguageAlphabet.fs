namespace AIGuiders.Platform.Modeling.Language.Parse.Lexing

open System
open AIGuiders.Platform.Modeling.Language.Parse.Core

/// <summary>Outcome of a pluggable lexical classifier supplied by a language alphabet Sigma.</summary>
[<RequireQualifiedAccess>]
type LiteralScanResult =
    | Matched of kind: string * value: string * nextIndex: int
    | Error of message: string * offset: int

/// <summary>Prefix-triggered literal classifier (e.g. `#rrggbb` hex colors or `-Nd` relative days).</summary>
type PrefixLiteralClassifier =
    { Kind: string
      TriggerChars: Set<char>
      TryScan: string -> int -> LiteralScanResult option }

/// <summary>Identifier-extending literal classifier (e.g. `UTC+3` or `Europe/Moscow`).</summary>
type IdentLiteralClassifier =
    { Kind: string
      TryExtendIdent: string -> int -> int -> string -> LiteralScanResult option }

/// <summary>Opt-in literal classifiers extracted from DashSpecLexer.</summary>
module StandardLiteralClassifiers =

    let private isIdentStart (c: char) =
        Char.IsLetter c || c = '_' || Char.IsDigit c

    let private isIdentPart (c: char) = Char.IsLetterOrDigit c || c = '_'

    let private ianaRegionPrefixes =
        set
            [ "Africa"; "America"; "Antarctica"; "Arctic"; "Asia"; "Atlantic"
              "Australia"; "Brazil"; "Canada"; "Chile"; "Europe"; "Indian"
              "Mexico"; "Pacific"; "US"; "CET"; "CST6CDT"; "EET"; "EST"
              "EST5EDT"; "Etc"; "HST"; "MET"; "MST"; "MST7MDT"; "PST8PDT"; "WET" ]

    let hexColor : PrefixLiteralClassifier =
        { Kind = "HexColor"
          TriggerChars = set [ '#' ]
          TryScan = fun text start ->
              if start < text.Length && text.[start] = '#' then
                  let mutable i = start + 1
                  while i < text.Length && Uri.IsHexDigit(text.[i]) do
                      i <- i + 1
                  let hexLen = i - (start + 1)
                  if hexLen = 3 || hexLen = 6 then
                      Some(LiteralScanResult.Matched("HexColor", text.[start .. i - 1], i))
                  else
                      Some(LiteralScanResult.Error($"Invalid hex color at position {start}. Use #rgb or #rrggbb.", start))
              else
                  None }

    let relativeDay : PrefixLiteralClassifier =
        { Kind = "RelativeDay"
          TriggerChars = set [ '-' ]
          TryScan = fun text start ->
              if start + 1 < text.Length && text.[start] = '-' && Char.IsDigit text.[start + 1] then
                  let mutable i = start + 1
                  while i < text.Length && (Char.IsDigit text.[i] || text.[i] = 'd' || text.[i] = 'D') do
                      i <- i + 1
                  Some(LiteralScanResult.Matched("RelativeDay", text.[start .. i - 1], i))
              else
                  None }

    let timeShift : IdentLiteralClassifier =
        { Kind = "TimeShift"
          TryExtendIdent = fun text start afterIdent value ->
              if String.Equals(value, "UTC", StringComparison.OrdinalIgnoreCase) then
                  let mutable i = afterIdent
                  if i < text.Length && (text.[i] = '+' || text.[i] = '-') then
                      i <- i + 1
                      while i < text.Length && (Char.IsDigit text.[i] || text.[i] = ':') do
                          i <- i + 1
                  Some(LiteralScanResult.Matched("TimeShift", text.[start .. i - 1], i))
              else
                  None }

    let ianaZone : IdentLiteralClassifier =
        { Kind = "IanaZone"
          TryExtendIdent = fun text start afterIdent firstSegment ->
              let isPrefix =
                  ianaRegionPrefixes
                  |> Set.exists (fun p -> String.Equals(p, firstSegment, StringComparison.OrdinalIgnoreCase))
              if not isPrefix || afterIdent >= text.Length || text.[afterIdent] <> '/' then
                  None
              else
                  let mutable i = afterIdent
                  let mutable err : LiteralScanResult option = None
                  while err.IsNone && i < text.Length && text.[i] = '/' do
                      i <- i + 1
                      if i >= text.Length || not (isIdentStart text.[i]) then
                          err <- Some(LiteralScanResult.Error("IANA zone path requires an identifier after '/'.", i))
                      else
                          i <- i + 1
                          while i < text.Length && isIdentPart text.[i] do
                              i <- i + 1
                  match err with
                  | Some e -> Some e
                  | None -> Some(LiteralScanResult.Matched("IanaZone", text.[start .. i - 1], i)) }

    let tryFindPrefix (name: string) : PrefixLiteralClassifier option =
        match name.Trim().ToLowerInvariant() with
        | "hexcolor" | "hex_color" -> Some hexColor
        | "relativeday" | "relative_day" -> Some relativeDay
        | _ -> None

    let tryFindIdent (name: string) : IdentLiteralClassifier option =
        match name.Trim().ToLowerInvariant() with
        | "timeshift" | "time_shift" -> Some timeShift
        | "ianazone" | "iana_zone" -> Some ianaZone
        | _ -> None

[<RequireQualifiedAccess>]
type HeaderPatternSegment =
    | Literal of word: string
    | WildcardOne
    | Slot of name: string
    | Wildcard

[<RequireQualifiedAccess>]
type HeaderTarget =
    | OpenModule of kind: string
    | OpenBlock of kind: string
    | OpenSlotBlock of slotName: string

type HeaderRule =
    { Pattern: HeaderPatternSegment list
      Target: HeaderTarget
      IdSlot: string option
      Bodyless: bool }

[<RequireQualifiedAccess>]
type HeaderMatchResult =
    | MatchedModule of kind: string * id: string
    | MatchedBlock of kind: string * id: string option * bodyless: bool

module HeaderRule =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let tryMatch (rule: HeaderRule) (tokens: Token list) : HeaderMatchResult option =
        let captures = System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)

        let rec loop (pat: HeaderPatternSegment list) (toks: Token list) : Token list option =
            match pat, toks with
            | [], rest -> Some rest
            | [ HeaderPatternSegment.Wildcard ], _ -> Some []
            | HeaderPatternSegment.Wildcard :: _, _ -> None
            | HeaderPatternSegment.Literal expected :: pRest, (tok: Token) :: tRest
                when tok.Kind = TokenKind.Ident && eqCI tok.Value expected ->
                loop pRest tRest
            | HeaderPatternSegment.WildcardOne :: pRest, (tok: Token) :: tRest
                when tok.Kind = TokenKind.Ident || tok.Kind = TokenKind.String ->
                loop pRest tRest
            | HeaderPatternSegment.Slot slotName :: pRest, (tok: Token) :: tRest
                when tok.Kind = TokenKind.Ident || tok.Kind = TokenKind.String ->
                captures.[slotName] <- tok.Value
                loop pRest tRest
            | _ -> None

        match loop rule.Pattern tokens with
        | None -> None
        | Some tail ->
            let resolvedId =
                rule.IdSlot
                |> Option.bind (fun slot ->
                    match captures.TryGetValue slot with
                    | true, v -> Some v
                    | false, _ -> None)
            match rule.Target with
            | HeaderTarget.OpenModule modKind ->
                let modId =
                    resolvedId
                    |> Option.orElseWith (fun () ->
                        match tail with
                        | (tok: Token) :: _ when tok.Kind = TokenKind.Ident -> Some tok.Value
                        | _ -> None)
                modId |> Option.map (fun id -> HeaderMatchResult.MatchedModule(modKind, id))
            | HeaderTarget.OpenBlock blkKind ->
                Some(HeaderMatchResult.MatchedBlock(blkKind, resolvedId, rule.Bodyless))
            | HeaderTarget.OpenSlotBlock slotName ->
                match captures.TryGetValue slotName with
                | true, blkKind -> Some(HeaderMatchResult.MatchedBlock(blkKind, resolvedId, rule.Bodyless))
                | false, _ -> None

    let tryMatchAll (rules: HeaderRule list) (tokens: Token list) : HeaderMatchResult option =
        rules |> List.tryPick (fun r -> tryMatch r tokens)

/// <summary>Formal alphabet Sigma parameterizing L(Sigma) (GUIDERS-FSHARP-ADR-0012).</summary>
type LanguageAlphabet =
    { Name: string
      UnitFileExtensions: string list
      ProjectFileExtensions: string list
      EntryKeywords: string list
      ModuleKeywords: Set<string>
      HeaderOnlyModuleKeywords: Set<string>
      NamedBlockKeywords: Set<string>
      AnonymousBlockKeywords: Set<string>
      ControlKeywords: Set<string>
      CompositeBlockHeaders: (string[] * string) list
      ColonWeightedBlockKeywords: Set<string>
      UnitHeaderAliases: (string * string * string) list
      HeaderRules: HeaderRule list
      SupportsImportStatements: bool
      SupportsFromImportBlock: bool
      SuppressChildBlocksIn: Set<string>
      AllowedSubBlocksByContainer: Map<string, Set<string>>
      BodylessBlockKeywords: Set<string>
      BodylessBlockTriggers: Map<string, Set<string>>
      PrefixLiterals: PrefixLiteralClassifier list
      IdentLiterals: IdentLiteralClassifier list
      LiteralKindsAsNumberSyntax: Set<string>
      LiteralKindsAsStringSyntax: Set<string>
      Subgrammars: SubgrammarManifest
      Units: UnitManifest }

module LanguageAlphabet =

    let private ciSet (items: string seq) =
        items
        |> Seq.map (fun s -> s.Trim().ToLowerInvariant())
        |> Seq.filter (fun s -> s.Length > 0)
        |> Set.ofSeq

    let private ciMap (entries: (string * Set<string>) seq) : Map<string, Set<string>> =
        entries
        |> Seq.map (fun (k, v) -> k.Trim().ToLowerInvariant(), ciSet v)
        |> Map.ofSeq

    let private normalizeExtensions (exts: string list) : string list =
        exts
        |> List.map (fun s -> s.Trim().ToLowerInvariant())
        |> List.filter (fun s -> s.Length > 0)
        |> List.map (fun s -> if s.StartsWith('.') then s else "." + s)
        |> List.distinct

    let empty (name: string) : LanguageAlphabet =
        { Name = name
          UnitFileExtensions = []
          ProjectFileExtensions = []
          EntryKeywords = []
          ModuleKeywords = Set.empty
          HeaderOnlyModuleKeywords = Set.empty
          NamedBlockKeywords = Set.empty
          AnonymousBlockKeywords = Set.empty
          ControlKeywords = Set.empty
          CompositeBlockHeaders = []
          ColonWeightedBlockKeywords = Set.empty
          UnitHeaderAliases = []
          HeaderRules = []
          SupportsImportStatements = true
          SupportsFromImportBlock = true
          SuppressChildBlocksIn = Set.empty
          AllowedSubBlocksByContainer = Map.empty
          BodylessBlockKeywords = Set.empty
          BodylessBlockTriggers = Map.empty
          PrefixLiterals = []
          IdentLiterals = []
          LiteralKindsAsNumberSyntax = Set.empty
          LiteralKindsAsStringSyntax = Set.empty
          Subgrammars = SubgrammarRegistry.empty
          Units = UnitManifest.empty }

    let normalize (alphabet: LanguageAlphabet) : LanguageAlphabet =
        let unitKws =
            alphabet.Units.Entries
            |> Array.map (fun e -> e.UnitKeyword)
            |> ciSet
        { alphabet with
            UnitFileExtensions = normalizeExtensions alphabet.UnitFileExtensions
            ProjectFileExtensions = normalizeExtensions alphabet.ProjectFileExtensions
            EntryKeywords =
                alphabet.EntryKeywords
                |> List.map (fun s -> s.Trim().ToLowerInvariant())
                |> List.filter (fun s -> s.Length > 0)
                |> List.distinct
            ModuleKeywords = Set.union (ciSet alphabet.ModuleKeywords) unitKws
            HeaderOnlyModuleKeywords = ciSet alphabet.HeaderOnlyModuleKeywords
            NamedBlockKeywords = ciSet alphabet.NamedBlockKeywords
            AnonymousBlockKeywords = ciSet alphabet.AnonymousBlockKeywords
            ControlKeywords = ciSet alphabet.ControlKeywords
            CompositeBlockHeaders =
                alphabet.CompositeBlockHeaders
                |> List.map (fun (words, target) ->
                    words |> Array.map (fun w -> w.Trim().ToLowerInvariant()), target.Trim().ToLowerInvariant())
            ColonWeightedBlockKeywords = ciSet alphabet.ColonWeightedBlockKeywords
            UnitHeaderAliases =
                alphabet.UnitHeaderAliases
                |> List.map (fun (kw, sub, target) ->
                    kw.Trim().ToLowerInvariant(), sub.Trim().ToLowerInvariant(), target.Trim().ToLowerInvariant())
            SuppressChildBlocksIn = ciSet alphabet.SuppressChildBlocksIn
            AllowedSubBlocksByContainer =
                alphabet.AllowedSubBlocksByContainer
                |> Map.toSeq
                |> ciMap
            BodylessBlockKeywords = ciSet alphabet.BodylessBlockKeywords
            BodylessBlockTriggers =
                alphabet.BodylessBlockTriggers
                |> Map.toSeq
                |> ciMap
            LiteralKindsAsNumberSyntax = ciSet alphabet.LiteralKindsAsNumberSyntax
            LiteralKindsAsStringSyntax = ciSet alphabet.LiteralKindsAsStringSyntax }

    let isModuleKeyword (alphabet: LanguageAlphabet) (value: string) : bool =
        not (String.IsNullOrWhiteSpace value)
        && (alphabet.ModuleKeywords.Contains(value.Trim().ToLowerInvariant())
            || UnitManifest.isUnitKeyword alphabet.Units value)

    let isHeaderOnlyModuleKeyword (alphabet: LanguageAlphabet) (value: string) : bool =
        not (String.IsNullOrWhiteSpace value)
        && alphabet.HeaderOnlyModuleKeywords.Contains(value.Trim().ToLowerInvariant())

    let isNamedBlockKeyword (alphabet: LanguageAlphabet) (value: string) : bool =
        not (String.IsNullOrWhiteSpace value)
        && alphabet.NamedBlockKeywords.Contains(value.Trim().ToLowerInvariant())

    let isAnonymousBlockKeyword (alphabet: LanguageAlphabet) (value: string) : bool =
        not (String.IsNullOrWhiteSpace value)
        && alphabet.AnonymousBlockKeywords.Contains(value.Trim().ToLowerInvariant())

    let isBlockKeyword (alphabet: LanguageAlphabet) (value: string) : bool =
        isNamedBlockKeyword alphabet value || isAnonymousBlockKeyword alphabet value

    let isCoreKeyword (value: string) : bool =
        match value.Trim().ToLowerInvariant() with
        | "module" | "end" | "import" | "from" | "as" | "namespace" -> true
        | _ -> false

    let isControlKeyword (alphabet: LanguageAlphabet) (value: string) : bool =
        if String.IsNullOrWhiteSpace value then
            false
        else
            let lower = value.Trim().ToLowerInvariant()
            isCoreKeyword lower
            || alphabet.ModuleKeywords.Contains lower
            || UnitManifest.isUnitKeyword alphabet.Units value
            || alphabet.NamedBlockKeywords.Contains lower
            || alphabet.AnonymousBlockKeywords.Contains lower
            || alphabet.ControlKeywords.Contains lower

    let allowsChildBlockIn (alphabet: LanguageAlphabet) (parentIsModule: bool) (containerKind: string option) (childKind: string) : bool =
        match containerKind with
        | None -> true
        | Some parent ->
            let parentLower = parent.Trim().ToLowerInvariant()
            let childLower = childKind.Trim().ToLowerInvariant()
            if not parentIsModule && alphabet.SuppressChildBlocksIn.Contains parentLower then
                false
            else
                match alphabet.AllowedSubBlocksByContainer |> Map.tryFind parentLower with
                | Some allowed -> allowed.Contains childLower
                | None -> true

    let allowsChildBlock (alphabet: LanguageAlphabet) (containerKind: string option) (childKind: string) : bool =
        allowsChildBlockIn alphabet false containerKind childKind
