namespace AIGuiders.Platform.Modeling.Ide.Session

open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Graphs
open AIGuiders.Platform.Modeling.Paths

type DesignTimeLoadPolicy =
    | Lazy
    | Eager

type SessionPolicy =
    { DesignTimeLoad: DesignTimeLoadPolicy
      EvictOnClose: bool }

module SessionPolicy =
    let defaultPolicy =
        { DesignTimeLoad = Lazy
          EvictOnClose = true }

/// Node payload inside the unified session graph (projects, capabilities, and relation endpoints).
type SolutionGraphNode =
    | Project of ProjectNode
    | Capability of ProjectId * CapabilityNode
    | Ref of GraphNodeRef

module SolutionGraphNode =
    let refOf =
        function
        | Project p -> GraphNodeRef.SessionProject p.Id
        | Capability(pid, cap) -> GraphNodeRef.SessionCapability(pid, cap.Kind)
        | Ref r -> r

type SolutionGraph =
    { Anchor: LogicalPath
      Graph: Graph<GraphNodeRef, SolutionGraphNode, Relation> }

    member this.Projects : ProjectNode list =
        this.Graph.Nodes
        |> Map.values
        |> Seq.choose (function
            | SolutionGraphNode.Project p -> Some p
            | _ -> None)
        |> Seq.toList

    member this.Relations : Relation list =
        this.Graph.Edges

type SolutionSession =
    { Graph: SolutionGraph
      Phase: LifecyclePhase
      Policy: SessionPolicy }

module SolutionSession =
    let create (anchor: LogicalPath) graph =
        { Graph = graph
          Phase = Unloaded
          Policy = SessionPolicy.defaultPolicy }

    let withPhase phase (session: SolutionSession) = { session with Phase = phase }

module SolutionGraph =
    let create (anchor: LogicalPath) (projects: ProjectNode list) (relations: Relation list) : SolutionGraph =
        let nodeMap =
            let withProjectsAndCaps =
                projects
                |> List.fold
                    (fun acc project ->
                        let withProj =
                            Map.add (GraphNodeRef.SessionProject project.Id) (SolutionGraphNode.Project project) acc

                        project.Capabilities
                        |> List.fold
                            (fun accCap cap ->
                                Map.add
                                    (GraphNodeRef.SessionCapability(project.Id, cap.Kind))
                                    (SolutionGraphNode.Capability(project.Id, cap))
                                    accCap)
                            withProj)
                    Map.empty

            relations
            |> List.fold
                (fun acc rel ->
                    let addIfMissing ref m =
                        if Map.containsKey ref m then m else Map.add ref (SolutionGraphNode.Ref ref) m

                    acc |> addIfMissing rel.From |> addIfMissing rel.To)
                withProjectsAndCaps

        let bindings =
            relations
            |> List.map (fun rel -> { From = rel.From; To = rel.To; Edge = rel })

        { Anchor = anchor
          Graph = Graph.ofBindings SolutionGraphNode.refOf (Map.values nodeMap) bindings }

    let projectRefEdges (graph: SolutionGraph) =
        graph.Relations |> List.filter (fun r -> r.Type = RelationType.ProjectRef)

    let orchestrationEdges (graph: SolutionGraph) =
        graph.Relations
        |> List.filter (fun r ->
            match r.Type with
            | RelationType.Requires | RelationType.Invalidates | RelationType.Feeds -> true
            | _ -> false)

    let tryFindProject id (graph: SolutionGraph) =
        match Map.tryFind (GraphNodeRef.SessionProject id) graph.Graph.Nodes with
        | Some(SolutionGraphNode.Project p) -> Some p
        | _ -> None

    let nodeIds (graph: SolutionGraph) =
        seq {
            for project in graph.Projects do
                yield GraphNodeId.project project.Id

                for cap in project.Capabilities do
                    yield GraphNodeId.capability project.Id cap.Kind
        }

    let private relationIdentity (relation: Relation) =
        $"{relation.Type}-{relation.From}-{relation.To}-{relation.Scope}"

    /// Append validated dependency/correspondence edges without duplicating existing identities.
    let mergeRelations (incoming: Relation list) (graph: SolutionGraph) =
        let valid =
            incoming
            |> List.filter (fun rel -> RelationGraph.validateRelation rel |> Result.isOk)

        if List.isEmpty valid then
            graph
        else
            let endpointNodes =
                valid
                |> Seq.collect (fun rel -> [ rel.From; rel.To ])
                |> Seq.distinct
                |> Seq.map SolutionGraphNode.Ref

            let incomingGraph =
                Graph.create
                    SolutionGraphNode.refOf
                    (fun (rel: Relation) -> rel.From, rel.To)
                    endpointNodes
                    valid

            { graph with
                Graph = Graph.merge (fun b -> relationIdentity b.Edge) graph.Graph incomingGraph }

    /// Unified <see cref="Graph{Id, Node, Edge}"/> view of <paramref name="graph"/>.
    let toGraph (graph: SolutionGraph) : Graph<GraphNodeRef, SolutionGraphNode, Relation> =
        graph.Graph
