namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open System.IO
open Xunit
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Document
open AIGuiders.Platform.Modeling.Language.Parse.Project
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

    [<Fact>]
    let ``LanguageObjectRef, AstPrinter type synthesis/merge/roundTrip, and GrammarGraph diagnoseStatementTokens work over L(Sigma)`` () =
        let r1 = LanguageObjectRef.parseWith TestAlphabets.miniDash "card.MainCard.title"
        let r2 = LanguageObjectRef.parseWith TestAlphabets.miniDash "CARD.maincard.TITLE"
        Assert.Equal(Some(LanguageObjectKind.Block "card"), r1.Kind)
        Assert.Equal("MainCard.title", r1.Path.Text)
        Assert.Equal(r1, r2)

        let rGdl = LanguageObjectRef.parseWith TestAlphabets.miniGdl "slot.Primary"
        Assert.Equal(Some(LanguageObjectKind.Block "slot"), rGdl.Kind)

        let defs =
            [| { Name = "SampleRow"
                 Fields =
                   [| RowFieldDef.create "Id" (SchemaType.Primitive SchemaPrimitive.Int) false
                      RowFieldDef.create "Label" (SchemaType.Primitive SchemaPrimitive.String) true |] } |]

        Assert.True(AstPrinter.roundTripHolds TestAlphabets.miniGdl "sample_types" defs)

        let astUnit = AstPrinter.synthesizeTypesUnit TestAlphabets.miniGdl "sample_types" (Some "App.Types") defs
        let added =
            { Name = "ExtraRow"
              Fields = [| RowFieldDef.create "Active" (SchemaType.Primitive SchemaPrimitive.Bool) false |] }
        let merged = AstPrinter.mergeTypeIntoUnit TestAlphabets.miniGdl astUnit added
        let mergedText = AstPrinter.print merged Formatting.FormatOptions.defaultOptions
        let reparsed = AIGuiders.Platform.Modeling.Language.Parse.Types.TypeProjector.parseTypesModule TestAlphabets.miniGdl mergedText
        Assert.Equal(2, reparsed.Length)

        let spans = SyntaxTree.classifiedSpans (SyntaxTree.parse TestAlphabets.miniGdl "module types t1\nend types\n")
        Assert.Contains(spans, fun s -> s.Kind = LanguageSyntaxKind.ModuleHeader)

        let badTree =
            SurfaceSyntax.parseWithGrammars
                (Wave2LineGrammars.standard TestAlphabets.miniDash.ControlKeywords)
                TestAlphabets.miniDash
                "module flow f1\nimport types\nend flow\n"
        let modNode = SurfaceAst.members badTree.Root |> Array.find (function SurfaceAstNode.ModuleDeclaration _ -> true | _ -> false)
        let impNode = SurfaceAst.members modNode |> Array.find (function SurfaceAstNode.ImportDeclaration _ -> true | _ -> false)
        let span, msg = GrammarGraph.diagnoseStatementTokens TestAlphabets.miniDash GrammarConfig.empty (GrammarScope.Module "flow") impNode
        Assert.True(span.Length > 0)
        Assert.Contains("expected 'from'", msg, StringComparison.OrdinalIgnoreCase)

    [<Fact>]
    let ``LanguageCompiler runs FlowGraph.typeCheck, TypeInvariantLaws, and populates WiringGraph`` () =
        let opts = { LanguageCompileOptions.defaultFor TestAlphabets.miniDash with IncludeStdlib = false }

        let validFlow =
            "module types t1\nnamespace App.Data\ntype RowA\n    int Id\nend type RowA\ntype RowB\n    string Name\nend type RowB\nend types\n"
        let flowMismatch =
            "module flow f_bad\nnamespace App.Data\nimport types from App.Data\nsource s1\n    ports\n        output stream out: RowA\n    end ports\nend source s1\ntransformer x1\n    ports\n        input stream inp: RowB\n        output stream out: RowB\n    end ports\nend transformer x1\ns1 -> x1\nend flow\n"

        let resMismatch =
            LanguageCompiler.compileInMemory TestAlphabets.miniDash UnitProjectorRegistry.core opts
                [ ("t1.ds", validFlow); ("f_bad.ds", flowMismatch) ]
        Assert.Contains(resMismatch.Diagnostics, fun d -> d.Diagnostic.Code = Some "DFLOW003")

        let flowOk =
            "module flow f_ok\nnamespace App.Data\nimport types from App.Data\nsource s1\n    ports\n        output stream out: RowA\n    end ports\nend source s1\ntransformer x1\n    ports\n        input stream inp: RowA\n        output stream out: RowB\n    end ports\nend transformer x1\ns1 -> x1\nend flow\n"

        let resOk =
            LanguageCompiler.compileInMemory TestAlphabets.miniDash UnitProjectorRegistry.core opts
                [ ("t1.ds", validFlow); ("f_ok.ds", flowOk) ]
        Assert.Empty(resOk.Diagnostics)
        let s1Ref = LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block "source") "s1"
        let x1Ref = LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block "transformer") "x1"
        let rowARef = LanguageObjectRef.ofKindAndId LanguageObjectKind.Type "RowA"
        Assert.True(resOk.WiringGraph.Nodes.ContainsKey s1Ref)
        Assert.True(resOk.WiringGraph.Nodes.ContainsKey rowARef)
        let flowEdges = resOk.WiringGraph.Edges |> Array.filter (fun e -> e.Kind = WiringEdgeKind.Flow)
        Assert.Single(flowEdges) |> ignore
        Assert.Equal(s1Ref, flowEdges.[0].From)
        Assert.Equal(x1Ref, flowEdges.[0].To)
        Assert.Equal(Some(DotSyntax.Ident "out"), flowEdges.[0].FromPort)
        Assert.Equal(Some(DotSyntax.Ident "inp"), flowEdges.[0].ToPort)
        let sliced = WiringGraph.sliceNeighborhood s1Ref 1 resOk.WiringGraph
        Assert.True(sliced.Nodes.ContainsKey x1Ref)

        let bodyWithHexAndErr = "module types t_hdr\nnamespace App.Hdr\ncolor = #ff0000\n\"unclosed"
        Assert.Equal(Some "t_hdr", UnitSource.moduleIdOf bodyWithHexAndErr)
        Assert.Equal(Some "App.Hdr", UnitSource.namespaceOf bodyWithHexAndErr)

        let textsSrc = "module texts t_loc\nnamespace App.Loc\nlanguage = \"en-US\"\ncard.MainCard = \"Main Title\"\nend texts\n"
        let textsRes = LanguageCompiler.compileUnit TestAlphabets.miniDash UnitProjectorRegistry.core textsSrc
        Assert.Empty(textsRes.Diagnostics)
        let textsDoc = textsRes.Units.[0].Payload.Value :?> TextsDocument
        Assert.Contains(textsDoc.Bindings, fun b -> b.Target = LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block "card") "MainCard" && b.Label = "Main Title")

        let badDateTime =
            "module types t_dt\ntype DateTime\n    string WrongField\nend type DateTime\nend types\n"
        let resDt = LanguageCompiler.compileUnit TestAlphabets.miniGdl UnitProjectorRegistry.core badDateTime
        Assert.Contains(resDt.Diagnostics, fun d -> d.Diagnostic.Code = Some "LP019")

        // Nested blocks with flow arrows propagate edges with block Scope into WiringGraph
        let nestedAlpha =
            { TestAlphabets.miniGdl with
                AnonymousBlockKeywords = TestAlphabets.miniGdl.AnonymousBlockKeywords |> Set.add "rules" }
            |> Lexing.LanguageAlphabet.normalize
        let nestedArrows =
            "module topology nested_edges\nrules\n    a -> b\nend rules\nend topology\n"
        let resNested = LanguageCompiler.compileUnit nestedAlpha UnitProjectorRegistry.core nestedArrows
        Assert.Empty(resNested.Diagnostics)
        let rulesScope = Some(LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block "rules") "rules")
        Assert.Contains(
            resNested.WiringGraph.Edges,
            fun e -> e.Kind = WiringEdgeKind.Flow && e.From = LanguageObjectRef.ofId "a" && e.To = LanguageObjectRef.ofId "b" && e.Scope = rulesScope)

    [<Fact>]
    let ``AstPrinter synthesizes namespace, import, table, flow link, and bracket list with round-trip`` () =
        let alpha = LanguageDefinition.parse (TestAlphabets.readFixture (Path.Combine("arch-rt", "arch_rt.lang")))
        let mutable counter = 0L
        let nextId () =
            counter <- counter + 1L
            NodeId.mint (NumericId.ofCounter counter)

        let headers = [| "id"; "pattern" |]
        let layersBlk =
            AstPrinter.synthesizeBlock
                alpha
                nextId
                (BlockOpener.Anonymous "layers")
                [| AstPrinter.synthesizeTableHeader nextId headers
                   AstPrinter.synthesizeTableRow nextId headers [| "core"; "Sample.Core" |] |]
                true
        let allowBlk =
            AstPrinter.synthesizeBlock
                alpha
                nextId
                (BlockOpener.Anonymous "allow")
                [| AstPrinter.synthesizeFlowLink alpha nextId "app" "core" |]
                true
        let invBlk =
            AstPrinter.synthesizeBlock
                alpha
                nextId
                (BlockOpener.Anonymous "invariants")
                [| AstPrinter.synthesizeIdentProperty nextId "default" "allow"
                   AstPrinter.synthesizeBracketListProperty nextId "no_cycles" [| "core"; "app" |] false |]
                true
        let modNode =
            AstPrinter.synthesizeModule
                alpha
                nextId
                "system"
                "rt_sys"
                [| AstPrinter.synthesizeNamespace alpha nextId "Sample.Arch"
                   AstPrinter.synthesizeImport alpha nextId (Some "architectures") "Sample.Base" None
                   AstPrinter.synthesizeBlankLine nextId
                   layersBlk
                   allowBlk
                   invBlk
                   AstPrinter.synthesizeEndBlock alpha nextId "system" None |]
        let unitNode = AstPrinter.synthesizeCompilationUnit nextId [| modNode |]
        let printed = AstPrinter.print unitNode Formatting.FormatOptions.defaultOptions

        let opts = { LanguageCompileOptions.defaultFor alpha with IncludeStdlib = false }
        let baseSpec = TestAlphabets.readFixture (Path.Combine("arch-rt", "base.as"))
        let compiled =
            LanguageCompiler.compileInMemory
                alpha
                UnitProjectorRegistry.core
                opts
                [ ("base.as", baseSpec); ("rt_sys.as", printed) ]
        Assert.Empty(compiled.Diagnostics |> Seq.filter (fun d -> d.Diagnostic.Severity = LanguageDiagnosticSeverity.Error))
        let reparsed = SurfaceSyntax.parseWithGrammars (Wave2LineGrammars.standard alpha.ControlKeywords) alpha printed
        Assert.Equal(SurfaceAst.outline unitNode, SurfaceAst.outline reparsed.Root)
