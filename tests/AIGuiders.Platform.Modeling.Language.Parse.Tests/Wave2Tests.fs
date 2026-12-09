namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open Xunit
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Alias
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.DataFlow
open AIGuiders.Platform.Modeling.Language.Parse.Types

/// Fixture-driven tests for L(Sigma) Wave 2 across miniDash and miniGdl.
module Wave2Tests =

    type private RouteItem =
        { Id: string
          Target: string
          Weight: int }

    [<Fact>]
    let ``Self-described rules and texts registries load from ds fixtures`` () =
        let rules = RuleManifest.ofPipeTable (TestAlphabets.readFixture "mini-dash/rules.ds")
        Assert.Equal(LanguageDiagnosticSeverity.Warning, RuleManifest.configuredSeverity rules "flow.unfiltered" LanguageDiagnosticSeverity.Error)
        Assert.Equal(LanguageDiagnosticSeverity.Error, RuleManifest.configuredSeverity rules "ExtraEndBlock" LanguageDiagnosticSeverity.Information)

        let texts =
            RuleTexts.empty
            |> RuleTexts.withLanguage "en-US" (TestAlphabets.readFixture "mini-dash/rules.en.ds")

        let formatted = RuleTexts.formatMessage texts "UnresolvedImportOrReference.row_type" (Some "en-US") [| box "OrderRow" |]
        Assert.Equal("Row type 'OrderRow' is not defined in the document catalog.", formatted)

    [<Fact>]
    let ``Construct projects TableForm, BlockForm, and DottedForm fixtures identically`` () =
        let loadRoutes (fixture: string) (blkKw: string option) =
            let sink = ResizeArray<RouteItem>()
            let decl : Construct.Declaration<RouteItem> =
                { Name = "route"
                  Vocabulary = [ "id"; "target"; "weight" ]
                  CellsToRow = fun m ->
                      { Id = Construct.requireCell m "route" "?" "id" |> Construct.unquote
                        Target = Construct.requireCell m "route" "?" "target" |> Construct.unquote
                        Weight = Construct.tryCell m "weight" |> Construct.tryParseInt |> Option.defaultValue 0 }
                  ConstructRow = sink.Add }
            let text = TestAlphabets.readFixture fixture
            UnitGrammar.parseUnit TestAlphabets.miniGdl "topology" (fun env ->
                Construct.projectAst decl blkKw "id" env.Body) text
            sink |> Seq.sortBy (fun r -> r.Id) |> Seq.toList

        let fromTable = loadRoutes "constructs/routes_table.ds" None
        let fromBlocks = loadRoutes "constructs/routes_blocks.ds" (Some "route")
        let fromDotted = loadRoutes "constructs/routes_dotted.ds" None

        Assert.Equal(2, fromTable.Length)
        Assert.Equal<RouteItem list>(fromTable, fromBlocks)
        Assert.Equal<RouteItem list>(fromBlocks, fromDotted)

    [<Fact>]
    let ``TypeProjector, FlowPortsParser, and FlowLinkParser project miniDash and miniGdl fixtures`` () =
        // miniDash types + flow
        let dashTypes =
            TypeProjector.parseTypesModule TestAlphabets.miniDash (TestAlphabets.readFixture "mini-dash/types.ds")
        Assert.Equal(2, dashTypes.Length)
        Assert.Equal("OrderRow", dashTypes.[0].Name)
        Assert.Equal(4, dashTypes.[0].Fields.Length)
        Assert.Equal(SchemaType.FixedArray(SchemaPrimitive.Int, 4), dashTypes.[0].Fields.[3].Type)
        Assert.Equal("SummaryRow", dashTypes.[1].Name)
        Assert.True(dashTypes.[1].Fields.[1].Optional)

        let dashFlowText = TestAlphabets.readFixture "mini-dash/flow_pipeline.ds"
        let dashPorts, dashLinks, dashImports =
            UnitGrammar.parseUnit TestAlphabets.miniDash "flow" (fun env ->
                let portsBlock = env.View.Blocks |> Array.find (fun b -> b.Opener.Keyword = "ports")
                let ports = FlowPortsParser.projectPortsFromAst portsBlock.Members
                let links =
                    env.View.FlowLinks
                    |> Array.map (fun l ->
                        { FromNode = l.FromNode; FromPort = l.FromPort; ToNode = l.ToNode; ToPort = l.ToPort })
                ports, links, env.Imports) dashFlowText

        Assert.Equal(1, dashImports.Length)
        Assert.Equal(Some "raw_orders", dashPorts.DefaultInput)
        Assert.Equal(Some "clean_orders", dashPorts.DefaultOutput)
        Assert.Equal(Some "OrderId", dashPorts.Params.[0].ColumnBinding)
        Assert.Equal(2, dashLinks.Length)
        Assert.Equal(Some "out", dashLinks.[0].FromPort)
        Assert.Equal(Some "in", dashLinks.[0].ToPort)

        // miniGdl types + topology
        let gdlTypes =
            TypeProjector.parseTypesModule TestAlphabets.miniGdl (TestAlphabets.readFixture "mini-gdl/types.ds")
        Assert.Equal(1, gdlTypes.Length)
        Assert.Equal("RoutePayload", gdlTypes.[0].Name)

        let gdlText = TestAlphabets.readFixture "mini-gdl/topology.ds"
        let gdlPorts, gdlLinks =
            UnitGrammar.parseUnit TestAlphabets.miniGdl "topology" (fun env ->
                let portsBlock = env.View.Blocks |> Array.find (fun b -> b.Opener.Keyword = "ports")
                FlowPortsParser.projectPortsFromAst portsBlock.Members,
                env.View.FlowLinks
                |> Array.map (fun l ->
                    { FromNode = l.FromNode; FromPort = l.FromPort; ToNode = l.ToNode; ToPort = l.ToPort })) gdlText

        Assert.Equal("gestures", gdlPorts.Inputs.[0].Name)
        Assert.Equal("actions", gdlPorts.Outputs.[0].Name)
        Assert.Equal(1, gdlLinks.Length)
        Assert.Equal("gestures", gdlLinks.[0].FromNode)
        Assert.Equal(Some "tap", gdlLinks.[0].FromPort)
        Assert.Equal(Some "dispatch", gdlLinks.[0].ToPort)
        Assert.Equal("actions", gdlLinks.[0].ToNode)

    [<Fact>]
    let ``AliasBlockParser and AccessorGrammar work cleanly via ParserUtilities`` () =
        let reader = ParserUtilities.createReader TestAlphabets.miniDash (TestAlphabets.readFixture "aliases/short_names.ds")
        reader.ExpectKeyword "aliases"
        let aliases = AliasBlockParser.parse reader
        Assert.Equal("orders.main.pipeline", aliases.["ord"])
        Assert.Equal("orders.summary", aliases.["sum"])

        let accReader = ParserUtilities.createReader TestAlphabets.miniGdl "host.chrome.card"
        let acc = AccessorGrammar.read accReader
        Assert.Equal(3, acc.SegmentCount)
        Assert.Equal("host.chrome.card", acc.Dotted)

        // Negative 1-line check: duplicate alias rejected
        let dupReader = ParserUtilities.createReader TestAlphabets.miniDash "aliases\n| short | target |\n| a | x |\n| a | y |\nend aliases\n"
        dupReader.ExpectKeyword "aliases"
        Assert.Throws<LanguageParseException>(fun () -> AliasBlockParser.parse dupReader |> ignore) |> ignore
