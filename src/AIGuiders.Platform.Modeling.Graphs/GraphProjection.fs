namespace AIGuiders.Platform.Modeling.Graphs

open System

/// <summary>Mermaid flowchart layout direction.</summary>
[<RequireQualifiedAccess>]
type MermaidDirection =
    | TD
    | LR
    | RL
    | BT

/// <summary>Domain projection hooks for rendering a <see cref="Graph{Id, Node, Edge}"/> to Mermaid flowchart syntax.</summary>
type MermaidOptions<'Id, 'Node, 'Edge> =
    { Direction: MermaidDirection
      NodeId: 'Id -> string
      NodeLabel: 'Id -> 'Node -> string
      NodeShape: ('Id -> 'Node -> string * string) option
      NodeClass: ('Id -> 'Node -> string option) option
      EdgeArrow: (EdgeBinding<'Id, 'Edge> -> string) option
      EdgeLabel: (EdgeBinding<'Id, 'Edge> -> string option) option
      Subgraph: ('Id -> 'Node -> string option) option
      ClassDefs: (string * string) list }

/// <summary>Domain projection hooks for rendering a <see cref="Graph{Id, Node, Edge}"/> to Graphviz DOT syntax.</summary>
type DotOptions<'Id, 'Node, 'Edge> =
    { GraphName: string
      RankDir: string
      NodeId: 'Id -> string
      NodeLabel: 'Id -> 'Node -> string
      EdgeLabel: (EdgeBinding<'Id, 'Edge> -> string option) option
      Cluster: ('Id -> 'Node -> string option) option }

