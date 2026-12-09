namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System
open System.Collections.Concurrent

/// <summary>Language rule identifier (SSOT).</summary>
[<RequireQualifiedAccess>]
type LanguageRule =
    | ExtraEndBlock
    | MismatchedEndKeyword
    | MismatchedEndIdentifier
    | UnclosedBlock
    | EmptyOutlineSpan
    | RoundTripOutlineChanged
    | ImportAfterCode
    | UnclosedToken
    | UnexpectedToken
    | ParseError
    | InvalidUnitHeader
    | UnexpectedStatement
    | DuplicateDeclaration
    | MissingRequiredMember
    | UnknownPropertyOrColumn
    | InvalidValueLiteral
    | MalformedTable
    | ScopeMismatch
    | UnresolvedImportOrReference
    | TypeMismatch

/// <summary>Self-contained rule/checker descriptor: owns its Id, Code, Severity, Title, and typed Exception factory.</summary>
and [<CustomEquality; NoComparison>] LanguageRuleDescriptor =
    { Id: string
      Rule: LanguageRule
      Code: string
      Severity: LanguageDiagnosticSeverity
      Title: string
      CreateException: string * int option -> LanguageParseException }

    override this.Equals(obj) =
        match obj with
        | :? LanguageRuleDescriptor as other ->
            String.Equals(this.Id, other.Id, StringComparison.OrdinalIgnoreCase)
        | _ -> false

    override this.GetHashCode() = StringComparer.OrdinalIgnoreCase.GetHashCode(this.Id)

/// <summary>Base parse/validation exception owned by a required <see cref="LanguageRuleDescriptor"/>.</summary>
and LanguageParseException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit Exception(message)

    new(message: string, ?sourceOffset: int) =
        LanguageParseException(LanguageRules.descriptor LanguageRule.ParseError, message, ?sourceOffset = sourceOffset)

    member _.SourceOffset = sourceOffset |> Option.toNullable
    member _.Descriptor = descriptor
    member _.Rule = descriptor.Rule
    member _.Code = descriptor.Code
    member _.Severity = descriptor.Severity

and LanguageBlockBalanceException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)

and LanguageUnclosedTokenException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(message: string, ?sourceOffset: int) =
        LanguageUnclosedTokenException(LanguageRules.descriptor LanguageRule.UnclosedToken, message, ?sourceOffset = sourceOffset)

and LanguageUnexpectedTokenException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(message: string, ?sourceOffset: int) =
        LanguageUnexpectedTokenException(LanguageRules.descriptor LanguageRule.UnexpectedToken, message, ?sourceOffset = sourceOffset)

and LanguageUnitHeaderException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(message: string, ?sourceOffset: int) =
        LanguageUnitHeaderException(LanguageRules.descriptor LanguageRule.InvalidUnitHeader, message, ?sourceOffset = sourceOffset)

and LanguageUnexpectedStatementException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(message: string, ?sourceOffset: int) =
        LanguageUnexpectedStatementException(LanguageRules.descriptor LanguageRule.UnexpectedStatement, message, ?sourceOffset = sourceOffset)

