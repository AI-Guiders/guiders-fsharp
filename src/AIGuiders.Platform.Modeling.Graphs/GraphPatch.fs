namespace AIGuiders.Platform.Modeling.Graphs

/// <summary>Atomic structural mutation over a <see cref="Graph{Id, Node, Edge}"/>.</summary>
[<RequireQualifiedAccess>]
type GraphOp<'Id, 'Node, 'Edge when 'Id : comparison> =
    | UpsertNode of id: 'Id * node: 'Node
    | RemoveNode of id: 'Id
    | AddEdge of binding: EdgeBinding<'Id, 'Edge>
    | RemoveEdge of binding: EdgeBinding<'Id, 'Edge>

/// <summary>Ordered sequence of atomic graph mutations forming a composable monoid.</summary>
type GraphPatch<'Id, 'Node, 'Edge when 'Id : comparison> =
    { Ops: GraphOp<'Id, 'Node, 'Edge> list }

    member this.IsEmpty = List.isEmpty this.Ops

/// <summary>Directional diff pairing forward and backward patches between two graph states.</summary>
type GraphDiff<'Id, 'Node, 'Edge when 'Id : comparison> =
    { Forward: GraphPatch<'Id, 'Node, 'Edge>
      Backward: GraphPatch<'Id, 'Node, 'Edge> }

/// <summary>Pure functional patch construction, composition, inversion, application, and structural diffing.</summary>
[<RequireQualifiedAccess>]
module GraphPatch =

    /// <summary>Identity patch with no operations.</summary>
    let empty<'Id, 'Node, 'Edge when 'Id : comparison> : GraphPatch<'Id, 'Node, 'Edge> =
        { Ops = [] }

    /// <summary>Build a patch from explicit operations.</summary>
    let ofOps (ops: seq<GraphOp<'Id, 'Node, 'Edge>>) : GraphPatch<'Id, 'Node, 'Edge> =
        { Ops = Seq.toList ops }

    /// <summary>Sequential composition: applying <c>compose p1 p2</c> equals applying <c>p1</c> then <c>p2</c>.</summary>
    let compose
        (first: GraphPatch<'Id, 'Node, 'Edge>)
        (second: GraphPatch<'Id, 'Node, 'Edge>)
        : GraphPatch<'Id, 'Node, 'Edge> =
        { Ops = first.Ops @ second.Ops }

    let private removeFirstBinding (target: EdgeBinding<'Id, 'Edge>) (bindings: EdgeBinding<'Id, 'Edge> list) =
        let rec loop acc rest =
            match rest with
            | [] -> None
            | head :: tail when head = target -> Some((List.rev acc) @ tail)
            | head :: tail -> loop (head :: acc) tail
        loop [] bindings

    let private withoutFirstBinding (target: EdgeBinding<'Id, 'Edge>) (graph: Graph<'Id, 'Node, 'Edge>) =
        match removeFirstBinding target graph.Bindings with
        | None -> graph
        | Some remaining ->
            { Nodes = graph.Nodes
              Bindings = remaining
              OutAdj = remaining |> List.groupBy (fun b -> b.From) |> Map.ofList
              InAdj = remaining |> List.groupBy (fun b -> b.To) |> Map.ofList }

    let private applyOp
        (graph: Graph<'Id, 'Node, 'Edge>)
        (op: GraphOp<'Id, 'Node, 'Edge>)
        : Graph<'Id, 'Node, 'Edge> =
        match op with
        | GraphOp.UpsertNode(id, node) -> Graph.upsertNode id node graph
        | GraphOp.RemoveNode id -> Graph.removeNode id graph
        | GraphOp.AddEdge binding -> Graph.addBinding binding graph
        | GraphOp.RemoveEdge binding -> withoutFirstBinding binding graph

    /// <summary>Apply a patch to <paramref name="graph"/> without mutating the input.</summary>
    let apply
        (patch: GraphPatch<'Id, 'Node, 'Edge>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Graph<'Id, 'Node, 'Edge> =
        patch.Ops |> List.fold applyOp graph

    /// <summary>
    /// Compute the exact inverse of <paramref name="patch"/> relative to <paramref name="baseline"/>,
    /// capturing removed nodes and incident edges so that <c>apply (invertAgainst g p) (apply p g)</c>
    /// restores all nodes and edges of <paramref name="baseline"/>.
    /// </summary>
    let invertAgainst
        (baseline: Graph<'Id, 'Node, 'Edge>)
        (patch: GraphPatch<'Id, 'Node, 'Edge>)
        : GraphPatch<'Id, 'Node, 'Edge> =
        let _, inverseOps =
            patch.Ops
            |> List.fold
                (fun (current, invAcc) op ->
                    match op with
                    | GraphOp.UpsertNode(id, node) ->
                        let undoOp =
                            match Map.tryFind id current.Nodes with
                            | Some prev -> GraphOp.UpsertNode(id, prev)
                            | None -> GraphOp.RemoveNode id
                        Graph.upsertNode id node current, undoOp :: invAcc
                    | GraphOp.RemoveNode id ->
                        let droppedAddOps =
                            current.Bindings
                            |> List.filter (fun b -> b.From = id || b.To = id)
                            |> List.map GraphOp.AddEdge
                        let restoreOps =
                            match Map.tryFind id current.Nodes with
                            | Some prev -> (List.rev droppedAddOps) @ [ GraphOp.UpsertNode(id, prev) ]
                            | None -> List.rev droppedAddOps
                        Graph.removeNode id current, restoreOps @ invAcc
                    | GraphOp.AddEdge binding ->
                        Graph.addBinding binding current, (GraphOp.RemoveEdge binding) :: invAcc
                    | GraphOp.RemoveEdge binding ->
                        match removeFirstBinding binding current.Bindings with
                        | None -> current, invAcc
                        | Some remaining ->
                            let nextGraph =
                                { Nodes = current.Nodes
                                  Bindings = remaining
                                  OutAdj = remaining |> List.groupBy (fun b -> b.From) |> Map.ofList
                                  InAdj = remaining |> List.groupBy (fun b -> b.To) |> Map.ofList }
                            nextGraph, (GraphOp.AddEdge binding) :: invAcc)
                (baseline, [])
        { Ops = inverseOps }

    /// <summary>
    /// Compute structural diff between <paramref name="before"/> and <paramref name="after"/>
    /// (both <c>Forward</c> and <c>Backward</c> patches).
    /// </summary>
    let diff
        (before: Graph<'Id, 'Node, 'Edge>)
        (after: Graph<'Id, 'Node, 'Edge>)
        : GraphDiff<'Id, 'Node, 'Edge> when 'Node : equality and 'Edge : equality =
        let remainingAfterEdges, removedEdgesRev =
            before.Bindings
            |> List.fold
                (fun (pool, removed) b ->
                    match removeFirstBinding b pool with
                    | Some pool' -> pool', removed
                    | None -> pool, b :: removed)
                (after.Bindings, [])

        let removeEdgeOps =
            removedEdgesRev
            |> List.rev
            |> List.map GraphOp.RemoveEdge

        let removeNodeOps =
            Graph.nodeIds before
            |> List.filter (fun id -> not (Map.containsKey id after.Nodes))
            |> List.map GraphOp.RemoveNode

        let upsertNodeOps =
            after.Nodes
            |> Map.toList
            |> List.choose (fun (id, afterNode) ->
                match Map.tryFind id before.Nodes with
                | None -> Some(GraphOp.UpsertNode(id, afterNode))
                | Some beforeNode when beforeNode <> afterNode -> Some(GraphOp.UpsertNode(id, afterNode))
                | Some _ -> None)

        let addEdgeOps =
            remainingAfterEdges
            |> List.map GraphOp.AddEdge

        let forward = { Ops = removeEdgeOps @ removeNodeOps @ upsertNodeOps @ addEdgeOps }
        let backward = invertAgainst before forward
        { Forward = forward; Backward = backward }

    /// <summary>
    /// Graph equivalence ignoring edge insertion order: equal node maps and equal edge multisets.
    /// </summary>
    let equivalent
        (left: Graph<'Id, 'Node, 'Edge>)
        (right: Graph<'Id, 'Node, 'Edge>)
        : bool when 'Node : equality and 'Edge : equality =
        if left.Nodes <> right.Nodes || left.Bindings.Length <> right.Bindings.Length then
            false
        else
            let folder state b =
                match state with
                | None -> None
                | Some pool -> removeFirstBinding b pool
            left.Bindings
            |> List.fold folder (Some right.Bindings)
            |> Option.exists List.isEmpty
