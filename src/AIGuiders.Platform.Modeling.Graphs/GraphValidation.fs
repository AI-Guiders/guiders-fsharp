namespace AIGuiders.Platform.Modeling.Graphs

/// <summary>Structured diagnostic produced by declarative graph validation rules.</summary>
type GraphValidationIssue<'Id, 'Edge> =
    { Code: string
      Message: string
      NodeId: 'Id option
      Edge: EdgeBinding<'Id, 'Edge> option }

/// <summary>Aggregated validation result over a <see cref="Graph{Id, Node, Edge}"/>.</summary>
type GraphValidationResult<'Id, 'Edge> =
    { Issues: GraphValidationIssue<'Id, 'Edge> list }

    member this.IsValid = List.isEmpty this.Issues

    static member Ok : GraphValidationResult<'Id, 'Edge> = { Issues = [] }

/// <summary>Declarative sort-pair allowance rule for typed edge kinds.</summary>
type SortRule<'EdgeKind, 'NodeSort> =
    { EdgeKind: 'EdgeKind
      AllowedPairs: ('NodeSort * 'NodeSort) list }

/// <summary>Pure functional structural, sort-law, and cycle-policy validators for graphs.</summary>
[<RequireQualifiedAccess>]
module GraphValidation =

    /// <summary>Build a lookup map from <see cref="SortRule{EdgeKind, NodeSort}"/> entries.</summary>
    let compileSortRules
        (rules: seq<SortRule<'EdgeKind, 'NodeSort>>)
        : Map<'EdgeKind, Set<'NodeSort * 'NodeSort>>
        when 'EdgeKind : comparison and 'NodeSort : comparison =
        rules
        |> Seq.fold
            (fun acc rule ->
                let existing = Map.tryFind rule.EdgeKind acc |> Option.defaultValue Set.empty
                let merged = rule.AllowedPairs |> Set.ofList |> Set.union existing
                Map.add rule.EdgeKind merged acc)
            Map.empty

    /// <summary>Verify that every edge's <c>From</c> and <c>To</c> endpoints exist in <c>graph.Nodes</c>.</summary>
    let requireClosedEndpoints
        (code: string)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphValidationIssue<'Id, 'Edge> list =
        graph.Bindings
        |> List.collect (fun b ->
            [ if not (Map.containsKey b.From graph.Nodes) then
                  yield
                      { Code = code
                        Message = $"Edge source '{b.From}' does not exist in graph nodes."
                        NodeId = Some b.From
                        Edge = Some b }
              if not (Map.containsKey b.To graph.Nodes) then
                  yield
                      { Code = code
                        Message = $"Edge target '{b.To}' does not exist in graph nodes."
                        NodeId = Some b.To
                        Edge = Some b } ])

    /// <summary>
    /// Validate every edge against a declarative sort-law table mapping <c>'EdgeKind</c> to allowed <c>('NodeSort * 'NodeSort)</c> pairs.
    /// </summary>
    let validateEdgeSorts
        (code: string)
        (nodeSort: 'Node -> 'NodeSort)
        (edgeKind: 'Edge -> 'EdgeKind)
        (allowedRules: Map<'EdgeKind, Set<'NodeSort * 'NodeSort>>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphValidationIssue<'Id, 'Edge> list
        when 'EdgeKind : comparison and 'NodeSort : comparison =
        graph.Bindings
        |> List.choose (fun b ->
            match Map.tryFind b.From graph.Nodes, Map.tryFind b.To graph.Nodes with
            | Some fromNode, Some toNode ->
                let fromS = nodeSort fromNode
                let toS = nodeSort toNode
                let kind = edgeKind b.Edge
                match Map.tryFind kind allowedRules with
                | None ->
                    Some
                        { Code = code
                          Message = $"Edge kind '{kind}' has no allowed sort rule for {fromS} -> {toS}."
                          NodeId = None
                          Edge = Some b }
                | Some allowed when not (Set.contains (fromS, toS) allowed) ->
                    Some
                        { Code = code
                          Message = $"Edge kind '{kind}': invalid sort pair {fromS} -> {toS}."
                          NodeId = None
                          Edge = Some b }
                | Some _ -> None
            | _ -> None)

    /// <summary>
    /// Validate every edge using a domain predicate over endpoint sorts (and optional custom pair checks).
    /// </summary>
    let validateEdgeSortsWith
        (code: string)
        (resolveSort: 'Id -> 'Node option -> 'NodeSort option)
        (edgeKind: 'Edge -> 'EdgeKind)
        (checkPair: 'EdgeKind -> EdgeBinding<'Id, 'Edge> -> 'NodeSort -> 'NodeSort -> Result<unit, string>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphValidationIssue<'Id, 'Edge> list =
        graph.Bindings
        |> List.choose (fun b ->
            let fromSort = resolveSort b.From (Map.tryFind b.From graph.Nodes)
            let toSort = resolveSort b.To (Map.tryFind b.To graph.Nodes)
            match fromSort, toSort with
            | Some fs, Some ts ->
                let kind = edgeKind b.Edge
                match checkPair kind b fs ts with
                | Ok () -> None
                | Error msg ->
                    Some
                        { Code = code
                          Message = msg
                          NodeId = None
                          Edge = Some b }
            | _ -> None)

    /// <summary>Reject cycles in the subgraph containing only edges matching <paramref name="edgeFilter"/>.</summary>
    let forbidCycles
        (code: string)
        (edgeFilter: EdgeBinding<'Id, 'Edge> -> bool)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphValidationIssue<'Id, 'Edge> list =
        let filtered = Graph.filterEdges edgeFilter graph
        GraphTraversal.findCycles filtered
        |> List.map (fun comp ->
            let joined = comp |> List.map string |> String.concat ", "
            { Code = code
              Message = $"Cycle detected across [{joined}]."
              NodeId = List.tryHead comp
              Edge = None })

    /// <summary>Run per-node validation across all nodes in canonical order.</summary>
    let validateNodes
        (checkNode: 'Id -> 'Node -> GraphValidationIssue<'Id, 'Edge> list)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphValidationIssue<'Id, 'Edge> list =
        graph.Nodes
        |> Map.toList
        |> List.collect (fun (id, node) -> checkNode id node)

    /// <summary>Evaluate a list of validation rules and collect all issues.</summary>
    let validateAll
        (rules: (Graph<'Id, 'Node, 'Edge> -> GraphValidationIssue<'Id, 'Edge> list) list)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphValidationResult<'Id, 'Edge> =
        { Issues = rules |> List.collect (fun rule -> rule graph) }
