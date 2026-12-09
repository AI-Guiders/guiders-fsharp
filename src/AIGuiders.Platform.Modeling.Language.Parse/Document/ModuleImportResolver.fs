namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

type ResolvedImportUnit =
    { Entry: UnitIndexEntry
      ImportKeyword: string option
      Alias: string option }

type ImportResolutionResult =
    { ResolvedUnits: ResolvedImportUnit[]
      Diagnostics: LanguageDiagnostic[] }

/// <summary>Resolves module <c>import</c> directives against a <see cref="UnitIndex"/> and <see cref="LanguageAlphabet"/>.</summary>
module ModuleImportResolver =

    let private spanToDiagnostic
        (sourceText: string)
        (span: TextSpan)
        (code: string)
        (severity: LanguageDiagnosticSeverity)
        (message: string)
        : LanguageDiagnostic =
        let line, col = RuleChecks.positionOf sourceText span.Start
        let endLine, endCol = RuleChecks.positionOf sourceText span.End
        LanguageDiagnostic.create line col endLine endCol message severity
        |> LanguageDiagnostic.withCode code

    let resolve
        (alphabet: LanguageAlphabet)
        (index: UnitIndex)
        (sourceText: string)
        (imports: ImportDeclarationSyntax[])
        : ImportResolutionResult =
        let resolved = ResizeArray<ResolvedImportUnit>()
        let diagnostics = ResizeArray<LanguageDiagnostic>()
        let seenDirectives = HashSet<string>(StringComparer.OrdinalIgnoreCase)
        let seenUnitPaths = HashSet<string>(StringComparer.OrdinalIgnoreCase)

        for imp in imports do
            let impKw = imp.Kind |> Option.defaultValue ""
            let targetNs = imp.TargetPath.Text

            let key = $"{impKw}|{targetNs}"
            if not (seenDirectives.Add key) then
                let desc = LanguageRules.descriptor LanguageRule.DuplicateDeclaration
                diagnostics.Add(
                    spanToDiagnostic
                        sourceText
                        imp.Span
                        desc.Code
                        LanguageDiagnosticSeverity.Warning
                        $"Duplicate import of '{impKw}' from '{targetNs}'.")
            else
                let importDefOpt =
                    imp.ImportDef
                    |> Option.orElseWith (fun () ->
                        if String.IsNullOrWhiteSpace impKw then None
                        else UnitManifest.tryFindByImportKeyword alphabet.Units impKw)

                match importDefOpt with
                | None ->
                    let desc = LanguageRules.descriptor LanguageRule.UnresolvedImportOrReference
                    diagnostics.Add(
                        spanToDiagnostic
                            sourceText
                            imp.Span
                            desc.Code
                            desc.Severity
                            $"Unknown import kind '{impKw}' for namespace '{targetNs}'.")
                | Some def ->
                    let matches = index.FindForKind(targetNs, def.Keyword, def.ModuleKeyword)
                    if matches.IsEmpty then
                        let desc = LanguageRules.descriptor LanguageRule.UnresolvedImportOrReference
                        diagnostics.Add(
                            spanToDiagnostic
                                sourceText
                                imp.Span
                                desc.Code
                                desc.Severity
                                $"Unresolved import '{def.Keyword}' from namespace '{targetNs}'.")
                    else
                        for entry in matches do
                            if seenUnitPaths.Add entry.Path then
                                resolved.Add
                                    { Entry = entry
                                      ImportKeyword = Some def.Keyword
                                      Alias = imp.Alias }

        { ResolvedUnits = resolved.ToArray()
          Diagnostics = diagnostics.ToArray() }
