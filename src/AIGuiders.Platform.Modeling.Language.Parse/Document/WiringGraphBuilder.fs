namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.DataFlow
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>Builds a unified typed <see cref="WiringGraph"/> over <see cref="LanguageObjectRef"/> across compiled units, blocks, ports, flow edges, and row types.</summary>
module WiringGraphBuilder =

    let private addNode
        (nodes: Dictionary<LanguageObjectRef, WiringNode>)
        (nodeRef: LanguageObjectRef)
        (kind: WiringNodeKind)
        (scope: LanguageObjectRef option)
        =
        if not (String.IsNullOrWhiteSpace nodeRef.Path.Text) && not (nodes.ContainsKey nodeRef) then
            nodes.[nodeRef] <- { Ref = nodeRef; Kind = kind; Scope = scope }

    let private resolveOrAddNode
        (nodes: Dictionary<LanguageObjectRef, WiringNode>)
        (fallbackKind: LanguageObjectKind option)
        (wiringKind: WiringNodeKind)
        (path: DotSyntax)
        (scope: LanguageObjectRef option)
        : LanguageObjectRef =
        match nodes.Keys |> Seq.tryFind (fun k -> String.Equals(k.Path.Text, path.Text, StringComparison.OrdinalIgnoreCase)) with
        | Some existing -> existing
        | None ->
            let created = LanguageObjectRef.create fallbackKind path
            addNode nodes created wiringKind scope
            created

    let private portTypeRef (pt: PortType) : LanguageObjectRef =
        let name =
            match pt with
            | PortType.Stream t -> t
            | PortType.Scalar t -> t
        LanguageObjectRef.ofKindAndId LanguageObjectKind.Type name

    let private flowNodeKeyword (kind: FlowNodeKind) : string =
        match kind with
        | FlowNodeKind.Source -> "source"
        | FlowNodeKind.Transformer -> "transformer"
        | FlowNodeKind.Composite -> "flow"
        | FlowNodeKind.Stage s -> s

    let build
        (units: seq<string option * string option * UnitGrammar.UnitEnvelope option * obj option>)
        (catalog: TypeCatalog)
        : WiringGraph =
        let nodes = Dictionary<LanguageObjectRef, WiringNode>()
        let edges = ResizeArray<WiringEdge>()
        let origins = Dictionary<LanguageObjectRef, RowTypeOrigin>()

        for KeyValue(name, def) in catalog.Definitions do
            let origin = def.Origin
            let typeRef = LanguageObjectRef.ofKindAndId LanguageObjectKind.Type name
            let nsScope = origin.Namespace |> Option.map LanguageObjectRef.ofId
            addNode nodes typeRef WiringNodeKind.RowType nsScope
            origins.[typeRef] <- origin

        let addFlowGraph (scope: LanguageObjectRef option) (graph: FlowGraph) =
            for KeyValue(_, fn) in graph.Nodes do
                let kw = flowNodeKeyword fn.Kind
                let fnRef = LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block kw) fn.Id
                addNode nodes fnRef (WiringNodeKind.BlockNode kw) scope

                for p in fn.Inputs do
                    let portRef = LanguageObjectRef.create (Some LanguageObjectKind.Port) (DotSyntax.ofSegments [ fn.Id; p.Name ])
                    let portName = DotSyntax.parse p.Name
                    addNode nodes portRef WiringNodeKind.Port scope
                    edges.Add
                        { From = portTypeRef p.Type
                          FromPort = None
                          To = portRef
                          ToPort = Some portName
                          Kind = WiringEdgeKind.TypeBind
                          Scope = scope }

                for p in fn.Outputs do
                    let portRef = LanguageObjectRef.create (Some LanguageObjectKind.Port) (DotSyntax.ofSegments [ fn.Id; p.Name ])
                    let portName = DotSyntax.parse p.Name
                    addNode nodes portRef WiringNodeKind.Port scope
                    edges.Add
                        { From = portRef
                          FromPort = Some portName
                          To = portTypeRef p.Type
                          ToPort = None
                          Kind = WiringEdgeKind.TypeBind
                          Scope = scope }

            for e in graph.Edges do
                let fromRef = resolveOrAddNode nodes None WiringNodeKind.Slot (DotSyntax.parse e.From.NodeId) scope
                let toRef = resolveOrAddNode nodes None WiringNodeKind.Slot (DotSyntax.parse e.To.NodeId) scope
                edges.Add
                    { From = fromRef
                      FromPort = Some(DotSyntax.parse e.From.PortName)
                      To = toRef
                      ToPort = Some(DotSyntax.parse e.To.PortName)
                      Kind = WiringEdgeKind.Flow
                      Scope = scope }

        for kindOpt, idOpt, envOpt, payloadOpt in units do
            let modRefOpt =
                idOpt
                |> Option.map (fun id ->
                    LanguageObjectRef.create (kindOpt |> Option.map LanguageObjectKind.Module) (DotSyntax.Ident id))

            modRefOpt
            |> Option.iter (fun modRef -> addNode nodes modRef WiringNodeKind.ModuleNode modRefOpt)

            let hasProjectedFlowGraph =
                match payloadOpt with
                | Some(:? FlowUnitProjection as fp) -> fp.Graph.Edges.Length > 0
                | Some(:? FlowGraph as fg) -> fg.Edges.Length > 0
                | _ -> false

            let rec walkContainer
                (parentRefOpt: LanguageObjectRef option)
                (currentScope: LanguageObjectRef option)
                (view: UnitGrammar.ContainerView)
                =
                for (blk: BlockDeclarationSyntax) in view.Blocks do
                    let blkRefOpt, nextScope =
                        match blk.Opener.Identifier with
                        | Some bid ->
                            let blkRef = LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block blk.Opener.Keyword) bid
                            addNode nodes blkRef (WiringNodeKind.BlockNode blk.Opener.Keyword) currentScope
                            parentRefOpt
                            |> Option.iter (fun parentRef ->
                                edges.Add
                                    { From = parentRef
                                      FromPort = None
                                      To = blkRef
                                      ToPort = None
                                      Kind = WiringEdgeKind.Route
                                      Scope = currentScope })
                            Some blkRef, Some blkRef
                        | None ->
                            let anonScope = LanguageObjectRef.ofKindAndId (LanguageObjectKind.Block blk.Opener.Keyword) blk.Opener.Keyword
                            parentRefOpt, Some anonScope

                    walkContainer blkRefOpt nextScope (UnitGrammar.view blk.Members)

                if not hasProjectedFlowGraph then
                    for (link: FlowLinkSyntax) in view.FlowLinks do
                        let fromRef = resolveOrAddNode nodes None WiringNodeKind.Slot link.FromPath currentScope
                        let toRef = resolveOrAddNode nodes None WiringNodeKind.Slot link.ToPath currentScope
                        edges.Add
                            { From = fromRef
                              FromPort = link.FromPort |> Option.map DotSyntax.parse
                              To = toRef
                              ToPort = link.ToPort |> Option.map DotSyntax.parse
                              Kind = WiringEdgeKind.Flow
                              Scope = currentScope }

            match envOpt with
            | Some env ->
                for (imp: ImportDeclarationSyntax) in env.Imports do
                    let modRef =
                        modRefOpt
                        |> Option.defaultWith (fun () -> LanguageObjectRef.ofId env.Id)
                    let impKind =
                        imp.Kind
                        |> Option.map (fun k -> LanguageObjectKind.Module k)
                    edges.Add
                        { From = modRef
                          FromPort = imp.Kind |> Option.map DotSyntax.parse
                          To = LanguageObjectRef.create impKind imp.TargetPath
                          ToPort = None
                          Kind = WiringEdgeKind.Reference
                          Scope = modRefOpt }

                walkContainer modRefOpt modRefOpt env.View
            | None -> ()

            match payloadOpt with
            | Some(:? FlowUnitProjection as fp) -> addFlowGraph modRefOpt fp.Graph
            | Some(:? FlowGraph as fg) -> addFlowGraph modRefOpt fg
            | _ -> ()

        WiringGraph.createWithRowTypes nodes.Values edges origins
