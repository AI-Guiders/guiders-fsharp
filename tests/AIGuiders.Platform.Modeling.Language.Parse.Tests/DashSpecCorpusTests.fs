namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open System.IO
open Xunit
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Document
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Project
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// Self-describing DashSpec language test: DashSpec Sigma_ds is loaded from `dashspec.lang` + stdlib tables
/// (zero F# keyword/lambda hardcode) and compiles real .ds files from dash-spec @ d2836e95.
module DashSpecCorpusTests =

    let private readCorpus (relPath: string) : string =
        let fullPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "dashspec-corpus", relPath)
        File.ReadAllText fullPath

    let dashSpecFull : LanguageAlphabet =
        LanguageDefinition.parseWithCompanionTables
            (Some(readCorpus "units.ds"))
            (Some(readCorpus "operators.ds"))
            (Some(readCorpus "subgrammars.ds"))
            (readCorpus "dashspec.lang")

    [<Theory>]
    [<InlineData("units.ds")>]
    [<InlineData("operators.ds")>]
    [<InlineData("subgrammars.ds")>]
    [<InlineData("rules.ds")>]
    [<InlineData("time.ds")>]
    [<InlineData("reader_doc.ds")>]
    [<InlineData("heatmap_tall.ds")>]
    [<InlineData("dash.commands.ds")>]
    [<InlineData("units/demo_activity_5min_line.ds")>]
    let ``Real dash-spec units compile cleanly through self-described dashspec.lang`` (relPath: string) =
        let text = readCorpus relPath
        let res = LanguageCompiler.compileUnit dashSpecFull UnitProjectorRegistry.core text
        Assert.Empty(res.Diagnostics)
        Assert.False(res.HasErrors)

    [<Fact>]
    let ``Cross-unit dash-spec flow + types (braces, raw SQL) and section imports compile cleanly through dashspec.lang`` () =
        let opts = { LanguageCompileOptions.defaultFor dashSpecFull with IncludeStdlib = false }

        let flowRes =
            LanguageCompiler.compileInMemory dashSpecFull UnitProjectorRegistry.core opts
                [ ("time.ds", readCorpus "time.ds")
                  ("query-row-types.ds", readCorpus "query-row-types.ds")
                  ("fixture.ds", readCorpus "fixture.ds") ]
        Assert.Empty(flowRes.Diagnostics)
        Assert.True(flowRes.TypeCatalog.Definitions.ContainsKey "FixtureRow")
        Assert.True(flowRes.WiringGraph.Nodes.ContainsKey(LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block "source") "s_raw"))

        let tabRes =
            LanguageCompiler.compileInMemory dashSpecFull UnitProjectorRegistry.core opts
                [ ("units/demo_activity_5min_line.ds", "module diagram demo_activity_5min_line\nnamespace Demo.Charts.Diagrams\nseries\nmax = 6\nend series\nend diagram\n")
                  ("tab-import.ds", readCorpus "tab-import.ds") ]
        Assert.Empty(tabRes.Diagnostics)
