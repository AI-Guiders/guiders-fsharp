namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open Xunit
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Alias
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Document
open AIGuiders.Platform.Modeling.Language.Parse.Types

/// Fixture-driven tests for L(Sigma) Wave 2 across miniDash and miniGdl.
module Wave2Tests =

    type private RouteItem =
        { Id: string
          Target: string
          Weight: int }

    [<Fact>]
    let ``Self-described rules and texts registries compile and format messages`` () =
        let rules = RuleManifest.ofPipeTable (TestAlphabets.readFixture "mini-dash/rules.ds")
        Assert.Equal(LanguageDiagnosticSeverity.Warning, RuleManifest.configuredSeverity rules "flow.unfiltered" LanguageDiagnosticSeverity.Error)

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

        let fromTable = loadRoutes "constructs/routes_table.gdl" None
        let fromBlocks = loadRoutes "constructs/routes_blocks.gdl" (Some "route")
        let fromDotted = loadRoutes "constructs/routes_dotted.gdl" None

        Assert.Equal<RouteItem list>(fromTable, fromBlocks)
        Assert.Equal<RouteItem list>(fromBlocks, fromDotted)

    [<Fact>]
    let ``TypeProjector and flow fixtures compile with zero diagnostics`` () =
        let optsDash = { LanguageCompileOptions.defaultFor TestAlphabets.miniDash with IncludeStdlib = false }
        let dashRes =
            LanguageCompiler.compileInMemory
                TestAlphabets.miniDash
                UnitProjectorRegistry.core
                optsDash
                [ ("types.ds", TestAlphabets.readFixture "mini-dash/types.ds")
                  ("flow.ds", TestAlphabets.readFixture "mini-dash/flow_pipeline.ds") ]
        Assert.Empty(dashRes.Diagnostics)

        let optsGdl = { LanguageCompileOptions.defaultFor TestAlphabets.miniGdl with IncludeStdlib = false }
        let gdlRes =
            LanguageCompiler.compileInMemory
                TestAlphabets.miniGdl
                UnitProjectorRegistry.core
                optsGdl
                [ ("types.gdl", TestAlphabets.readFixture "mini-gdl/types.gdl")
                  ("topology.gdl", TestAlphabets.readFixture "mini-gdl/topology.gdl") ]
        Assert.Empty(gdlRes.Diagnostics)

    [<Fact>]
    let ``AliasBlockParser accepts valid aliases fixture and rejects duplicates`` () =
        let reader = ParserUtilities.createReader TestAlphabets.miniDash (TestAlphabets.readFixture "aliases/short_names.gdl")
        reader.ExpectKeyword "aliases"
        let aliases = AliasBlockParser.parse reader
        Assert.Equal("orders.main.pipeline", aliases.["ord"])

        let dupReader = ParserUtilities.createReader TestAlphabets.miniDash "aliases\n| short | target |\n| a | x |\n| a | y |\nend aliases\n"
        dupReader.ExpectKeyword "aliases"
        Assert.Throws<LanguageParseException>(fun () -> AliasBlockParser.parse dupReader |> ignore) |> ignore
