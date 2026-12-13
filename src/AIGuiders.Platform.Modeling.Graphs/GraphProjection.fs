namespace AIGuiders.Platform.Modeling.Graphs

open System
open System.Globalization

/// <summary>Mermaid flowchart layout direction.</summary>
[<RequireQualifiedAccess>]
type MermaidDirection =
    | TD
    | LR
    | RL
    | BT

/// <summary>Mermaid layout engine selection.</summary>
[<RequireQualifiedAccess>]
type MermaidLayout =
    | Default
    | Elk

/// <summary>Domain projection hooks for rendering a <see cref="Graph{Id, Node, Edge}"/> to Mermaid flowchart syntax.</summary>
type MermaidOptions<'Id, 'Node, 'Edge> =
    { Direction: MermaidDirection
      Layout: MermaidLayout
      NodeId: 'Id -> string
      NodeLabel: 'Id -> 'Node -> string
      NodeShape: ('Id -> 'Node -> string * string) option
      NodeClass: ('Id -> 'Node -> string option) option
      EdgeArrow: (EdgeBinding<'Id, 'Edge> -> string) option
      EdgeLabel: (EdgeBinding<'Id, 'Edge> -> string option) option
      EdgeStyle: (EdgeBinding<'Id, 'Edge> -> string option) option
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

/// <summary>Visual styling for a single node in a pure SVG graph projection.</summary>
type SvgNodeStyle =
    { Fill: string
      Stroke: string
      TextColor: string }

/// <summary>Domain projection hooks for rendering a <see cref="Graph{Id, Node, Edge}"/> to standalone SVG (zero IO).</summary>
type SvgOptions<'Id, 'Node, 'Edge> =
    { Title: string option
      FormatId: 'Id -> string
      NodeLabel: 'Id -> 'Node -> string
      NodeStyle: ('Id -> 'Node -> SvgNodeStyle) option
      EdgeLabel: (EdgeBinding<'Id, 'Edge> -> string option) option
      EdgeColor: (EdgeBinding<'Id, 'Edge> -> string) option
      Priority: ('Id -> int) option
      NodeWidth: float
      NodeHeight: float
      Background: string }

/// <summary>Pure structural DTO envelope suitable for external JSON or wire serialization without IO inside Modeling.Graphs.</summary>
type GraphDocument<'NodeDto, 'EdgeDto> =
    { Nodes: 'NodeDto list
      Edges: 'EdgeDto list }

/// <summary>Pure functional deterministic text, SVG, and DTO projections over <see cref="Graph{Id, Node, Edge}"/> (zero IO).</summary>
[<RequireQualifiedAccess>]
module GraphProjection =

    let private fmt (v: float) =
        v.ToString("0.##", CultureInfo.InvariantCulture)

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

    let private escapeXml (text: string) : string =
        if isNull text then ""
        else
            text
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&apos;")

    let private truncateLabel (maxChars: int) (text: string) : string =
        if String.IsNullOrEmpty text || text.Length <= maxChars then text
        elif maxChars <= 1 then text.Substring(0, 1)
        else text.Substring(0, maxChars - 1) + "…"

    /// <summary>Create default Mermaid projection options.</summary>
    let defaultMermaidOptions<'Id, 'Node, 'Edge>
        (nodeLabel: 'Id -> 'Node -> string)
        : MermaidOptions<'Id, 'Node, 'Edge> =
        { Direction = MermaidDirection.LR
          Layout = MermaidLayout.Default
          NodeId = fun id -> sanitizeId (string id)
          NodeLabel = nodeLabel
          NodeShape = None
          NodeClass = None
          EdgeArrow = None
          EdgeLabel = None
          EdgeStyle = None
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

    /// <summary>Create default standalone SVG projection options.</summary>
    let defaultSvgOptions<'Id, 'Node, 'Edge>
        (formatId: 'Id -> string)
        (nodeLabel: 'Id -> 'Node -> string)
        : SvgOptions<'Id, 'Node, 'Edge> =
        { Title = None
          FormatId = formatId
          NodeLabel = nodeLabel
          NodeStyle = None
          EdgeLabel = None
          EdgeColor = None
          Priority = None
          NodeWidth = 172.0
          NodeHeight = 36.0
          Background = "#0b101b" }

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

        let headerLines =
            match options.Layout with
            | MermaidLayout.Default -> [ $"flowchart {dir}" ]
            | MermaidLayout.Elk ->
                [ "---"
                  "config:"
                  "  layout: elk"
                  "---"
                  $"flowchart {dir}" ]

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
            |> List.mapi (fun idx b ->
                let fromId = options.NodeId b.From
                let toId = options.NodeId b.To
                let arrow =
                    options.EdgeArrow
                    |> Option.map (fun fn -> fn b)
                    |> Option.defaultValue "-->"
                let edgeLine =
                    match options.EdgeLabel |> Option.bind (fun fn -> fn b) with
                    | Some lbl when not (String.IsNullOrWhiteSpace lbl) ->
                        $"  {fromId} {arrow}|\"{escapeMermaidLabel lbl}\"| {toId}"
                    | _ ->
                        $"  {fromId} {arrow} {toId}"
                let styleLines =
                    match options.EdgeStyle |> Option.bind (fun fn -> fn b) with
                    | Some css when not (String.IsNullOrWhiteSpace css) ->
                        let trimmed = css.Trim()
                        let withSemi = if trimmed.EndsWith(";", StringComparison.Ordinal) then trimmed else $"{trimmed};"
                        [ $"  linkStyle {idx} {withSemi}" ]
                    | _ -> []
                edgeLine :: styleLines)
            |> List.collect id

        let classLines =
            options.ClassDefs
            |> List.map (fun (clsName, style) -> $"  classDef {clsName} {style}")

        headerLines @ nodeLines @ edgeLines @ classLines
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

    /// <summary>Project a graph into standalone layered SVG using <see cref="GraphLayout.packGrid"/> (zero IO).</summary>
    let toSvg
        (options: SvgOptions<'Id, 'Node, 'Edge>)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : string =
        let nw = max 60.0 options.NodeWidth
        let nh = max 24.0 options.NodeHeight
        let gridOpts =
            { GraphLayout.defaultGridOptions options.FormatId with
                ColStep = nw + 80.0
                RowStep = nh + 34.0
                ComponentGapY = 24.0
                MacroColGapX = 96.0
                OriginX = 48.0
                OriginY = match options.Title with Some t when not (String.IsNullOrWhiteSpace t) -> 68.0 | _ -> 36.0
                Priority = options.Priority }

        let coords = GraphLayout.packGrid gridOpts graph
        if Map.isEmpty coords then
            let titleText = options.Title |> Option.defaultValue "Empty graph"
            $"""<svg xmlns="http://www.w3.org/2000/svg" width="320" height="80" viewBox="0 0 320 80"><rect width="100%%" height="100%%" fill="{escapeXml options.Background}" /><text x="160" y="45" text-anchor="middle" fill="#94a3b8" font-family="Segoe UI, system-ui, sans-serif" font-size="13">{escapeXml titleText} (0 nodes)</text></svg>"""
        else
            let allCoords = coords |> Map.values |> Seq.toList
            let minX = (allCoords |> List.map (fun p -> p.X) |> List.min) - 32.0
            let maxX = (allCoords |> List.map (fun p -> p.X) |> List.max) + nw + 32.0
            let minY = 0.0
            let maxY = (allCoords |> List.map (fun p -> p.Y) |> List.max) + nh + 32.0
            let width = max 320.0 (maxX - minX)
            let height = max 120.0 (maxY - minY)

            let defaultStyle = { Fill = "#1e3a8a"; Stroke = "#60a5fa"; TextColor = "#f8fafc" }

            let titleEl =
                match options.Title with
                | Some t when not (String.IsNullOrWhiteSpace t) ->
                    [ $"""  <text x="{fmt (minX + 24.0)}" y="34" fill="#e2e8f0" font-family="Segoe UI, system-ui, sans-serif" font-size="15" font-weight="600">{escapeXml t}</text>""" ]
                | _ -> []

            let edgeEls =
                graph.Bindings
                |> List.choose (fun b ->
                    match Map.tryFind b.From coords, Map.tryFind b.To coords with
                    | Some p1, Some p2 ->
                        let x1 = p1.X + nw
                        let y1 = p1.Y + nh / 2.0
                        let x2 = p2.X
                        let y2 = p2.Y + nh / 2.0
                        let dx = max 36.0 (abs (x2 - x1) * 0.45)
                        let c1x, c2x =
                            if x2 >= x1 then x1 + dx, x2 - dx
                            else x1 + dx, x2 - dx
                        let color = options.EdgeColor |> Option.map (fun fn -> fn b) |> Option.defaultValue "#60a5fa"
                        let path =
                            $"""  <path d="M {fmt x1} {fmt y1} C {fmt c1x} {fmt y1}, {fmt c2x} {fmt y2}, {fmt x2} {fmt y2}" fill="none" stroke="{escapeXml color}" stroke-width="1.6" stroke-opacity="0.82" marker-end="url(#ds-arrow)" />"""
                        let lblEl =
                            match options.EdgeLabel |> Option.bind (fun fn -> fn b) with
                            | Some lbl when not (String.IsNullOrWhiteSpace lbl) ->
                                let mx = (x1 + x2) / 2.0
                                let my = (y1 + y2) / 2.0 - 6.0
                                [ $"""  <text x="{fmt mx}" y="{fmt my}" text-anchor="middle" fill="#94a3b8" font-family="Segoe UI, system-ui, sans-serif" font-size="10">{escapeXml (truncateLabel 28 lbl)}</text>""" ]
                            | _ -> []
                        Some (path :: lblEl)
                    | _ -> None)
                |> List.collect id

            let nodeEls =
                graph.Nodes
                |> Map.toList
                |> List.choose (fun (id, node) ->
                    match Map.tryFind id coords with
                    | None -> None
                    | Some pos ->
                        let st = options.NodeStyle |> Option.map (fun fn -> fn id node) |> Option.defaultValue defaultStyle
                        let rawLabel = options.NodeLabel id node
                        let maxChars = max 8 (int (nw / 7.5))
                        let label = truncateLabel maxChars rawLabel
                        let tx = pos.X + nw / 2.0
                        let ty = pos.Y + nh / 2.0 + 4.0
                        Some [
                            $"""  <g class="ds-graph-node" data-node-id="{escapeXml (options.FormatId id)}" style="cursor:pointer">"""
                            $"""    <title>{escapeXml rawLabel}</title>"""
                            $"""    <rect x="{fmt pos.X}" y="{fmt pos.Y}" width="{fmt nw}" height="{fmt nh}" rx="6" ry="6" fill="{escapeXml st.Fill}" stroke="{escapeXml st.Stroke}" stroke-width="1.5" />"""
                            $"""    <text x="{fmt tx}" y="{fmt ty}" text-anchor="middle" fill="{escapeXml st.TextColor}" font-family="Segoe UI, system-ui, sans-serif" font-size="11.5">{escapeXml label}</text>"""
                            $"""  </g>"""
                        ])
                |> List.collect id

            let openTag =
                $"""<svg xmlns="http://www.w3.org/2000/svg" width="{fmt width}" height="{fmt height}" viewBox="{fmt minX} {fmt minY} {fmt width} {fmt height}">"""
            let defs =
                [ "  <defs>"
                  """    <marker id="ds-arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">"""
                  """      <path d="M 0 1 L 10 5 L 0 9 z" fill="#94a3b8" />"""
                  "    </marker>"
                  "  </defs>"
                  $"""  <rect x="{fmt minX}" y="{fmt minY}" width="{fmt width}" height="{fmt height}" fill="{escapeXml options.Background}" />""" ]

            ([ openTag ] @ defs @ titleEl @ edgeEls @ nodeEls @ [ "</svg>" ])
            |> String.concat Environment.NewLine

    /// <summary>Project a graph into a pure DTO document ready for host-level JSON or wire serialization.</summary>
    let toDocument
        (projectNode: 'Id -> 'Node -> 'NodeDto)
        (projectEdge: EdgeBinding<'Id, 'Edge> -> 'EdgeDto)
        (graph: Graph<'Id, 'Node, 'Edge>)
        : GraphDocument<'NodeDto, 'EdgeDto> =
        { Nodes = graph.Nodes |> Map.toList |> List.map (fun (id, n) -> projectNode id n)
          Edges = graph.Bindings |> List.map projectEdge }
