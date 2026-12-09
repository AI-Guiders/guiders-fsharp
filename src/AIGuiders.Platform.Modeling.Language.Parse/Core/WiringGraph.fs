namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>Unified typed document wiring IR over <see cref="LanguageObjectRef"/> (ADR-0091 / ADR-0092 / ADR-0141).</summary>
[<RequireQualifiedAccess>]
type WiringNodeKind =
    | ModuleNode
    | BlockNode of kind: string
    | Port
    | Slot
    | RowType
    | Custom of kind: string

[<RequireQualifiedAccess>]
type WiringEdgeKind =
    | Flow
    | Route
    | Event
    | TypeBind
    | Reference

type WiringNode =
    { Ref: LanguageObjectRef
      Kind: WiringNodeKind
      Scope: LanguageObjectRef option }

type WiringEdge =
    { From: LanguageObjectRef
      FromPort: DotSyntax option
      To: LanguageObjectRef
      ToPort: DotSyntax option
      Kind: WiringEdgeKind
      Scope: LanguageObjectRef option }

type WiringGraph =
    { Nodes: IReadOnlyDictionary<LanguageObjectRef, WiringNode>
      Edges: WiringEdge[]
      RowTypes: IReadOnlyDictionary<LanguageObjectRef, RowTypeOrigin> }

    member this.TryFindNode(refOrPath: LanguageObjectRef) : WiringNode option =
        match this.Nodes.TryGetValue refOrPath with
        | true, node -> Some node
        | false, _ ->
            this.Nodes.Values
            |> Seq.tryFind (fun n ->
                String.Equals(n.Ref.Path.Text, refOrPath.Path.Text, StringComparison.OrdinalIgnoreCase))

module WiringGraph =

    let private emptyRowTypes =
        Dictionary<LanguageObjectRef, RowTypeOrigin>() :> IReadOnlyDictionary<_, _>

    let empty =
        { Nodes = Map.empty :> IReadOnlyDictionary<_, _>
          Edges = Array.empty
          RowTypes = emptyRowTypes }

    let mergeNodes (nodes: seq<WiringNode>) =
        let map = Dictionary<LanguageObjectRef, WiringNode>()
        for node in nodes do
            if String.IsNullOrWhiteSpace node.Ref.Path.Text then
                invalidArg "nodes" "Wiring node ref path is required."
            map.[node.Ref] <- node
        map :> IReadOnlyDictionary<_, _>

    let createWithRowTypes
        (nodes: seq<WiringNode>)
        (edges: seq<WiringEdge>)
        (rowTypes: IReadOnlyDictionary<LanguageObjectRef, RowTypeOrigin>)
        =
        { Nodes = mergeNodes nodes
          Edges = edges |> Seq.toArray
          RowTypes = rowTypes }

    let create (nodes: seq<WiringNode>) (edges: seq<WiringEdge>) =
        createWithRowTypes nodes edges emptyRowTypes

    /// <summary>
    /// Slice the <see cref="WiringGraph"/> to the <paramref name="maxHops"/>-hop neighborhood around <paramref name="focusRef"/>.
    /// Returns the full graph unchanged if <paramref name="focusRef"/> is empty or not found.
    /// </summary>
    let sliceNeighborhood (focusRef: LanguageObjectRef) (maxHops: int) (graph: WiringGraph) : WiringGraph =
        if String.IsNullOrWhiteSpace focusRef.Path.Text then
            graph
        else
            let centerOpt =
                if graph.Nodes.ContainsKey focusRef then
                    Some focusRef
                else
                    graph.Nodes.Keys
                    |> Seq.tryFind (fun k -> String.Equals(k.Path.Text, focusRef.Path.Text, StringComparison.OrdinalIgnoreCase))
                    |> Option.orElseWith (fun () ->
                        graph.Nodes.Keys
                        |> Seq.tryFind (fun k -> String.Equals(k.LeafName, focusRef.LeafName, StringComparison.OrdinalIgnoreCase)))

            match centerOpt with
            | None -> graph
            | Some center ->
                let visited = HashSet<LanguageObjectRef>()
                visited.Add center |> ignore
                let mutable frontier = [ center ]

                for _ in 1 .. (max 1 maxHops) do
                    let next = ResizeArray<LanguageObjectRef>()
                    for cur in frontier do
                        for edge in graph.Edges do
                            if edge.From = cur && visited.Add edge.To then
                                next.Add edge.To
                            if edge.To = cur && visited.Add edge.From then
                                next.Add edge.From
                    frontier <- List.ofSeq next

                let nodes =
                    graph.Nodes.Values
                    |> Seq.filter (fun n -> visited.Contains n.Ref)

                let edges =
                    graph.Edges
                    |> Array.filter (fun e -> visited.Contains e.From && visited.Contains e.To)

                createWithRowTypes nodes edges graph.RowTypes