/// <summary>Pure structural DTO envelope suitable for external JSON or wire serialization without IO inside Modeling.Graphs.</summary>
type GraphDocument<'NodeDto, 'EdgeDto> =
    { Nodes: 'NodeDto list
      Edges: 'EdgeDto list }

/// <summary>Pure functional deterministic text and DTO projections over <see cref="Graph{Id, Node, Edge}"/> (zero IO).</summary>
[<RequireQualifiedAccess>]
module GraphProjection =

    /// <summary>Sanitize an arbitrary identifier into a Mermaid/DOT-safe alphanumeric/underscore identifier.</summary>
    let sanitizeId (raw: string) : string =
        if String.IsNullOrWhiteSpace raw then
            "n_"
        else
            let chars =
                raw.ToCharArray()
                |> Array.map (fun ch -> if Char.IsLetterOrDigit ch || ch = '_' then ch else '_')
            let s = String(chars)
            if Char.IsDigit s.[0] then $"n_{s}" else s

    let private escapeQuotes (text: string) : string =
        if isNull text then ""
        else text.Replace("\\", "\\\\").Replace("\"", "\\\"")

    let private escapeMermaidLabel (text: string) : string =
        if isNull text then ""
        else text.Replace("\"", "'").Replace("\r\n", " ").Replace("\n", " ")

    /// <summary>Create default Mermaid projection options.</summary>
    let defaultMermaidOptions<'Id, 'Node, 'Edge>
        (nodeLabel: 'Id -> 'Node -> string)
        : MermaidOptions<'Id, 'Node, 'Edge> =
        { Direction = MermaidDirection.LR
          NodeId = fun id -> sanitizeId (string id)
          NodeLabel = nodeLabel
          NodeShape = None
          NodeClass = None
          EdgeArrow = None
          EdgeLabel = None
          Subgraph = None
          ClassDefs = [] }

    /// <summary>Create default DOT projection options.</summary>
    let defaultDotOptions<'Id, 'Node, 'Edge>
        (graphName: string)
        (nodeLabel: 'Id -> 'Node -> string)
        : DotOptions<'Id, 'Node, 'Edge> =
        { GraphName = if String.IsNullOrWhiteSpace graphName then "G" else graphName
          RankDir = "LR"
          NodeId = fun id -> sanitizeId (string id)
          NodeLabel = nodeLabel
          EdgeLabel = None
          Cluster = None }

    /// <summary>Project a graph into deterministic Mermaid flowchart text.</summary>
    let toMermaid
        (options: MermaidOptions<'Id, 'Node, 'Edge>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : string =
        let dir =
            match options.Direction with
            | MermaidDirection.TD -> "TD"
            | MermaidDirection.LR -> "LR"
            | MermaidDirection.RL -> "RL"
            | MermaidDirection.BT -> "BT"

        let renderNode indent (id: 'Id) (node: 'Node) =
            let nid = options.NodeId id
            let label = escapeMermaidLabel (options.NodeLabel id node)
            let openB, closeB =
                options.NodeShape
                |> Option.map (fun fn -> fn id node)
                |> Option.defaultValue ("[\"", "\"]")
            let classSuffix =
                options.NodeClass
                |> Option.bind (fun fn -> fn id node)
                |> Option.filter (fun cls -> not (String.IsNullOrWhiteSpace cls))
                |> Option.map (fun cls -> $":::{cls}")
                |> Option.defaultValue ""
            $"{indent}{nid}{openB}{label}{closeB}{classSuffix}"

        let orderedNodes = graph.Nodes |> Map.toList

        let nodeLines =
            match options.Subgraph with
            | None ->
                orderedNodes |> List.map (fun (id, node) -> renderNode "  " id node)
            | Some subFn ->
                orderedNodes
                |> List.groupBy (fun (id, node) -> subFn id node)
                |> List.collect (fun (groupOpt, items) ->
                    match groupOpt with
                    | None -> items |> List.map (fun (id, node) -> renderNode "  " id node)
                    | Some sgName ->
                        let header = $"  subgraph {sanitizeId sgName}[\"{escapeMermaidLabel sgName}\"]"
                        let body = items |> List.map (fun (id, node) -> renderNode "    " id node)
                        header :: body @ [ "  end" ])

        let edgeLines =
            graph.Bindings
            |> List.map (fun b ->
                let fromId = options.NodeId b.From
                let toId = options.NodeId b.To
                let arrow =
                    options.EdgeArrow
                    |> Option.map (fun fn -> fn b)
                    |> Option.defaultValue "-->"
                match options.EdgeLabel |> Option.bind (fun fn -> fn b) with
                | Some lbl when not (String.IsNullOrWhiteSpace lbl) ->
                    $"  {fromId} {arrow}|\"{escapeMermaidLabel lbl}\"| {toId}"
                | _ ->
                    $"  {fromId} {arrow} {toId}")

        let classLines =
            options.ClassDefs
            |> List.map (fun (clsName, style) -> $"  classDef {clsName} {style}")

        ($"flowchart {dir}" :: nodeLines) @ edgeLines @ classLines
        |> String.concat Environment.NewLine

    /// <summary>Project a graph into deterministic Graphviz DOT syntax.</summary>
    let toDot
        (options: DotOptions<'Id, 'Node, 'Edge>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : string =
        let renderNode indent (id: 'Id) (node: 'Node) =
            let nid = options.NodeId id
            let label = escapeQuotes (options.NodeLabel id node)
            $"{indent}{nid} [label=\"{label}\"];"

        let orderedNodes = graph.Nodes |> Map.toList

        let rankLine =
            if String.IsNullOrWhiteSpace options.RankDir then []
            else [ $"  rankdir={options.RankDir};" ]

        let nodeLines =
            match options.Cluster with
            | None ->
                orderedNodes |> List.map (fun (id, node) -> renderNode "  " id node)
            | Some clusterFn ->
                orderedNodes
                |> List.groupBy (fun (id, node) -> clusterFn id node)
                |> List.collect (fun (clusterOpt, items) ->
                    match clusterOpt with
                    | None -> items |> List.map (fun (id, node) -> renderNode "  " id node)
                    | Some name ->
                        let header = $"  subgraph cluster_{sanitizeId name} {{"
                        let labelLine = $"    label=\"{escapeQuotes name}\";"
                        let body = items |> List.map (fun (id, node) -> renderNode "    " id node)
                        header :: labelLine :: body @ [ "  }" ])

        let edgeLines =
            graph.Bindings
            |> List.map (fun b ->
                let fromId = options.NodeId b.From
                let toId = options.NodeId b.To
                match options.EdgeLabel |> Option.bind (fun fn -> fn b) with
                | Some lbl when not (String.IsNullOrWhiteSpace lbl) ->
                    $"  {fromId} -> {toId} [label=\"{escapeQuotes lbl}\"];"
                | _ ->
                    $"  {fromId} -> {toId};")

        ($"digraph {sanitizeId options.GraphName} {{" :: rankLine) @ nodeLines @ edgeLines @ [ "}" ]
        |> String.concat Environment.NewLine

    /// <summary>Project a graph into a pure DTO document ready for host-level JSON or wire serialization.</summary>
    let toDocument
        (projectNode: 'Id -> 'Node -> 'NodeDto)
        (projectEdge: EdgeBinding<'Id, 'Edge> -> 'EdgeDto)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphDocument<'NodeDto, 'EdgeDto> =
        { Nodes = graph.Nodes |> Map.toList |> List.map (fun (id, n) -> projectNode id n)
          Edges = graph.Bindings |> List.map projectEdge }
