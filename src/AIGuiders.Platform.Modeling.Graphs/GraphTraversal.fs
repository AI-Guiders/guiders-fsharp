namespace AIGuiders.Platform.Modeling.Graphs

/// <summary>Edge traversal direction relative to directed graph edges.</summary>
[<RequireQualifiedAccess>]
type TraversalDirection =
    | Forward
    | Backward
    | Undirected

/// <summary>Pure functional graph traversal, slicing, shortest-path, SCC, cycle detection, and topological sort algorithms.</summary>
[<RequireQualifiedAccess>]
module GraphTraversal =

    type private TarjanState<'Id when 'Id : comparison> =
        { NextIndex: int
          Indices: Map<'Id, int>
          Lowlink: Map<'Id, int>
          OnStack: Set<'Id>
          Stack: 'Id list
          Sccs: 'Id list list }

    let private allVertices (graph: Graph<'Id, 'Node, 'Edge>) : Set<'Id> =
        let fromNodes = graph.Nodes |> Map.keys |> Set.ofSeq
        graph.Bindings
        |> List.fold (fun acc b -> acc |> Set.add b.From |> Set.add b.To) fromNodes

    let private nextBindings (direction: TraversalDirection) (id: 'Id) (graph: Graph<'Id, 'Node, 'Edge>) : ('Id * EdgeBinding<'Id, 'Edge>) list =
        match direction with
        | TraversalDirection.Forward ->
            Graph.outBindings id graph |> List.map (fun b -> b.To, b)
        | TraversalDirection.Backward ->
            Graph.inBindings id graph |> List.map (fun b -> b.From, b)
        | TraversalDirection.Undirected ->
            let outB = Graph.outBindings id graph |> List.map (fun b -> b.To, b)
            let inB = Graph.inBindings id graph |> List.map (fun b -> b.From, b)
            outB @ inB

    let private dedupPreservingOrder (items: seq<'Id>) : 'Id list =
        let _, rev =
            items
            |> Seq.fold
                (fun (seen, acc) item ->
                    if Set.contains item seen then seen, acc
                    else Set.add item seen, item :: acc)
                (Set.empty, [])
        List.rev rev

    /// <summary>
    /// Breadth-first reachability layers starting from <paramref name="roots"/>.
    /// Layer 0 contains distinct <paramref name="roots"/>; each subsequent layer contains newly reached vertices.
    /// </summary>
    let bfsLayers
        (direction: TraversalDirection)
        (maxHops: int option)
        (roots: seq<'Id>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : 'Id list list =
        let initial = dedupPreservingOrder roots
        if List.isEmpty initial then
            []
        else
            let limit =
                match maxHops with
                | Some h when h < 0 -> 0
                | Some h -> h
                | None -> System.Int32.MaxValue

            let rec step hop visited frontier accRev =
                if hop >= limit || List.isEmpty frontier then
                    List.rev accRev
                else
                    let visited', nextRev =
                        frontier
                        |> List.collect (fun cur -> nextBindings direction cur graph |> List.map fst)
                        |> List.fold
                            (fun (vis, nxt) target ->
                                if Set.contains target vis then vis, nxt
                                else Set.add target vis, target :: nxt)
                            (visited, [])
                    let nextLayer = List.rev nextRev
                    if List.isEmpty nextLayer then
                        List.rev accRev
                    else
                        step (hop + 1) visited' nextLayer (nextLayer :: accRev)

            step 0 (Set.ofList initial) initial [ initial ]

    /// <summary>
    /// Compute all vertices reachable from <paramref name="roots"/> within optional <paramref name="maxHops"/>.
    /// Roots themselves are included in the returned set.
    /// </summary>
    let reachableWithin
        (direction: TraversalDirection)
        (maxHops: int option)
        (roots: seq<'Id>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Set<'Id> =
        bfsLayers direction maxHops roots graph
        |> List.collect id
        |> Set.ofList

    /// <summary>Compute all vertices reachable from <paramref name="roots"/> along <paramref name="direction"/> (roots included).</summary>
    let reachable
        (direction: TraversalDirection)
        (roots: seq<'Id>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Set<'Id> =
        reachableWithin direction None roots graph

    /// <summary>
    /// Slice <paramref name="graph"/> to the induced <paramref name="maxHops"/>-hop undirected neighborhood around <paramref name="roots"/>.
    /// </summary>
    let sliceNeighborhood
        (maxHops: int)
        (roots: seq<'Id>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Graph<'Id, 'Node, 'Edge> =
        let keep = reachableWithin TraversalDirection.Undirected (Some(max 0 maxHops)) roots graph
        Graph.induce keep graph

    /// <summary>
    /// Slice <paramref name="graph"/> to the induced subgraph reachable along <paramref name="direction"/> within optional <paramref name="maxHops"/>.
    /// </summary>
    let sliceDirected
        (direction: TraversalDirection)
        (maxHops: int option)
        (roots: seq<'Id>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Graph<'Id, 'Node, 'Edge> =
        let keep = reachableWithin direction maxHops roots graph
        Graph.induce keep graph

    let rec private unwindPath
        (source: 'Id)
        (parent: Map<'Id, 'Id * EdgeBinding<'Id, 'Edge>>)
        (acc: EdgeBinding<'Id, 'Edge> list)
        (cur: 'Id)
        : EdgeBinding<'Id, 'Edge> list =
        if cur = source then acc
        else
            let prev, binding = Map.find cur parent
            unwindPath source parent (binding :: acc) prev

    /// <summary>Find an unweighted shortest path (edge sequence) from <paramref name="source"/> to <paramref name="target"/> via BFS.</summary>
    let shortestPath
        (direction: TraversalDirection)
        (source: 'Id)
        (target: 'Id)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : EdgeBinding<'Id, 'Edge> list option =
        if source = target then
            Some []
        else
            let rec dequeue (front, back) =
                match front with
                | x :: xs -> Some(x, (xs, back))
                | [] when List.isEmpty back -> None
                | [] -> dequeue (List.rev back, [])

            let rec bfs visited parent queue =
                match dequeue queue with
                | None -> None
                | Some(cur, restQueue) ->
                    let visited', parent', queue', found =
                        nextBindings direction cur graph
                        |> List.fold
                            (fun (vis, par, (f, b), isFound) (nextId, binding) ->
                                if isFound || Set.contains nextId vis then
                                    vis, par, (f, b), isFound
                                else
                                    let vis' = Set.add nextId vis
                                    let par' = Map.add nextId (cur, binding) par
                                    vis', par', (f, nextId :: b), (nextId = target))
                            (visited, parent, restQueue, false)
                    if found then
                        Some(unwindPath source parent' [] target)
                    else
                        bfs visited' parent' queue'

            bfs (Set.singleton source) Map.empty ([ source ], [])

    /// <summary>
    /// Find a minimum-weight path from <paramref name="source"/> to <paramref name="target"/> using Dijkstra's algorithm.
    /// Raises <see cref="System.ArgumentException"/> if any traversed edge produces a negative or NaN weight.
    /// </summary>
    let shortestWeightedPath
        (direction: TraversalDirection)
        (weight: EdgeBinding<'Id, 'Edge> -> float)
        (source: 'Id)
        (target: 'Id)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : (float * EdgeBinding<'Id, 'Edge> list) option =
        if source = target then
            Some(0.0, [])
        else
            let rec dijkstra dist parent pq =
                if Set.isEmpty pq then
                    None
                else
                    let curDist, cur = Set.minElement pq
                    let pqRest = Set.remove (curDist, cur) pq
                    if cur = target then
                        Some(curDist, unwindPath source parent [] target)
                    elif curDist > (Map.tryFind cur dist |> Option.defaultValue System.Double.PositiveInfinity) then
                        dijkstra dist parent pqRest
                    else
                        let dist', parent', pq' =
                            nextBindings direction cur graph
                            |> List.fold
                                (fun (dMap, pMap, qSet) (nextId, binding) ->
                                    let w = weight binding
                                    if System.Double.IsNaN w || w < 0.0 then
                                        invalidArg (nameof weight) $"Edge weight must be non-negative (got {w})."
                                    let cand = curDist + w
                                    let prevBest = Map.tryFind nextId dMap |> Option.defaultValue System.Double.PositiveInfinity
                                    if cand < prevBest then
                                        Map.add nextId cand dMap,
                                        Map.add nextId (cur, binding) pMap,
                                        Set.add (cand, nextId) qSet
                                    else
                                        dMap, pMap, qSet)
                                (dist, parent, pqRest)
                        dijkstra dist' parent' pq'

            dijkstra (Map.ofList [ source, 0.0 ]) Map.empty (Set.singleton (0.0, source))

    let rec private popScc target acc stack =
        match stack with
        | [] -> acc, []
        | head :: tail when head = target -> head :: acc, tail
        | head :: tail -> popScc target (head :: acc) tail

    /// <summary>
    /// Compute strongly connected components via Tarjan's algorithm.
    /// Components are returned in topological order of the condensation DAG (source components first),
    /// with vertices inside each component sorted canonically.
    /// </summary>
    let stronglyConnectedComponents (graph: Graph<'Id, 'Node, 'Edge>) : 'Id list list =
        let vertices = allVertices graph |> Set.toList

        let rec strongConnect (v: 'Id) (st: TarjanState<'Id>) : TarjanState<'Id> =
            let idx = st.NextIndex
            let st1 =
                { st with
                    NextIndex = idx + 1
                    Indices = Map.add v idx st.Indices
                    Lowlink = Map.add v idx st.Lowlink
                    OnStack = Set.add v st.OnStack
                    Stack = v :: st.Stack }

            let st2 =
                Graph.outBindings v graph
                |> List.fold
                    (fun acc b ->
                        let w = b.To
                        if not (Map.containsKey w acc.Indices) then
                            let acc' = strongConnect w acc
                            let lowV = min acc'.Lowlink.[v] acc'.Lowlink.[w]
                            { acc' with Lowlink = Map.add v lowV acc'.Lowlink }
                        elif Set.contains w acc.OnStack then
                            let lowV = min acc.Lowlink.[v] acc.Indices.[w]
                            { acc with Lowlink = Map.add v lowV acc.Lowlink }
                        else
                            acc)
                    st1

            if st2.Lowlink.[v] = st2.Indices.[v] then
                let comp, restStack = popScc v [] st2.Stack
                let compSet = Set.ofList comp
                { st2 with
                    Stack = restStack
                    OnStack = Set.difference st2.OnStack compSet
                    Sccs = (List.sort comp) :: st2.Sccs }
            else
                st2

        let initial =
            { NextIndex = 0
              Indices = Map.empty
              Lowlink = Map.empty
              OnStack = Set.empty
              Stack = []
              Sccs = [] }

        let finalState =
            vertices
            |> List.fold
                (fun st v ->
                    if Map.containsKey v st.Indices then st
                    else strongConnect v st)
                initial

        // Prepending sink-first Tarjan components yields topological order directly.
        finalState.Sccs

    /// <summary>
    /// Return all cyclic strongly connected components (size &gt; 1, or single node with a self-loop).
    /// </summary>
    let findCycles (graph: Graph<'Id, 'Node, 'Edge>) : 'Id list list =
        let hasSelfLoop v =
            Graph.outBindings v graph |> List.exists (fun b -> b.To = v)
        stronglyConnectedComponents graph
        |> List.filter (fun comp ->
            match comp with
            | [] -> false
            | [ v ] -> hasSelfLoop v
            | _ -> true)

    /// <summary>True when the directed graph contains at least one cycle (including self-loops).</summary>
    let hasCycle (graph: Graph<'Id, 'Node, 'Edge>) : bool =
        not (List.isEmpty (findCycles graph))

    /// <summary>
    /// Deterministic Kahn topological sort over all vertices in <paramref name="graph"/>.
    /// Returns <c>Ok orderedIds</c> for a DAG or <c>Error cyclicComponents</c> when cycles prevent ordering.
    /// </summary>
    let topologicalSort (graph: Graph<'Id, 'Node, 'Edge>) : Result<'Id list, 'Id list list> =
        let vertices = allVertices graph
        let zeroDegrees =
            vertices
            |> Set.fold (fun acc v -> Map.add v 0 acc) Map.empty

        let initialInDegree =
            graph.Bindings
            |> List.fold (fun acc b -> Map.add b.To (Map.find b.To acc + 1) acc) zeroDegrees

        let initialReady =
            vertices
            |> Set.filter (fun v -> Map.find v initialInDegree = 0)

        let rec kahn inDeg ready orderedRev =
            if Set.isEmpty ready then
                let ordered = List.rev orderedRev
                if ordered.Length = vertices.Count then Ok ordered
                else Error(findCycles graph)
            else
                let v = Set.minElement ready
                let readyRest = Set.remove v ready
                let inDeg', ready' =
                    Graph.outBindings v graph
                    |> List.fold
                        (fun (degMap, rSet) b ->
                            let w = b.To
                            let d = Map.find w degMap - 1
                            let degMap' = Map.add w d degMap
                            let rSet' = if d = 0 then Set.add w rSet else rSet
                            degMap', rSet')
                        (inDeg, readyRest)
                kahn inDeg' ready' (v :: orderedRev)

        kahn initialInDegree initialReady []
