namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open System.IO
open System.Text.RegularExpressions
open Xunit

/// Architectural gates enforcing "text only at input (Lexer) and output (Printer/Emitter)"
/// and domain-neutrality of L(Sigma) in AIGuiders.Platform.Modeling.Language.Parse.
type TextBoundaryInvariantTests() =

    let parseSrcRoot =
        Path.Combine(__SOURCE_DIRECTORY__, "..", "..", "src", "AIGuiders.Platform.Modeling.Language.Parse")
        |> Path.GetFullPath

    let normalizePath (p: string) = p.Replace('\\', '/')

    let isTextBoundaryExempt (fullPath: string) =
        let norm = normalizePath fullPath
        norm.Contains("/Lexing/", StringComparison.OrdinalIgnoreCase)
        || norm.Contains("/Formatting/", StringComparison.OrdinalIgnoreCase)
        || norm.EndsWith("/Syntax/AstPrinter.fs", StringComparison.OrdinalIgnoreCase)

    let stripLineCommentAndStrings (line: string) =
        let trimmed = line.TrimStart()
        if trimmed.StartsWith("//") || trimmed.StartsWith("(*") then
            ""
        else
            let withoutStrings = Regex.Replace(line, "\"(?:\\\\.|[^\"\\\\])*\"", "\"\"")
            match withoutStrings.IndexOf("//", StringComparison.Ordinal) with
            | idx when idx >= 0 -> withoutStrings.Substring(0, idx)
            | _ -> withoutStrings

    let forbiddenTextPatterns =
        [| Regex(@"\bRegex\b")
           Regex(@"System\.Text\.RegularExpressions")
           Regex(@"\.Split\s*\(")
           Regex(@"\.Substring\s*\(")
           Regex(@"\.IndexOf\s*\(")
           Regex(@"\.LastIndexOf\s*\(")
           Regex(@"\.IndexOfAny\s*\(")
           Regex(@"\.Replace\s*\(") |]

    let forbiddenDomainPatterns =
        [| Regex(@"\bApplyFilters\b")
           Regex(@"\bDashboard\b")
           Regex(@"\bHeatmap\b")
           Regex(@"\bTooltip\b")
           Regex(@"\bChrome\b")
           Regex(@"\bdox-fenced\b")
           Regex(@"\bdox-code\b")
           Regex(@"\bHtmlEncode\b")
           Regex(@"\bWebUtility\b")
           Regex(@"<div\b")
           Regex(@"<span\b")
           Regex(@"\bparseFilterPlacementList\b")
           Regex(@"\btryReadLayoutRef\b") |]

    let forbiddenGlobalStatePatterns =
        [| Regex(@"\bmutable\s+private\s+boundSource\b")
           Regex(@"\bembeddedUnits\b")
           Regex(@"\bLanguageWorkspaceSource\.active\b") |]

    [<Fact>]
    member _.``No Regex or ad-hoc string surgery outside Lexing, Formatting, and AstPrinter``() =
        Assert.True(Directory.Exists parseSrcRoot, $"Source root not found: {parseSrcRoot}")
        let violations = ResizeArray<string>()

        for file in Directory.EnumerateFiles(parseSrcRoot, "*.fs", SearchOption.AllDirectories) do
            if not (isTextBoundaryExempt file) then
                let lines = File.ReadAllLines file
                for i in 0 .. lines.Length - 1 do
                    let code = stripLineCommentAndStrings lines.[i]
                    if not (String.IsNullOrWhiteSpace code) then
                        for pat in forbiddenTextPatterns do
                            if pat.IsMatch code then
                                violations.Add($"{file}:{i + 1}: {lines.[i].Trim()}")

        if violations.Count > 0 then
            Assert.Fail("TextBoundaryInvariant violations:\n" + String.Join(Environment.NewLine, violations))

    [<Fact>]
    member _.``Core L(Sigma) engine contains no DashSpec domain nouns or mutable workspace globals``() =
        Assert.True(Directory.Exists parseSrcRoot, $"Source root not found: {parseSrcRoot}")
        let violations = ResizeArray<string>()

        for file in Directory.EnumerateFiles(parseSrcRoot, "*.fs", SearchOption.AllDirectories) do
            let lines = File.ReadAllLines file
            for i in 0 .. lines.Length - 1 do
                let code = stripLineCommentAndStrings lines.[i]
                if not (String.IsNullOrWhiteSpace code) then
                    for pat in forbiddenDomainPatterns do
                        if pat.IsMatch code then
                            violations.Add($"[DomainLeak] {file}:{i + 1}: {lines.[i].Trim()}")
                    for pat in forbiddenGlobalStatePatterns do
                        if pat.IsMatch code then
                            violations.Add($"[GlobalState] {file}:{i + 1}: {lines.[i].Trim()}")

        if violations.Count > 0 then
            Assert.Fail("Domain/GlobalState invariant violations:\n" + String.Join(Environment.NewLine, violations))
