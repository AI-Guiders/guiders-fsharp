namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open System.IO
open Xunit
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Document
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// Compiler-level fixture tests for Wave 3 + embedded core stdlib (compile -> assert absence/presence of diagnostics).
module Wave3Tests =

    let private projectDir (name: string) =
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "projects", name)

    [<Fact>]
    let ``Embedded CoreStdlib ships rules, localized texts, operators, and time types without diagnostics`` () =
        let paths = CoreStdlib.listResourcePaths ()
        Assert.Contains("stdlib/rules/rules.lang", paths)
        Assert.Contains("stdlib/texts/rules.en.lang", paths)
        Assert.Contains("stdlib/texts/rules.ru.lang", paths)
        Assert.Contains("stdlib/subgrammars/operators.lang", paths)
        Assert.Contains("stdlib/types/time.lang", paths)

        Assert.Equal(LanguageDiagnosticSeverity.Error, CoreStdlib.defaultRuleManifest.Value.Checkers.["ExtraEndBlock"])
        Assert.Equal(
            "блок не закрыт",
            RuleTexts.formatMessage CoreStdlib.defaultRuleTexts.Value "UnclosedBlock" (Some "ru-RU") [||])

        let timeSrc = CoreStdlib.timeTypesSource.Value |> Option.get
        let result = LanguageCompiler.compileUnit TestAlphabets.miniDash UnitProjectorRegistry.core timeSrc
        Assert.Empty(result.Diagnostics)
        Assert.True(TypeCatalog.tryGet result.TypeCatalog "DateTime" |> Option.isSome)

    [<Fact>]
    let ``Valid multi-file miniDash and miniGdl projects compile with zero diagnostics`` () =
        for alpha, dirName in [ TestAlphabets.miniDash, "mini-dash-valid"; TestAlphabets.miniGdl, "mini-gdl-valid" ] do
            let opts = LanguageCompileOptions.defaultFor alpha
            let result =
                LanguageCompiler.compileProjectWithSource
                    TestAlphabets.diskWorkspaceSource
                    alpha
                    UnitProjectorRegistry.core
                    opts
                    (projectDir dirName)
            Assert.Empty(result.Diagnostics)
            Assert.False(result.HasErrors)

    [<Fact>]
    let ``Invalid single-unit and cross-unit inputs produce expected compiler diagnostics`` () =
        let opts = LanguageCompileOptions.defaultFor TestAlphabets.miniDash

        // Unresolved import -> LP018
        let unresolved = "module flow f1\nnamespace App\nimport types from Missing.Ns\nend flow\n"
        let r1 = LanguageCompiler.compileInMemory TestAlphabets.miniDash UnitProjectorRegistry.core opts [ ("f1.ds", unresolved) ]
        Assert.Contains(r1.Diagnostics, fun d -> d.Diagnostic.Code = Some "LP018")

        // Unknown field type referenced in type block -> LP019 (TypeMismatch)
        let badType = "module types t1\nnamespace App\ntype Broken\n    UnknownRow MissingField\nend type Broken\n"
        let r2 = LanguageCompiler.compileInMemory TestAlphabets.miniDash UnitProjectorRegistry.core opts [ ("t1.ds", badType) ]
        Assert.Contains(r2.Diagnostics, fun d -> d.Diagnostic.Code = Some "LP019")

        // Invalid output scalar port -> LP009 (ParseError)
        let badPort = "module flow f2\nports\n    output scalar total: int\nend ports\nend flow\n"
        let r3 = LanguageCompiler.compileInMemory TestAlphabets.miniDash UnitProjectorRegistry.core opts [ ("f2.ds", badPort) ]
        Assert.True(r3.HasErrors)

        // Unclosed block -> LP004
        let unclosed = "module flow f3\ncard c1\n    title = \"hi\"\n"
        let r4 = LanguageCompiler.compileInMemory TestAlphabets.miniDash UnitProjectorRegistry.core opts [ ("f3.ds", unclosed) ]
        Assert.Contains(r4.Diagnostics, fun d -> d.Diagnostic.Code = Some "LP004")

    [<Fact>]
    let ``LanguageServerBridge projects completions from GrammarGraph and diagnostics into Modeling.Language`` () =
        let cfg =
            { GrammarConfig.empty with
                PropertyValueDomains = Map.ofList [ ("density", [ "inline"; "collapsed" ]) ] }

        let completions =
            LanguageServerBridge.completionsAt
                TestAlphabets.miniDash
                cfg
                (Wave2LineGrammars.standard TestAlphabets.miniDash.ControlKeywords)
                "density = in"
                1
                13
        Assert.Contains(completions.Items, fun item -> item.Label = "inline")

        let bad = "module deck d1\nslot s1\n"
        let diagRes = LanguageServerBridge.diagnosticsForText TestAlphabets.miniGdl UnitProjectorRegistry.core "bad.gdl" bad
        Assert.Contains(diagRes.Diagnostics, fun d -> d.Id = "LP004" && d.Language = "mini-gdl")
