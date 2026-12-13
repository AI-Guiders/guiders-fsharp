namespace AIGuiders.Platform.Modeling.Graphs

open System

/// <summary>Grid coordinates of a node inside its weakly connected component.</summary>
type LayeredNode<'Id> =
    { Id: 'Id
      Layer: int
      Row: int
      ComponentIndex: int }

/// <summary>Layered DAG layout of a single weakly connected component.</summary>
type ComponentLayout<'Id> =
    { ComponentIndex: int
      PlacedNodes: LayeredNode<'Id> list
      WidthLayers: int
      HeightRows: int }

/// <summary>2D coordinates of a node packed into a canvas grid.</summary>
type GridNode<'Id> =
    { Id: 'Id
      ComponentIndex: int
      Layer: int
      Row: int
      X: float
      Y: float }

/// <summary>Spacing and packing parameters for <see cref="GraphLayout.packGrid"/>.</summary>
type GridLayoutOptions<'Id> =
    { ColStep: float
      RowStep: float
      ComponentGapY: float
      MacroColGapX: float
      OriginX: float
      OriginY: float
      MaxMacroHeightRows: int option
      FormatId: 'Id -> string
      Priority: ('Id -> int) option }

/// <summary>Pure functional, deterministic layered DAG layout and component packing (zero IO).</summary>
[<RequireQualifiedAccess>]
module GraphLayout =

    let private sortKey (formatId: 'Id -> string) (priority: ('Id -> int) option) (id: 'Id) =
        let p = priority |> Option.map (fun fn -> fn id) |> Option.defaultValue 0
        p, (formatId id).ToLowerInvariant(), formatId id

    /// <summary>Create default 2D grid packing options.</summary>
    let defaultGridOptions<'Id> (formatId: 'Id -> string) : GridLayoutOptions<'Id> =
        { ColStep = 240.0
          RowStep = 86.0
          ComponentGapY = 26.0
          MacroColGapX = 110.0
          OriginX = 100.0
          OriginY = 70.0
          MaxMacroHeightRows = None
          FormatId = formatId
          Priority = None }

    /// <summary>Partition a graph into deterministic weakly connected components.</summary>
    let weakComponents
        (formatId: 'Id -> string)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : 'Id list list =
        let allIds = graph.Nodes |> Map.keys |> Seq.sortBy (fun id -> (formatId id).ToLowerInvariant(), formatId id) |> Seq.toList

        let rec loop remaining accRev =
            match remaining with
            | [] -> List.rev accRev
            | seed :: _ ->
                let reached = GraphTraversal.reachable TraversalDirection.Undirected [ seed ] graph
                let comp =
                    remaining
                    |> List.filter (fun id -> Set.contains id reached)
                let comp' = if List.isEmpty comp then [ seed ] else comp
                let compSet = Set.ofList comp'
                let rest = remaining |> List.filter (fun id -> not (Set.contains id compSet))
                loop rest (comp' :: accRev)

        loop allIds []

    /// <summary>
    /// Assign non-negative layer indices to all nodes in <paramref name="graph"/>.
    /// Uses longest-path depth over <see cref="GraphTraversal.topologicalSort"/> when acyclic,
    /// falling back to <see cref="GraphTraversal.bfsLayers"/> when cycles exist.
    /// </summary>
    let longestDagLayers
        (formatId: 'Id -> string)
        (priority: ('Id -> int) option)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Map<'Id, int> =
        if Map.isEmpty graph.Nodes then
            Map.empty
        else
            match GraphTraversal.topologicalSort graph with
            | Ok topoOrder ->
                let initLayers =
                    graph.Nodes
                    |> Map.keys
                    |> Seq.map (fun id -> id, 0)
                    |> Map.ofSeq

                topoOrder
                |> List.fold
                    (fun layers u ->
                        match Map.tryFind u layers with
                        | None -> layers
                        | Some uLayer ->
                            Graph.outBindings u graph
                            |> List.fold
                                (fun acc b ->
                                    if b.To = u || not (Map.containsKey b.To acc) then
                                        acc
                                    else
                                        let cur = Map.find b.To acc
                                        let cand = uLayer + 1
                                        if cand > cur then Map.add b.To cand acc else acc)
                                layers)
                    initLayers
            | Error _ ->
                let initialRoots =
                    graph.Nodes
                    |> Map.keys
                    |> Seq.filter (fun id -> List.isEmpty (Graph.inBindings id graph))
                    |> Seq.sortBy (sortKey formatId priority)
                    |> Seq.toList

                let roots =
                    if not (List.isEmpty initialRoots) then
                        initialRoots
                    else
                        graph.Nodes
                        |> Map.keys
                        |> Seq.sortBy (fun id -> (Graph.inBindings id graph).Length, sortKey formatId priority id)
                        |> Seq.truncate 1
                        |> Seq.toList

                let placeBfs seedList (remaining: Set<'Id>, layers: Map<'Id, int>, nextIdx: int) =
                    GraphTraversal.bfsLayers TraversalDirection.Forward None seedList graph
                    |> List.fold
                        (fun (rem, lyr, idx) layerIds ->
                            let placed =
                                layerIds
                                |> List.filter (fun id -> Set.contains id rem)
                                |> List.sortBy (sortKey formatId priority)
                            if List.isEmpty placed then
                                rem, lyr, idx
                            else
                                let rem' = placed |> List.fold (fun s id -> Set.remove id s) rem
                                let lyr' = placed |> List.fold (fun m id -> Map.add id idx m) lyr
                                rem', lyr', idx + 1)
                        (remaining, layers, nextIdx)

                let allSet = graph.Nodes |> Map.keys |> Set.ofSeq
                let rem1, lyr1, idx1 = placeBfs roots (allSet, Map.empty, 0)

                let rec fillRemaining rem lyr idx =
                    if Set.isEmpty rem then
                        lyr
                    else
                        let seed =
                            rem
                            |> Set.toSeq
                            |> Seq.minBy (fun id -> (Graph.inBindings id graph).Length, sortKey formatId priority id)
                        let rem', lyr', idx' = placeBfs [ seed ] (rem, lyr, idx)
                        fillRemaining rem' lyr' idx'

                fillRemaining rem1 lyr1 idx1

    /// <summary>
    /// Order vertices within each layer using two barycenter sweeps (forward by predecessors,
    /// then backward by successors) to minimize edge crossings. Returns dense 0-based row indices.
    /// </summary>
    let orderLayersBarycenter
        (formatId: 'Id -> string)
        (priority: ('Id -> int) option)
        (layers: Map<'Id, int>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Map<'Id, int> =
        if Map.isEmpty layers then
            Map.empty
        else
            let groupedInit =
                layers
                |> Map.toList
                |> List.groupBy snd
                |> List.sortBy fst
                |> List.map (fun (layerIdx, pairs) ->
                    let sorted =
                        pairs
                        |> List.map fst
                        |> List.sortBy (sortKey formatId priority)
                    layerIdx, sorted)
                |> Map.ofList

            let rowsFromGrouped (grouped: Map<int, 'Id list>) : Map<'Id, int> =
                grouped
                |> Map.toSeq
                |> Seq.collect (fun (_, ids) -> ids |> List.mapi (fun i id -> id, i))
                |> Map.ofSeq

            let sweep isForward (layerKeys: int list) (grouped: Map<int, 'Id list>) =
                layerKeys
                |> List.fold
                    (fun accGrouped layerIdx ->
                        let rows = rowsFromGrouped accGrouped
                        let ids = Map.find layerIdx accGrouped
                        if ids.Length <= 1 then
                            accGrouped
                        else
                            let score id =
                                let neighborRows =
                                    if isForward then
                                        Graph.inBindings id graph
                                        |> List.choose (fun b ->
                                            match Map.tryFind b.From layers, Map.tryFind b.From rows with
                                            | Some fl, Some r when fl < layerIdx -> Some (float r)
                                            | _ -> None)
                                    else
                                        Graph.outBindings id graph
                                        |> List.choose (fun b ->
                                            match Map.tryFind b.To layers, Map.tryFind b.To rows with
                                            | Some tl, Some r when tl > layerIdx -> Some (float r)
                                            | _ -> None)
                                match neighborRows with
                                | [] -> rows |> Map.tryFind id |> Option.defaultValue 0 |> float
                                | rs -> List.average rs

                            let reordered =
                                ids
                                |> List.sortBy (fun id -> score id, sortKey formatId priority id)
                            Map.add layerIdx reordered accGrouped)
                    grouped

            let keysAsc = groupedInit |> Map.keys |> Seq.sort |> Seq.toList
            let keysDesc = List.rev keysAsc
            let afterForward = sweep true keysAsc groupedInit
            let afterBackward = sweep false keysDesc afterForward
            rowsFromGrouped afterBackward

    /// <summary>
    /// Compute per-component layered layouts ordered by depth, size, and minimum node id.
    /// </summary>
    let layoutComponents
        (formatId: 'Id -> string)
        (priority: ('Id -> int) option)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : ComponentLayout<'Id> list =
        let components = weakComponents formatId graph

        components
        |> List.map (fun compIds ->
            let induced = Graph.induce (Set.ofList compIds) graph
            let layers = longestDagLayers formatId priority induced
            let rows = orderLayersBarycenter formatId priority layers induced

            let widthLayers =
                if Map.isEmpty layers then 1
                else (layers |> Map.values |> Seq.max) + 1

            let heightRows =
                if Map.isEmpty layers then 1
                else
                    layers
                    |> Map.toSeq
                    |> Seq.groupBy snd
                    |> Seq.map (fun (_, items) -> Seq.length items)
                    |> Seq.max

            let minId =
                compIds
                |> List.map (fun id -> (formatId id).ToLowerInvariant(), formatId id)
                |> List.min

            compIds, layers, rows, widthLayers, heightRows, minId)
        |> List.sortBy (fun (compIds, _, _, widthLayers, heightRows, minId) ->
            -widthLayers, -compIds.Length, -heightRows, minId)
        |> List.mapi (fun compIdx (compIds, layers, rows, widthLayers, heightRows, _) ->
            let nodes =
                compIds
                |> List.map (fun id ->
                    { Id = id
                      Layer = Map.tryFind id layers |> Option.defaultValue 0
                      Row = Map.tryFind id rows |> Option.defaultValue 0
                      ComponentIndex = compIdx })
                |> List.sortBy (fun n -> n.Layer, n.Row, sortKey formatId priority n.Id)

            { ComponentIndex = compIdx
              PlacedNodes = nodes
              WidthLayers = widthLayers
              HeightRows = heightRows })

    /// <summary>
    /// Pack layered components into balanced 2D macro-columns suitable for canvas / SVG / ECharts rendering.
    /// </summary>
    let packGrid
        (options: GridLayoutOptions<'Id>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : Map<'Id, GridNode<'Id>> =
        let laidOut = layoutComponents options.FormatId options.Priority graph
        if List.isEmpty laidOut then
            Map.empty
        else
            let totalHeightRows = laidOut |> List.sumBy (fun c -> c.HeightRows)
            let avgWidthLayers = laidOut |> List.averageBy (fun c -> float c.WidthLayers)
            let targetMacroHeight =
                match options.MaxMacroHeightRows with
                | Some m when m > 0 -> m
                | _ -> max 8 (int (ceil (sqrt (float totalHeightRows * avgWidthLayers * 2.4))))

            let _, _, _, _, accNodes =
                laidOut
                |> List.fold
                    (fun (cursorX, cursorY, curMacroWidth, rowsInMacro, placed) comp ->
                        let startNewCol = rowsInMacro > 0 && rowsInMacro + comp.HeightRows > targetMacroHeight
                        let cx, cy, macroW, macroRows =
                            if startNewCol then
                                cursorX + float curMacroWidth * options.ColStep + options.MacroColGapX,
                                options.OriginY,
                                0,
                                0
                            else
                                cursorX, cursorY, curMacroWidth, rowsInMacro

                        let layerCounts =
                            comp.PlacedNodes
                            |> List.groupBy (fun n -> n.Layer)
                            |> List.map (fun (l, ns) -> l, ns.Length)
                            |> Map.ofList

                        let placed' =
                            comp.PlacedNodes
                            |> List.fold
                                (fun acc n ->
                                    let rowsInLayer = Map.tryFind n.Layer layerCounts |> Option.defaultValue 1
                                    let yOffset = float (comp.HeightRows - rowsInLayer) * options.RowStep / 2.0
                                    let gridNode =
                                        { Id = n.Id
                                          ComponentIndex = comp.ComponentIndex
                                          Layer = n.Layer
                                          Row = n.Row
                                          X = cx + float n.Layer * options.ColStep
                                          Y = cy + yOffset + float n.Row * options.RowStep }
                                    Map.add n.Id gridNode acc)
                                placed

                        let nextY = cy + float comp.HeightRows * options.RowStep + options.ComponentGapY
                        cx, nextY, max macroW comp.WidthLayers, macroRows + comp.HeightRows, placed')
                    (options.OriginX, options.OriginY, 0, 0, Map.empty)

            accNodes
