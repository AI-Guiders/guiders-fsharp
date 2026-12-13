namespace AIGuiders.Platform.Modeling.Graphs.Tests

open FsCheck
open FsCheck.FSharp
open FsCheck.Xunit
open AIGuiders.Platform.Modeling.Graphs

module GraphProperties =

    type TestNode = { Id: int; Tag: string }
    type TestEdge = { From: int; To: int; Label: string }

    let private nodeId (n: TestNode) = n.Id
    let private edgeEndpoints (e: TestEdge) = e.From, e.To
    let private edgeKey (b: EdgeBinding<int, TestEdge>) = b.From, b.To, b.Edge.Label

    let genSmallGraph : Gen<Graph<int, TestNode, TestEdge>> =
        gen {
            let! nodeCount = Gen.choose (0, 8)
            let! edgeCount = Gen.choose (0, 14)
            let nodes =
                [ for i in 0 .. nodeCount - 1 -> { Id = i; Tag = $"n{i}" } ]
            let! edges =
                if nodeCount = 0 then Gen.constant []
                else
                    Gen.listOfLength edgeCount (gen {
                        let! u = Gen.choose (0, nodeCount - 1)
                        let! v = Gen.choose (0, nodeCount - 1)
                        let! lblIdx = Gen.choose (0, 2)
                        return { From = u; To = v; Label = $"e{lblIdx}" }
                    })
            return Graph.create nodeId edgeEndpoints nodes edges
        }

    let genDagGraph : Gen<Graph<int, TestNode, TestEdge>> =
        gen {
            let! nodeCount = Gen.choose (0, 8)
            let! edgeCount = Gen.choose (0, 14)
            let nodes = [ for i in 0 .. nodeCount - 1 -> { Id = i; Tag = $"n{i}" } ]
            let! edges =
                if nodeCount < 2 then Gen.constant []
                else
                    Gen.listOfLength edgeCount (gen {
                        let! i = Gen.choose (0, nodeCount - 2)
                        let! j = Gen.choose (i + 1, nodeCount - 1)
                        let! lblIdx = Gen.choose (0, 2)
                        return { From = i; To = j; Label = $"e{lblIdx}" }
                    })
            return Graph.create nodeId edgeEndpoints nodes edges
        }

    let genPatchFor (g: Graph<int, TestNode, TestEdge>) : Gen<GraphPatch<int, TestNode, TestEdge>> =
        gen {
            let! opCount = Gen.choose (0, 6)
            let! ops =
                Gen.listOfLength opCount (gen {
                    let! kind = Gen.choose (0, 3)
                    let! u = Gen.choose (0, 8)
                    let! v = Gen.choose (0, 8)
                    let! tag = Gen.choose (0, 99)
                    match kind with
                    | 0 -> return GraphOp.UpsertNode(u, { Id = u; Tag = $"u{tag}" })
                    | 1 -> return GraphOp.RemoveNode u
                    | 2 -> return GraphOp.AddEdge { From = u; To = v; Edge = { From = u; To = v; Label = $"e{tag % 3}" } }
                    | _ ->
                        match g.Bindings with
                        | [] -> return GraphOp.RemoveEdge { From = u; To = v; Edge = { From = u; To = v; Label = "e0" } }
                        | bs ->
                            let! idx = Gen.choose (0, bs.Length - 1)
                            return GraphOp.RemoveEdge bs.[idx]
                })
            return GraphPatch.ofOps ops
        }

    [<Property>]
    let ``Graph merge is idempotent on deduplicated graph`` () =
        Prop.forAll (Arb.fromGen genSmallGraph) (fun g ->
            let dedup =
                Graph.createDeduplicated nodeId edgeEndpoints edgeKey (Graph.nodes g) (Graph.edges g)
            Graph.merge edgeKey dedup dedup = dedup)

    [<Property>]
    let ``sliceNeighborhood stays inside original graph and within k hops`` () =
        Prop.forAll (Arb.fromGen genSmallGraph) (fun g ->
            Prop.forAll (Arb.fromGen (Gen.choose (0, 4))) (fun k ->
                match Graph.nodeIds g with
                | [] ->
                    let sliced = GraphTraversal.sliceNeighborhood k [] g
                    sliced.NodeCount = 0 && sliced.EdgeCount = 0
                | ids ->
                    let root = ids.Head
                    let sliced = GraphTraversal.sliceNeighborhood k [ root ] g
                    let nodesContained =
                        Graph.nodeIds sliced
                        |> List.forall (fun id -> Graph.containsNode id g)
                    let rootPresent = Graph.containsNode root sliced
                    let withinKHops =
                        Graph.nodeIds sliced
                        |> List.forall (fun id ->
                            match GraphTraversal.shortestPath TraversalDirection.Undirected root id g with
                            | Some path -> path.Length <= k
                            | None -> false)
                    nodesContained && rootPresent && withinKHops))

    [<Property>]
    let ``topologicalSort succeeds iff findCycles is empty and respects every edge in DAGs`` () =
        Prop.forAll (Arb.fromGen genSmallGraph) (fun g ->
            let cycles = GraphTraversal.findCycles g
            match GraphTraversal.topologicalSort g with
            | Ok order ->
                let pos = order |> List.mapi (fun i id -> id, i) |> Map.ofList
                let allForward =
                    g.Bindings
                    |> List.forall (fun b -> pos.[b.From] < pos.[b.To])
                List.isEmpty cycles && allForward
            | Error errCycles ->
                not (List.isEmpty cycles) && errCycles = cycles)

    [<Property>]
    let ``DAGs always topological sort cleanly and SCCs partition all vertices`` () =
        Prop.forAll (Arb.fromGen genDagGraph) (fun g ->
            let sccs = GraphTraversal.stronglyConnectedComponents g
            let flattened = sccs |> List.collect id
            let allVertices =
                (Graph.nodeIds g |> Set.ofList, g.Bindings)
                ||> List.fold (fun acc b -> acc |> Set.add b.From |> Set.add b.To)
            let topoOk =
                match GraphTraversal.topologicalSort g with
                | Ok _ -> true
                | Error _ -> false
            topoOk && (Set.ofList flattened = allVertices) && (flattened.Length = allVertices.Count))

    [<Property>]
    let ``GraphPatch compose is associative and matches sequential apply`` () =
        let genAll =
            gen {
                let! g = genSmallGraph
                let! p1 = genPatchFor g
                let! p2 = genPatchFor g
                let! p3 = genPatchFor g
                return g, p1, p2, p3
            }
        Prop.forAll (Arb.fromGen genAll) (fun (g, p1, p2, p3) ->
            let seqApply = g |> GraphPatch.apply p1 |> GraphPatch.apply p2 |> GraphPatch.apply p3
            let leftAssoc = GraphPatch.apply (GraphPatch.compose (GraphPatch.compose p1 p2) p3) g
            let rightAssoc = GraphPatch.apply (GraphPatch.compose p1 (GraphPatch.compose p2 p3)) g
            leftAssoc = seqApply && rightAssoc = seqApply)

    [<Property>]
    let ``GraphPatch invertAgainst restores original graph`` () =
        let genPair =
            gen {
                let! g = genSmallGraph
                let! p = genPatchFor g
                return g, p
            }
        Prop.forAll (Arb.fromGen genPair) (fun (g, p) ->
            let gAfter = GraphPatch.apply p g
            let inv = GraphPatch.invertAgainst g p
            let restored = GraphPatch.apply inv gAfter
            GraphPatch.equivalent g restored)

    [<Property>]
    let ``GraphPatch diff round-trips forward and backward`` () =
        let genPair =
            gen {
                let! g1 = genSmallGraph
                let! g2 = genSmallGraph
                return g1, g2
            }
        Prop.forAll (Arb.fromGen genPair) (fun (g1, g2) ->
            let d = GraphPatch.diff g1 g2
            let forwardApplied = GraphPatch.apply d.Forward g1
            let backwardApplied = GraphPatch.apply d.Backward g2
            GraphPatch.equivalent forwardApplied g2 && GraphPatch.equivalent backwardApplied g1)

    [<Property>]
    let ``GraphLayout places every node once, preserves DAG forward layers, and assigns dense unique rows`` () =
        Prop.forAll (Arb.fromGen genDagGraph) (fun g ->
            let comps = GraphLayout.layoutComponents string None g
            let placedNodes = comps |> List.collect (fun c -> c.PlacedNodes)
            let placedMap = placedNodes |> List.map (fun n -> n.Id, n) |> Map.ofList
            let allPresent =
                placedNodes.Length = g.NodeCount &&
                (Graph.nodeIds g |> List.forall (fun id -> Map.containsKey id placedMap))
            let edgesForward =
                g.Bindings
                |> List.forall (fun b ->
                    let nf = Map.find b.From placedMap
                    let nt = Map.find b.To placedMap
                    nf.ComponentIndex = nt.ComponentIndex && nf.Layer < nt.Layer)
            let denseRows =
                placedNodes
                |> List.groupBy (fun n -> n.ComponentIndex, n.Layer)
                |> List.forall (fun (_, group) ->
                    let rows = group |> List.map (fun n -> n.Row) |> List.sort
                    rows = [ 0 .. group.Length - 1 ])
            let grid = GraphLayout.packGrid (GraphLayout.defaultGridOptions string) g
            let gridCoversAll = grid.Count = g.NodeCount
            allPresent && edgesForward && denseRows && gridCoversAll)
