namespace AIGuiders.Platform.Modeling.Ide.Session

open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Graphs
open AIGuiders.Platform.Modeling.LanguageIntelligence.Relations

type FreezeMode =
    | Local of ProjectId
    | ProjClosure of ProjectId
    | Solution
    | Custom of ProjectId list

type FrozenProjectSnapshot =
    { ProjectId: ProjectId
      Revision: SessionRevision
      Capabilities: CapabilityNode list
      Documents: Map<DocId, DocumentText> }

type FrozenTreeSnapshot =
    { Revision: SessionRevision
      Mode: FreezeMode
      Projects: FrozenProjectSnapshot list }

module FrozenSnapshot =
    let private dependencyClosure (graph: SolutionGraph) (root: ProjectId) =
        Graph.filterEdges (fun b -> b.Edge.Type = RelationType.ProjectRef) graph.Graph
        |> GraphTraversal.reachable TraversalDirection.Forward [ GraphNodeRef.SessionProject root ]
        |> Set.toList
        |> List.choose (function
            | GraphNodeRef.SessionProject pid -> Some pid
            | _ -> None)

    let resolveProjects (graph: SolutionGraph) (mode: FreezeMode) =
        match mode with
        | Local id -> [ id ]
        | ProjClosure root -> dependencyClosure graph root
        | Solution -> graph.Projects |> List.map (fun p -> p.Id)
        | Custom ids -> ids

    let private freezeProject
        (revision: SessionRevision)
        (graph: SolutionGraph)
        (registry: DocumentRegistry)
        (contents: Map<DocId, DocumentText>)
        (projectId: ProjectId)
        =
        let capabilities =
            graph.Projects
            |> List.tryFind (fun p -> p.Id = projectId)
            |> Option.map (fun n -> n.Capabilities)
            |> Option.defaultValue []

        let projectContents = DocumentRegistryOps.contentsForProject projectId registry contents

        { ProjectId = projectId
          Revision = revision
          Capabilities = capabilities
          Documents = projectContents }

    let freezeTree
        (revision: SessionRevision)
        (graph: SolutionGraph)
        (registry: DocumentRegistry)
        (contents: Map<DocId, DocumentText>)
        (mode: FreezeMode)
        =
        let projects =
            resolveProjects graph mode
            |> List.map (freezeProject revision graph registry contents)

        { Revision = revision
          Mode = mode
          Projects = projects }