and LanguageDuplicateDeclarationException(descriptor: LanguageRuleDescriptor, identifier: string, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(identifier: string, message: string, ?sourceOffset: int) =
        LanguageDuplicateDeclarationException(LanguageRules.descriptor LanguageRule.DuplicateDeclaration, identifier, message, ?sourceOffset = sourceOffset)
    member _.Identifier = identifier

and LanguageMissingMemberException(descriptor: LanguageRuleDescriptor, memberName: string, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(memberName: string, message: string, ?sourceOffset: int) =
        LanguageMissingMemberException(LanguageRules.descriptor LanguageRule.MissingRequiredMember, memberName, message, ?sourceOffset = sourceOffset)
    member _.MemberName = memberName

and LanguageUnknownPropertyException(descriptor: LanguageRuleDescriptor, propertyName: string, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(propertyName: string, message: string, ?sourceOffset: int) =
        LanguageUnknownPropertyException(LanguageRules.descriptor LanguageRule.UnknownPropertyOrColumn, propertyName, message, ?sourceOffset = sourceOffset)
    member _.PropertyName = propertyName

and LanguageInvalidValueException(descriptor: LanguageRuleDescriptor, message: string, ?propertyName: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(message: string, ?propertyName: string, ?sourceOffset: int) =
        LanguageInvalidValueException(LanguageRules.descriptor LanguageRule.InvalidValueLiteral, message, ?propertyName = propertyName, ?sourceOffset = sourceOffset)
    member _.PropertyName = propertyName

and LanguageTableStructureException(descriptor: LanguageRuleDescriptor, tableName: string, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(tableName: string, message: string, ?sourceOffset: int) =
        LanguageTableStructureException(LanguageRules.descriptor LanguageRule.MalformedTable, tableName, message, ?sourceOffset = sourceOffset)
    member _.TableName = tableName

and LanguageScopeMismatchException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(message: string, ?sourceOffset: int) =
        LanguageScopeMismatchException(LanguageRules.descriptor LanguageRule.ScopeMismatch, message, ?sourceOffset = sourceOffset)

and LanguageUnresolvedReferenceException(descriptor: LanguageRuleDescriptor, target: string, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(target: string, message: string, ?sourceOffset: int) =
        LanguageUnresolvedReferenceException(LanguageRules.descriptor LanguageRule.UnresolvedImportOrReference, target, message, ?sourceOffset = sourceOffset)
    member _.Target = target

and LanguageTypeMismatchException(descriptor: LanguageRuleDescriptor, message: string, ?sourceOffset: int) =
    inherit LanguageParseException(descriptor, message, ?sourceOffset = sourceOffset)
    new(message: string, ?sourceOffset: int) =
        LanguageTypeMismatchException(LanguageRules.descriptor LanguageRule.TypeMismatch, message, ?sourceOffset = sourceOffset)

/// <summary>Registry of rule/checker descriptors for L(Sigma) languages.</summary>
and LanguageRules private () =

    static let mk id rule code defaultSeverity ctor =
        let rec d =
            { Id = id
              Rule = rule
              Code = code
              Severity = defaultSeverity
              Title = id
              CreateException = fun (msg, off) -> ctor d msg off }
        d

    static let builtinDescriptors =
        [ mk "ExtraEndBlock" LanguageRule.ExtraEndBlock "LP001" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageBlockBalanceException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "MismatchedEndKeyword" LanguageRule.MismatchedEndKeyword "LP002" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageBlockBalanceException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "MismatchedEndIdentifier" LanguageRule.MismatchedEndIdentifier "LP003" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageBlockBalanceException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "UnclosedBlock" LanguageRule.UnclosedBlock "LP004" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageBlockBalanceException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "EmptyOutlineSpan" LanguageRule.EmptyOutlineSpan "LP005" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageParseException(d, msg, ?sourceOffset = off))
          mk "RoundTripOutlineChanged" LanguageRule.RoundTripOutlineChanged "LP007" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageParseException(d, msg, ?sourceOffset = off))
          mk "ImportAfterCode" LanguageRule.ImportAfterCode "LP008" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageUnitHeaderException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "ParseError" LanguageRule.ParseError "LP009" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageParseException(d, msg, ?sourceOffset = off))
          mk "InvalidUnitHeader" LanguageRule.InvalidUnitHeader "LP010" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageUnitHeaderException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "UnexpectedStatement" LanguageRule.UnexpectedStatement "LP011" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageUnexpectedStatementException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "DuplicateDeclaration" LanguageRule.DuplicateDeclaration "LP012" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageDuplicateDeclarationException(d, "", msg, ?sourceOffset = off) :> LanguageParseException)
          mk "MissingRequiredMember" LanguageRule.MissingRequiredMember "LP013" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageMissingMemberException(d, "", msg, ?sourceOffset = off) :> LanguageParseException)
          mk "UnknownPropertyOrColumn" LanguageRule.UnknownPropertyOrColumn "LP014" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageUnknownPropertyException(d, "", msg, ?sourceOffset = off) :> LanguageParseException)
          mk "InvalidValueLiteral" LanguageRule.InvalidValueLiteral "LP015" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageInvalidValueException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "MalformedTable" LanguageRule.MalformedTable "LP016" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageTableStructureException(d, "", msg, ?sourceOffset = off) :> LanguageParseException)
          mk "ScopeMismatch" LanguageRule.ScopeMismatch "LP017" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageScopeMismatchException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "UnresolvedImportOrReference" LanguageRule.UnresolvedImportOrReference "LP018" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageUnresolvedReferenceException(d, "", msg, ?sourceOffset = off) :> LanguageParseException)
          mk "TypeMismatch" LanguageRule.TypeMismatch "LP019" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageTypeMismatchException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "UnclosedToken" LanguageRule.UnclosedToken "LP020" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageUnclosedTokenException(d, msg, ?sourceOffset = off) :> LanguageParseException)
          mk "UnexpectedToken" LanguageRule.UnexpectedToken "LP021" LanguageDiagnosticSeverity.Error
              (fun d msg off -> LanguageUnexpectedTokenException(d, msg, ?sourceOffset = off) :> LanguageParseException) ]

    static let byRule = builtinDescriptors |> List.map (fun d -> d.Rule, d) |> Map.ofList
    static let byCode = ConcurrentDictionary<string, LanguageRuleDescriptor>(StringComparer.OrdinalIgnoreCase)
    static let byId = ConcurrentDictionary<string, LanguageRuleDescriptor>(StringComparer.OrdinalIgnoreCase)

    static do
        for d in builtinDescriptors do
            byCode.[d.Code] <- d
            byId.[d.Id] <- d

    static member register(descriptor: LanguageRuleDescriptor) =
        byCode.[descriptor.Code] <- descriptor
        byId.[descriptor.Id] <- descriptor

    static member allDescriptors = builtinDescriptors
    static member all = builtinDescriptors |> List.map (fun d -> d.Rule)
    static member descriptor(rule: LanguageRule) = byRule.[rule]
    static member tryById(id: string) =
        match byId.TryGetValue id with
        | true, d -> Some d
        | false, _ -> None
    static member code(rule: LanguageRule) = byRule.[rule].Code
    static member severity(rule: LanguageRule) = byRule.[rule].Severity
    static member title(rule: LanguageRule) = byRule.[rule].Title
    static member tryOfCode(value: string) =
        match byCode.TryGetValue value with
        | true, d -> Some d.Rule
        | false, _ -> None
    static member createException (rule: LanguageRule) (message: string) (sourceOffset: int option) =
        byRule.[rule].CreateException(message, sourceOffset)
    static member raiseRule (rule: LanguageRule) (message: string) (sourceOffset: int option) =
        raise (byRule.[rule].CreateException(message, sourceOffset))

