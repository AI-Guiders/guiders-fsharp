namespace AIGuiders.Platform.Modeling.Graphs.Tests

open Xunit
open AIGuiders.Platform.Modeling.Graphs

type GraphTests() =

    let mkNode id label = (id, label)
    let nodeId (id: string, _: string) = id
    let mkEdge fromId toId weight = (fromId, toId, weight)
    let edgeEndpoints (fromId: string, toId: string, _: float) = fromId, toId

    [<Fact>]
    member _.``Forward and backward reachability respect edge direction``() =
        let g =
            Graph.create
                nodeId
                edgeEndpoints
                [ mkNode "A" "A"; mkNode "B" "B"; mkNode "C" "C"; mkNode "D" "D" ]
                [ mkEdge "A" "B" 1.0; mkEdge "B" "C" 1.0; mkEdge "D" "B" 1.0 ]

        Assert.Equal<Set<string>>(Set.ofList [ "A"; "B"; "C" ], GraphTraversal.reachable TraversalDirection.Forward [ "A" ] g)
        Assert.Equal<Set<string>>(Set.ofList [ "C"; "B"; "A"; "D" ], GraphTraversal.reachable TraversalDirection.Backward [ "C" ] g)
        Assert.Equal<Set<string>>(Set.ofList [ "A"; "B"; "C"; "D" ], GraphTraversal.reachable TraversalDirection.Undirected [ "A" ] g)

    [<Fact>]
    member _.``shortestWeightedPath picks lower-weight multi-hop route``() =
        let g =
            Graph.create
                nodeId
                edgeEndpoints
                [ mkNode "A" "A"; mkNode "B" "B"; mkNode "C" "C" ]
                [ mkEdge "A" "C" 10.0; mkEdge "A" "B" 2.0; mkEdge "B" "C" 3.0 ]

        let result =
            GraphTraversal.shortestWeightedPath
                TraversalDirection.Forward
                (fun b -> let _, _, w = b.Edge in w)
                "A"
                "C"
                g

        match result with
        | None -> Assert.Fail("Expected weighted path")
        | Some (cost, edges) ->
            Assert.Equal(5.0, cost)
            Assert.Equal(2, edges.Length)
            Assert.Equal("B", edges.[0].To)
            Assert.Equal("C", edges.[1].To)

    [<Fact>]
    member _.``Tarjan SCC finds cyclic components in topological condensation order``() =
        let g =
            Graph.create
                nodeId
                edgeEndpoints
                [ mkNode "A" "A"; mkNode "B" "B"; mkNode "C" "C"; mkNode "D" "D" ]
                [ mkEdge "A" "B" 1.0
                  mkEdge "B" "A" 1.0
                  mkEdge "B" "C" 1.0
                  mkEdge "C" "D" 1.0
                  mkEdge "D" "D" 1.0 ]

        let sccs = GraphTraversal.stronglyConnectedComponents g
        Assert.Equal<string list list>([ [ "A"; "B" ]; [ "C" ]; [ "D" ] ], sccs)

        let cycles = GraphTraversal.findCycles g
        Assert.Equal<string list list>([ [ "A"; "B" ]; [ "D" ] ], cycles)

    [<Fact>]
    member _.``GraphValidation enforces closed endpoints, sort rules, and cycle policy``() =
        let sortRules =
            GraphValidation.compileSortRules
                [ { EdgeKind = "uses"
                    AllowedPairs = [ "Service", "Repo"; "Repo", "Repo" ] } ]

        let g =
            Graph.create
                (fun (id, _) -> id)
                (fun (f, t, _) -> f, t)
                [ ("svc", "Service"); ("repo", "Repo") ]
                [ ("repo", "svc", "uses"); ("svc", "missing", "uses") ]

        let result =
            GraphValidation.validateAll
                [ GraphValidation.requireClosedEndpoints "GV001"
                  GraphValidation.validateEdgeSorts "GV002" snd (fun (_, _, k) -> k) sortRules
                  GraphValidation.forbidCycles "GV003" (fun _ -> true) ]
                g

        Assert.False(result.IsValid)
        Assert.Contains(result.Issues, fun i -> i.Code = "GV001")
        Assert.Contains(result.Issues, fun i -> i.Code = "GV002")

    [<Fact>]
    member _.``GraphProjection renders deterministic Mermaid, DOT, and DTO document``() =
        let g =
            Graph.create
                nodeId
                edgeEndpoints
                [ mkNode "app.core" "Core"; mkNode "app.ui" "UI" ]
                [ mkEdge "app.ui" "app.core" 1.0 ]

        let mermaidOpts =
            { GraphProjection.defaultMermaidOptions (fun _ (_, lbl) -> lbl) with
                Subgraph = Some (fun _ (_, lbl) -> if lbl = "Core" then Some "Layer 1" else None)
                EdgeLabel = Some (fun _ -> Some "depends") }

        let mermaid = GraphProjection.toMermaid mermaidOpts g
        Assert.Contains("flowchart LR", mermaid)
        Assert.Contains("subgraph Layer_1[\"Layer 1\"]", mermaid)
        Assert.Contains("app_ui -->|\"depends\"| app_core", mermaid)

        let dot = GraphProjection.toDot (GraphProjection.defaultDotOptions "DepGraph" (fun _ (_, lbl) -> lbl)) g
        Assert.Contains("digraph DepGraph {", dot)
        Assert.Contains("app_ui -> app_core;", dot)

        let doc = GraphProjection.toDocument (fun id (_, lbl) -> $"{id}:{lbl}") (fun b -> $"{b.From}->{b.To}") g
        Assert.Equal<string list>([ "app.core:Core"; "app.ui:UI" ], doc.Nodes)
        Assert.Equal<string list>([ "app.ui->app.core" ], doc.Edges)

    [<Fact>]
    member _.``SyntaxTree supports ordered folds, deepest span lookup, path, and graph projection``() =
        let spanContains (s: int * int) (pos: int) =
            let startPos, len = s
            pos >= startPos && pos < startPos + len

        let leafA = SyntaxTree.leaf "Ident" (2, 3) [ "foo" ]
        let leafB =
            SyntaxTree.leaf "Number" (6, 2) [ "42" ]
            |> SyntaxTree.withTrivia [ "ws" ] [ "eol" ]
        let block = SyntaxTree.node "Assign" (0, 10) [ "=" ] [ leafA; leafB ]
        let tree = SyntaxTree.ofRoot block

        let deepest = SyntaxTree.findDeepestAt spanContains 7 tree
        Assert.Equal(Some "Number", deepest |> Option.map (fun n -> n.Kind))

        let path = SyntaxTree.pathTo (fun n -> n.Kind = "Number") tree
        Assert.Equal(Some [ "Assign"; "Number" ], path |> Option.map (List.map (fun n -> n.Kind)))

        let allTokens = SyntaxTree.tokens tree.Root |> Seq.toList
        Assert.Equal<string list>([ "="; "foo"; "42" ], allTokens)

        let treeGraph =
            SyntaxTree.toGraph
                (fun pathRev n ->
                    let segs = pathRev |> List.rev |> List.map string |> String.concat "."
                    if segs = "" then n.Kind else $"{n.Kind}@{segs}")
                tree

        Assert.Equal(3, treeGraph.NodeCount)
        Assert.Equal(2, treeGraph.EdgeCount)

    [<Fact>]
    member _.``GraphProjection supports Mermaid ELK layout, linkStyle, and pure SVG export``() =
        let g =
            Graph.create
                nodeId
                edgeEndpoints
                [ mkNode "src" "Source"; mkNode "tr" "Transform"; mkNode "sink" "Sink" ]
                [ mkEdge "src" "tr" 1.0; mkEdge "tr" "sink" 2.0 ]

        let elkOpts =
            { GraphProjection.defaultMermaidOptions (fun _ (_, lbl) -> lbl) with
                Layout = MermaidLayout.Elk
                EdgeStyle = Some (fun b -> if b.From = "src" then Some "stroke:#10b981,stroke-width:2px" else None) }

        let mermaid = GraphProjection.toMermaid elkOpts g
        Assert.Contains("layout: elk", mermaid)
        Assert.Contains("linkStyle 0 stroke:#10b981,stroke-width:2px;", mermaid)
        Assert.DoesNotContain("linkStyle 1", mermaid)

        let svg =
            GraphProjection.toSvg
                { GraphProjection.defaultSvgOptions id (fun _ (_, lbl) -> lbl) with
                    Title = Some "Flow Pipeline"
                    EdgeLabel = Some (fun b -> Some $"{b.From}->{b.To}") }
                g
        Assert.StartsWith("<svg ", svg)
        Assert.Contains("Flow Pipeline", svg)
        Assert.Contains("Source", svg)
        Assert.Contains("Transform", svg)
        Assert.Contains("Sink", svg)
        Assert.Contains("</svg>", svg)

    [<Fact>]
    member _.``GraphLayout computes longest-path DAG layers, macro-grid packing, and handles cycles``() =
        // Diamond with skip edge: A -> B -> C and A -> C puts C at layer 2
        let dag =
            Graph.create
                nodeId
                edgeEndpoints
                [ mkNode "A" "A"; mkNode "B" "B"; mkNode "C" "C"; mkNode "X" "X"; mkNode "Y" "Y" ]
                [ mkEdge "A" "B" 1.0; mkEdge "B" "C" 1.0; mkEdge "A" "C" 1.0; mkEdge "X" "Y" 1.0 ]

        let comps = GraphLayout.layoutComponents id None dag
        Assert.Equal(2, comps.Length)
        let mainComp = comps.Head
        Assert.Equal(3, mainComp.WidthLayers)
        let layerOf id = mainComp.PlacedNodes |> List.find (fun n -> n.Id = id) |> fun n -> n.Layer
        Assert.Equal(0, layerOf "A")
        Assert.Equal(1, layerOf "B")
        Assert.Equal(2, layerOf "C")

        let grid = GraphLayout.packGrid (GraphLayout.defaultGridOptions id) dag
        Assert.Equal(5, grid.Count)
        Assert.True(grid.["C"].X > grid.["B"].X)
        Assert.True(grid.["B"].X > grid.["A"].X)

        // Cyclic graph falls back to BFS layers without throwing
        let cyclic =
            Graph.create
                nodeId
                edgeEndpoints
                [ mkNode "1" "1"; mkNode "2" "2" ]
                [ mkEdge "1" "2" 1.0; mkEdge "2" "1" 1.0 ]
        let cyclicLayers = GraphLayout.longestDagLayers id None cyclic
        Assert.Equal(2, cyclicLayers.Count)
