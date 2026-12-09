namespace AIGuiders.Platform.Modeling.Language.Parse.DataFlow

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

type FlowUnitProjection =
    { ModuleId: string
      BoundaryPorts: FlowPortsParser.ParsedPorts option
      Graph: FlowGraph }

/// <summary>Projects typed <see cref="FlowGraph"/> IR from any flow/graph unit AST over L(Sigma).</summary>
module FlowGraphProjector =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    type private NodePortsMeta =
        { Node: FlowNode
          DefaultInput: string option
          DefaultOutput: string option }

    let private toFlowPorts (decls: FlowPortsParser.ParsedPortDecl[]) : FlowPort[] =
        decls
        |> Array.map (fun d -> { Name = d.Name; Type = FlowPortsParser.toPortType d })

    let private findPortsBlock (members: SurfaceAstNode[]) : BlockDeclarationSyntax option =
        members
        |> Array.tryPick (function
            | SurfaceAstNode.BlockDeclaration b when eqCI b.Opener.Keyword "ports" -> Some b
            | _ -> None)

    let private classifyNodeKind (keyword: string) : FlowNodeKind =
        match keyword.Trim().ToLowerInvariant() with
        | "source" -> FlowNodeKind.Source
        | "transformer" -> FlowNodeKind.Transformer
        | "flow" -> FlowNodeKind.Composite
        | other -> FlowNodeKind.Stage other

    let private resolveOutputPort (meta: NodePortsMeta) (explicitPort: string option) (nodeId: string) (offset: int) : string =
        match explicitPort with
        | Some p -> p
        | None ->
            match meta.DefaultOutput with
            | Some d -> d
            | None ->
                match meta.Node.Outputs with
                | [| single |] -> single.Name
                | _ ->
                    raise (
                        LanguageParseException(
                            $"Flow link from '{nodeId}' requires an explicit output port when node has {meta.Node.Outputs.Length} outputs.",
                            offset
                        ))

    let private resolveInputPort (meta: NodePortsMeta) (explicitPort: string option) (nodeId: string) (offset: int) : string =
        match explicitPort with
        | Some p -> p
        | None ->
            match meta.DefaultInput with
            | Some d -> d
            | None ->
                match meta.Node.Inputs with
                | [| single |] -> single.Name
                | _ ->
                    raise (
                        LanguageParseException(
                            $"Flow link to '{nodeId}' requires an explicit input port when node has {meta.Node.Inputs.Length} inputs.",
                            offset
                        ))

    let validatePortsBlock (block: BlockDeclarationSyntax) : FlowPortsParser.ParsedPorts =
        FlowPortsParser.projectPortsFromAst block.Members

    let projectFromMembers (moduleId: string) (members: SurfaceAstNode[]) : FlowUnitProjection =
        let mutable boundaryPorts: FlowPortsParser.ParsedPorts option = None
        let nodeMetas = Dictionary<string, NodePortsMeta>(StringComparer.OrdinalIgnoreCase)
        let rawLinks = ResizeArray<FlowLinkDef * int>()

        let rec collectLinks (nodes: SurfaceAstNode[]) =
            for n in nodes do
                match n with
                | SurfaceAstNode.FlowLinkDeclaration l ->
                    rawLinks.Add(
                        { FromNode = l.FromNode
                          FromPort = l.FromPort
                          ToNode = l.ToNode
                          ToPort = l.ToPort },
                        l.Span.Start)
                | SurfaceAstNode.BlockDeclaration b when not (eqCI b.Opener.Keyword "ports") ->
                    if b.Opener.Identifier.IsNone then
                        collectLinks b.Members
                | _ -> ()

        for node in members do
            match node with
            | SurfaceAstNode.BlockDeclaration b when eqCI b.Opener.Keyword "ports" ->
                boundaryPorts <- Some(validatePortsBlock b)
            | SurfaceAstNode.BlockDeclaration b when b.Opener.Identifier.IsSome ->
                let nodeId = b.Opener.Identifier.Value
                let kind = classifyNodeKind b.Opener.Keyword
                let parsedPorts =
                    match findPortsBlock b.Members with
                    | Some pb -> validatePortsBlock pb
                    | None ->
                        { Inputs = [||]
                          Outputs = [||]
                          Params = [||]
                          DefaultInput = None
                          DefaultOutput = None }

                let innerFlow =
                    match kind with
                    | FlowNodeKind.Composite -> Some nodeId
                    | _ -> None

                let flowNode =
                    { Id = nodeId
                      Kind = kind
                      Inputs = toFlowPorts parsedPorts.Inputs
                      Outputs = toFlowPorts parsedPorts.Outputs
                      InnerFlowId = innerFlow }

                nodeMetas.[nodeId] <-
                    { Node = flowNode
                      DefaultInput = parsedPorts.DefaultInput
                      DefaultOutput = parsedPorts.DefaultOutput }
            | _ -> ()

        collectLinks members

        let nodes = nodeMetas.Values |> Seq.map (fun m -> m.Node) |> Seq.toArray
        let edges =
            if nodeMetas.Count = 0 then
                [||]
            else
                rawLinks
                |> Seq.map (fun (link, offset) ->
                    let fromPort =
                        match link.FromPort with
                        | Some p -> p
                        | None ->
                            match nodeMetas.TryGetValue link.FromNode with
                            | true, meta -> resolveOutputPort meta None link.FromNode offset
                            | false, _ -> ""
                    let toPort =
                        match link.ToPort with
                        | Some p -> p
                        | None ->
                            match nodeMetas.TryGetValue link.ToNode with
                            | true, meta -> resolveInputPort meta None link.ToNode offset
                            | false, _ -> ""
                    { From =
                        { NodeId = link.FromNode
                          PortName = fromPort }
                      To =
                        { NodeId = link.ToNode
                          PortName = toPort } })
                |> Seq.toArray

        { ModuleId = moduleId
          BoundaryPorts = boundaryPorts
          Graph = FlowGraph.ofNodes nodes edges }

    let projectEnvelope (env: UnitGrammar.UnitEnvelope) : FlowUnitProjection =
        projectFromMembers env.Id env.Body
