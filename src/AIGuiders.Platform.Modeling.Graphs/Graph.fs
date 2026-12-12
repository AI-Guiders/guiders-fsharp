namespace AIGuiders.Platform.Modeling.Graphs

/// <summary>Directed edge binding pairing resolved source and target node identifiers with a typed domain edge.</summary>
[<Struct>]
type EdgeBinding<'Id, 'Edge> =
    { From: 'Id
      To: 'Id
      Edge: 'Edge }

/// <summary>
/// Pure, immutable, indexed directed multigraph over strongly typed node and edge representations.
/// Supports structural equality whenever <typeparamref name="'Node"/> and <typeparamref name="'Edge"/> do.
/// </summary>
type Graph<'Id, 'Node, 'Edge when 'Id : comparison> =
    { Nodes: Map<'Id, 'Node>
      Bindings: EdgeBinding<'Id, 'Edge> list
      OutAdj: Map<'Id, EdgeBinding<'Id, 'Edge> list>
      InAdj: Map<'Id, EdgeBinding<'Id, 'Edge> list> }

    /// <summary>Number of nodes stored in the graph.</summary>
    member this.NodeCount = this.Nodes.Count

    /// <summary>Number of edges stored in the graph.</summary>
    member this.EdgeCount = this.Bindings.Length

    /// <summary>Typed domain edges in insertion order.</summary>
    member this.Edges = this.Bindings |> List.map (fun b -> b.Edge)

/// <summary>Constructors and structural operations over <see cref="Graph{Id, Node, Edge}"/>.</summary>
[<RequireQualifiedAccess>]
module Graph =

    let private appendAdj (key: 'Id) (binding: EdgeBinding<'Id, 'Edge>) (adj: Map<'Id, EdgeBinding<'Id, 'Edge> list>) =
        match Map.tryFind key adj with
        | None -> Map.add key [ binding ] adj
        | Some existing -> Map.add key (existing @ [ binding ]) adj

    let private buildIndexes (bindings: EdgeBinding<'Id, 'Edge> list) =
        let addToMap (keyFn: EdgeBinding<'Id, 'Edge> -> 'Id) (items: EdgeBinding<'Id, 'Edge> list) =
            items
            |> List.groupBy keyFn
            |> Map.ofList
        addToMap (fun b -> b.From) bindings, addToMap (fun b -> b.To) bindings

    /// <summary>Empty graph with no nodes and no edges.</summary>
    let empty<'Id, 'Node, 'Edge when 'Id : comparison> : Graph<'Id, 'Node, 'Edge> =
        { Nodes = Map.empty
          Bindings = []
          OutAdj = Map.empty
          InAdj = Map.empty }

    /// <summary>Build a graph from node and edge sequences using domain-supplied id and endpoint projections.</summary>
    let create
        (nodeId: 'Node -> 'Id)
        (endpoints: 'Edge -> 'Id * 'Id)
        (nodes: seq<'Node>)
        (edges: seq<'Edge>)
        : Graph<'Id, 'Node, 'Edge> =
        let nodeMap =
            nodes
            |> Seq.fold (fun acc node -> Map.add (nodeId node) node acc) Map.empty

        let bindings =
            edges
            |> Seq.map (fun edge ->
                let fromId, toId = endpoints edge
                { From = fromId; To = toId; Edge = edge })
            |> Seq.toList

        let outAdj, inAdj = buildIndexes bindings
        { Nodes = nodeMap
          Bindings = bindings
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>Build a graph directly from nodes and pre-bound edges.</summary>
    let ofBindings
        (nodeId: 'Node -> 'Id)
        (nodes: seq<'Node>)
        (bindings: seq<EdgeBinding<'Id, 'Edge>>)
        : Graph<'Id, 'Node, 'Edge> =
        let nodeMap =
            nodes
            |> Seq.fold (fun acc node -> Map.add (nodeId node) node acc) Map.empty
        let bindingList = Seq.toList bindings
        let outAdj, inAdj = buildIndexes bindingList
        { Nodes = nodeMap
          Bindings = bindingList
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>Build a graph while deduplicating edges by a domain-defined identity key (preserving first occurrence).</summary>
    let createDeduplicated
        (nodeId: 'Node -> 'Id)
        (endpoints: 'Edge -> 'Id * 'Id)
        (edgeKey: EdgeBinding<'Id, 'Edge> -> 'EdgeKey)
        (nodes: seq<'Node>)
        (edges: seq<'Edge>)
        : Graph<'Id, 'Node, 'Edge> when 'EdgeKey : comparison =
        let nodeMap =
            nodes
            |> Seq.fold (fun acc node -> Map.add (nodeId node) node acc) Map.empty

        let _, revBindings =
            edges
            |> Seq.fold
                (fun (seen, acc) edge ->
                    let fromId, toId = endpoints edge
                    let binding = { From = fromId; To = toId; Edge = edge }
                    let key = edgeKey binding
                    if Set.contains key seen then seen, acc
                    else Set.add key seen, binding :: acc)
                (Set.empty, [])

        let bindings = List.rev revBindings
        let outAdj, inAdj = buildIndexes bindings
        { Nodes = nodeMap
          Bindings = bindings
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>Look up a node by identifier.</summary>
    let tryFindNode (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : 'Node option =
        Map.tryFind id graph.Nodes

    /// <summary>True when <paramref name="id"/> is present in <see cref="Graph{Id, Node, Edge}.Nodes"/>.</summary>
    let containsNode (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : bool =
        Map.containsKey id graph.Nodes

    /// <summary>All node identifiers in canonical key order.</summary>
    let nodeIds (graph: Graph<'Id, 'Node, 'Edge>) : 'Id list =
        graph.Nodes |> Map.keys |> Seq.toList

    /// <summary>All node values in canonical key order.</summary>
    let nodes (graph: Graph<'Id, 'Node, 'Edge>) : 'Node list =
        graph.Nodes |> Map.values |> Seq.toList

    /// <summary>All edge bindings in insertion order.</summary>
    let bindings (graph: Graph<'Id, 'Node, 'Edge>) : EdgeBinding<'Id, 'Edge> list =
        graph.Bindings

    /// <summary>All domain edges in insertion order.</summary>
    let edges (graph: Graph<'Id, 'Node, 'Edge>) : 'Edge list =
        graph.Bindings |> List.map (fun b -> b.Edge)

    /// <summary>Outgoing edge bindings from <paramref name="id"/>.</summary>
    let outBindings (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : EdgeBinding<'Id, 'Edge> list =
        Map.tryFind id graph.OutAdj |> Option.defaultValue []

    /// <summary>Incoming edge bindings targeting <paramref name="id"/>.</summary>
    let inBindings (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : EdgeBinding<'Id, 'Edge> list =
        Map.tryFind id graph.InAdj |> Option.defaultValue []

    /// <summary>Outgoing domain edges from <paramref name="id"/>.</summary>
    let outEdges (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : 'Edge list =
        outBindings id graph |> List.map (fun b -> b.Edge)

    /// <summary>Incoming domain edges targeting <paramref name="id"/>.</summary>
    let inEdges (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : 'Edge list =
        inBindings id graph |> List.map (fun b -> b.Edge)

    /// <summary>Distinct outgoing target identifiers from <paramref name="id"/> in edge order.</summary>
    let outNeighbors (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : 'Id list =
        outBindings id graph |> List.map (fun b -> b.To) |> List.distinct

    /// <summary>Distinct incoming source identifiers targeting <paramref name="id"/> in edge order.</summary>
    let inNeighbors (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : 'Id list =
        inBindings id graph |> List.map (fun b -> b.From) |> List.distinct

    /// <summary>Add or update a single node.</summary>
    let upsertNode (id: 'Id) (node: 'Node) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        { graph with Nodes = Map.add id node graph.Nodes }

    /// <summary>Remove a node and all incident edges touching it.</summary>
    let removeNode (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        let nodes' = Map.remove id graph.Nodes
        let bindings' = graph.Bindings |> List.filter (fun b -> b.From <> id && b.To <> id)
        let outAdj, inAdj = buildIndexes bindings'
        { Nodes = nodes'
          Bindings = bindings'
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>Append a single bound edge.</summary>
    let addBinding (binding: EdgeBinding<'Id, 'Edge>) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        { graph with
            Bindings = graph.Bindings @ [ binding ]
            OutAdj = appendAdj binding.From binding graph.OutAdj
            InAdj = appendAdj binding.To binding graph.InAdj }

    /// <summary>Append multiple bound edges in a single index rebuild.</summary>
    let addBindings (newBindings: seq<EdgeBinding<'Id, 'Edge>>) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        let extra = Seq.toList newBindings
        if List.isEmpty extra then
            graph
        else
            let bindings' = graph.Bindings @ extra
            let outAdj, inAdj = buildIndexes bindings'
            { graph with
                Bindings = bindings'
                OutAdj = outAdj
                InAdj = inAdj }

    /// <summary>
    /// Deduplicating idempotent merge of <paramref name="incoming"/> into <paramref name="baseline"/>.
    /// Nodes in <paramref name="incoming"/> overwrite matching keys using <paramref name="resolveNode"/>;
    /// edges are deduplicated by <paramref name="edgeKey"/> preserving baseline order.
    /// </summary>
    let mergeWith
        (resolveNode: 'Node -> 'Node -> 'Node)
        (edgeKey: EdgeBinding<'Id, 'Edge> -> 'EdgeKey)
        (baseline: Graph<'Id, 'Node, 'Edge>)
        (incoming: Graph<'Id, 'Node, 'Edge>)
        : Graph<'Id, 'Node, 'Edge> when 'EdgeKey : comparison =
        let nodes' =
            (baseline.Nodes, incoming.Nodes)
            ||> Map.fold (fun acc id node ->
                match Map.tryFind id acc with
                | None -> Map.add id node acc
                | Some existing -> Map.add id (resolveNode existing node) acc)

        let existingKeys =
            baseline.Bindings
            |> List.map edgeKey
            |> Set.ofList

        let _, revAdditions =
            incoming.Bindings
            |> List.fold
                (fun (seen, acc) binding ->
                    let k = edgeKey binding
                    if Set.contains k seen then seen, acc
                    else Set.add k seen, binding :: acc)
                (existingKeys, [])

        let bindings' = baseline.Bindings @ List.rev revAdditions
        let outAdj, inAdj = buildIndexes bindings'
        { Nodes = nodes'
          Bindings = bindings'
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>
    /// Idempotent merge preferring existing baseline nodes on key collisions and deduplicating edges by <paramref name="edgeKey"/>.
    /// </summary>
    let merge
        (edgeKey: EdgeBinding<'Id, 'Edge> -> 'EdgeKey)
        (baseline: Graph<'Id, 'Node, 'Edge>)
        (incoming: Graph<'Id, 'Node, 'Edge>)
        : Graph<'Id, 'Node, 'Edge> when 'EdgeKey : comparison =
        mergeWith (fun existing _ -> existing) edgeKey baseline incoming

    /// <summary>Filter nodes by predicate and keep only edges whose endpoints remain in the graph.</summary>
    let filterNodes (predicate: 'Id -> 'Node -> bool) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        let nodes' = graph.Nodes |> Map.filter predicate
        let bindings' =
            graph.Bindings
            |> List.filter (fun b -> Map.containsKey b.From nodes' && Map.containsKey b.To nodes')
        let outAdj, inAdj = buildIndexes bindings'
        { Nodes = nodes'
          Bindings = bindings'
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>Filter edges by predicate without removing nodes.</summary>
    let filterEdges (predicate: EdgeBinding<'Id, 'Edge> -> bool) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        let bindings' = graph.Bindings |> List.filter predicate
        let outAdj, inAdj = buildIndexes bindings'
        { graph with
            Bindings = bindings'
            OutAdj = outAdj
            InAdj = inAdj }

    /// <summary>Induce the subgraph spanned by <paramref name="keepIds"/>.</summary>
    let induce (keepIds: Set<'Id>) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        let nodes' = graph.Nodes |> Map.filter (fun id _ -> Set.contains id keepIds)
        let bindings' =
            graph.Bindings
            |> List.filter (fun b -> Set.contains b.From keepIds && Set.contains b.To keepIds)
        let outAdj, inAdj = buildIndexes bindings'
        { Nodes = nodes'
          Bindings = bindings'
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>Transform node payloads while preserving identifiers and edges.</summary>
    let mapNodes (mapper: 'Id -> 'Node -> 'Node2) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node2, 'Edge> =
        { Nodes = graph.Nodes |> Map.map mapper
          Bindings = graph.Bindings
          OutAdj = graph.OutAdj
          InAdj = graph.InAdj }

    /// <summary>Transform edge payloads while preserving endpoints and indexes.</summary>
    let mapEdges (mapper: EdgeBinding<'Id, 'Edge> -> 'Edge2) (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge2> =
        let bindings' =
            graph.Bindings
            |> List.map (fun b -> { From = b.From; To = b.To; Edge = mapper b })
        let outAdj, inAdj = buildIndexes bindings'
        { Nodes = graph.Nodes
          Bindings = bindings'
          OutAdj = outAdj
          InAdj = inAdj }

    /// <summary>Reverse the direction of every edge binding in the graph.</summary>
    let reverse (graph: Graph<'Id, 'Node, 'Edge>) : Graph<'Id, 'Node, 'Edge> =
        let bindings' =
            graph.Bindings
            |> List.map (fun b -> { From = b.To; To = b.From; Edge = b.Edge })
        let outAdj, inAdj = buildIndexes bindings'
        { Nodes = graph.Nodes
          Bindings = bindings'
          OutAdj = outAdj
          InAdj = inAdj }