/// <summary>Data-driven checker manifest loaded from a <c>module registry rules</c> pipe table.</summary>
type RuleManifest =
    { Checkers: Map<string, LanguageDiagnosticSeverity> }

module RuleManifest =

    let empty : RuleManifest = { Checkers = Map.empty }

    let private parseSeverity (raw: string) =
        match raw.Trim().ToLowerInvariant() with
        | "warning" | "warn" -> LanguageDiagnosticSeverity.Warning
        | "info" | "information" -> LanguageDiagnosticSeverity.Information
        | _ -> LanguageDiagnosticSeverity.Error

    let ofPipeTable (tableText: string) : RuleManifest =
        if String.IsNullOrWhiteSpace tableText then
            empty
        else
            let lines =
                tableText.Split([| '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries)
                |> Array.map (fun l -> l.Trim())
                |> Array.filter (fun l -> l.StartsWith('|'))

            if lines.Length <= 1 then
                empty
            else
                let checkers =
                    lines.[1..]
                    |> Array.choose (fun line ->
                        let cells = line.Split('|', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
                        if cells.Length >= 2 && not (cells.[0] |> Seq.forall (fun c -> c = '-' || c = ':')) then
                            Some(cells.[0], parseSeverity cells.[1])
                        else
                            None)
                    |> Map.ofArray
                { Checkers = checkers }

    let isCheckerEnabled (manifest: RuleManifest) (checkerId: string) =
        manifest.Checkers.IsEmpty || manifest.Checkers.ContainsKey checkerId

    let configuredSeverity (manifest: RuleManifest) (checkerId: string) (fallback: LanguageDiagnosticSeverity) =
        manifest.Checkers
        |> Map.tryFind checkerId
        |> Option.defaultValue fallback

/// <summary>Localized rule templates loaded from <c>module texts</c> pipe tables (<c>| target | label |</c>).</summary>
type RuleTexts =
    { TemplatesByLanguage: Map<string, Map<string, string>> }

module RuleTexts =

    let empty : RuleTexts = { TemplatesByLanguage = Map.empty }

    let parseTemplates (tableText: string) : Map<string, string> =
        if String.IsNullOrWhiteSpace tableText then
            Map.empty
        else
            let lines =
                tableText.Split([| '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries)
                |> Array.map (fun l -> l.Trim())
                |> Array.filter (fun l -> l.StartsWith('|'))

            if lines.Length <= 1 then
                Map.empty
            else
                lines.[1..]
                |> Array.choose (fun line ->
                    let normalized = line.Replace(@"\|", "\u001F")
                    let cells = normalized.Split('|', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
                    if cells.Length >= 2 && not (cells.[0] |> Seq.forall (fun c -> c = '-' || c = ':')) then
                        let key =
                            if cells.[0].StartsWith("rule.", StringComparison.OrdinalIgnoreCase) then
                                cells.[0].Substring(5)
                            else
                                cells.[0]
                        let label = cells.[1].Replace("\u001F", "|")
                        Some(key, label)
                    else
                        None)
                |> Map.ofArray

    let withLanguage (language: string) (tableText: string) (texts: RuleTexts) : RuleTexts =
        let key = language.Trim().ToLowerInvariant()
        let parsed = parseTemplates tableText
        { TemplatesByLanguage = texts.TemplatesByLanguage |> Map.add key parsed }

    let tryResolveText (texts: RuleTexts) (key: string) (language: string option) : string option =
        let normalizedKey =
            if key.StartsWith("rule.", StringComparison.OrdinalIgnoreCase) then key.Substring(5) else key
        let langKey =
            language
            |> Option.map (fun l -> l.Trim().ToLowerInvariant())
            |> Option.defaultValue "en"
        let exact =
            texts.TemplatesByLanguage
            |> Map.tryFind langKey
            |> Option.bind (Map.tryFind normalizedKey)
        let prefix =
            if exact.IsSome then exact
            else
                texts.TemplatesByLanguage
                |> Map.tryPick (fun k v ->
                    if langKey.StartsWith(k, StringComparison.OrdinalIgnoreCase) || k.StartsWith(langKey, StringComparison.OrdinalIgnoreCase) then
                        v |> Map.tryFind normalizedKey
                    else
                        None)
        if prefix.IsSome then prefix
        else
            texts.TemplatesByLanguage
            |> Map.tryFind "en"
            |> Option.bind (Map.tryFind normalizedKey)

    let formatMessage (texts: RuleTexts) (key: string) (language: string option) ([<ParamArray>] args: obj[]) : string =
        match tryResolveText texts key language with
        | Some template -> String.Format(System.Globalization.CultureInfo.InvariantCulture, template, args)
        | None -> key
