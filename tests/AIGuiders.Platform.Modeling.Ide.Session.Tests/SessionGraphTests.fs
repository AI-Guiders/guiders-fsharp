namespace AIGuiders.Platform.Modeling.Ide.Session.Tests

open Xunit
open AIGuiders.Platform.Modeling.Graphs
open AIGuiders.Platform.Modeling.LanguageIntelligence.Relations
open AIGuiders.Platform.Modeling.Paths
open AIGuiders.Platform.Modeling.Ide.Session

module private Samples =
    let fsharpProject =
        let id = ProjectId.create @"D:\repo\src\App\App.fsproj"

        ProjectNode.create
            id
            (DotNet { Language = FSharp })
            (ProjectId.value id)
            (CapabilityCatalog.defaultDotNet ())

    let csharpProject =
        let id = ProjectId.create @"D:\repo\src\Lib\Lib.csproj"

        ProjectNode.create
            id
            (DotNet { Language = CSharp })
            (ProjectId.value id)
            (CapabilityCatalog.defaultDotNet ())

    let mixedSolution =
        let fs = fsharpProject
        let cs = csharpProject

        let buildCap = GraphNodeId.capability fs.Id Build
        let compilerCap = GraphNodeId.capability fs.Id CompilerServices

        SessionTestFixtures.createGraph
            @"D:\repo\App.slnx"
            [ fs; cs ]
            (Map.ofList [ @"D:\repo\src\App\Module.fs", fs.Id ])
            [ SessionTestFixtures.requiresOrchestration buildCap compilerCap ]
        |> fst

    let mixedRegistry =
        SessionTestFixtures.registryForOwnership (
            Map.ofList [ @"D:\repo\src\App\Module.fs", fsharpProject.Id ]
        )

type SessionGraphTests() =

    [<Fact>]
    member _.``Gdl project uses Gdl capability catalog``() =
        let id = ProjectId.create @"D:\repo\deck\deck.gdlproj"

        let project =
            ProjectNode.create
                id
                (Gdl { ProjectFile = "deck.gdlproj" })
                (ProjectId.value id)
                (ProjectCapabilityCatalog.forKind (Gdl { ProjectFile = "deck.gdlproj" }))

        let graph, _ =
            SessionTestFixtures.createGraph @"D:\repo\App.slnx" [ project ] Map.empty []

        let result = GraphValidation.validate graph Map.empty
        Assert.True(result.IsValid, result.Issues |> List.map (fun i -> i.Message) |> String.concat "; ")

    [<Fact>]
    member _.``Mixed solution graph validates``() =
        let result = GraphValidation.validate Samples.mixedSolution Samples.mixedRegistry
        Assert.True(result.IsValid, result.Issues |> List.map (fun i -> i.Message) |> String.concat "; ")

    [<Fact>]
    member _.``Duplicate capability is rejected``() =
        let project =
            { Samples.fsharpProject with
                Capabilities =
                    CapabilityCatalog.compilerServices ()
                    :: CapabilityCatalog.compilerServices ()
                    :: [] }

        let graph, _ =
            SessionTestFixtures.createGraph @"D:\repo\App.slnx" [ project ] Map.empty []

        let result = GraphValidation.validate graph Map.empty
        Assert.False(result.IsValid)
        Assert.Contains(result.Issues, fun i -> i.Message.Contains("Duplicate capability"))

    [<Fact>]
    member _.``Requires cycle is rejected``() =
        let fs = Samples.fsharpProject
        let a = GraphNodeId.capability fs.Id CompilerServices
        let b = GraphNodeId.capability fs.Id Build

        let graph, _ =
            SessionTestFixtures.createGraph
                @"D:\repo\App.slnx"
                [ fs ]
                Map.empty
                [ SessionTestFixtures.requiresOrchestration a b
                  SessionTestFixtures.requiresOrchestration b a ]

        let result = GraphValidation.validate graph Map.empty
        Assert.False(result.IsValid)
        Assert.Contains(result.Issues, fun i -> i.Message.Contains("Cycle"))

    [<Fact>]
    member _.``Adaptive without rules is rejected``() =
        let cap =
            { CapabilityCatalog.staticAnalysisAdaptive () with
                Attributes =
                    { CapabilityCatalog.staticAnalysisAdaptive().Attributes with
                        AdaptiveRules = [] } }

        let project = { Samples.fsharpProject with Capabilities = [ cap ] }

        let graph, _ =
            SessionTestFixtures.createGraph @"D:\repo\App.slnx" [ project ] Map.empty []

        let result = GraphValidation.validate graph Map.empty
        Assert.False(result.IsValid)

    [<Fact>]
    member _.``LifecyclePhase canAdvance respects ordering``() =
        Assert.True(LifecyclePhase.canAdvanceTo Unloaded DesignTime)
        Assert.True(LifecyclePhase.canAdvanceTo DesignTime CompileTime)
        Assert.False(LifecyclePhase.canAdvanceTo CompileTime DesignTime)

    [<Fact>]
    member _.``SolutionGraph Graph unifies projects, capabilities, documents, and relations``() =
        let app = Samples.fsharpProject
        let lib = Samples.csharpProject
        let doc = GraphNodeRef.Document(DocumentRef.File(LogicalPath.Create @"D:\repo\docs\arch.md"))
        let spec = GraphNodeRef.Document(DocumentRef.File(LogicalPath.Create @"D:\repo\docs\spec.md"))
        let relProj =
            { From = GraphNodeRef.SessionProject app.Id
              Type = RelationType.ProjectRef
              To = GraphNodeRef.SessionProject lib.Id
              Scope = SessionG
              Attributes = RelationAttributes.empty }
        let relDoc =
            { From = doc
              Type = RelationType.Documents
              To = spec
              Scope = SessionG
              Attributes = RelationAttributes.empty }
        let sg = SolutionGraph.create (LogicalPath.Create @"D:\repo\App.slnx") [ app; lib ] [ relProj; relDoc ]
        let g = sg.Graph
        let expectedNodes = 2 + app.Capabilities.Length + lib.Capabilities.Length + 2
        Assert.Equal(expectedNodes, g.NodeCount)
        Assert.Equal(2, g.EdgeCount)
        Assert.Equal(2, sg.Projects.Length)
        Assert.Equal(2, sg.Relations.Length)
        let projectOnly = Graph.filterNodes (fun _ node -> match node with SolutionGraphNode.Project _ -> true | _ -> false) g
        Assert.Equal(2, projectOnly.NodeCount)
        Assert.Equal(1, projectOnly.EdgeCount)
        match GraphTraversal.topologicalSort projectOnly with
        | Ok order -> Assert.Equal<GraphNodeRef>([ GraphNodeRef.SessionProject app.Id; GraphNodeRef.SessionProject lib.Id ], order)
        | Error _ -> Assert.Fail("Expected acyclic project subgraph")
