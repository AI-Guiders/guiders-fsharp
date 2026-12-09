namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Pluggable Wave 2 line grammars (`type.field`, `ports.declaration`, `flow.arrow_link`, `clause.directive`).
module Wave2LineGrammars =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let typeField (typeBlockKeyword: string) : LineGrammarDescriptor =
        { Id = "types.field"
          TryParse = fun ctx ->
              match ctx.ContainerOpener with
              | Some opener when eqCI opener.Keyword typeBlockKeyword ->
                  match TypeAndPortLineParsers.tryParseTypeFieldLine ctx.RawTokens with
                  | Some(optional, schemaType, fieldName) ->
                      Some(
                          SurfaceAstNode.TypeFieldDeclaration
                              { Id = ctx.NodeId
                                Span = ctx.Span
                                Optional = optional
                                FieldType = schemaType
                                FieldPath = DotSyntax.parse fieldName
                                FieldName = fieldName
                                Tokens = ctx.SyntaxTokens })
                  | None -> None
              | _ -> None }

    let portDecl (portsBlockKeyword: string) : LineGrammarDescriptor =
        { Id = "ports.declaration"
          TryParse = fun ctx ->
              match ctx.ContainerOpener with
              | Some opener when eqCI opener.Keyword portsBlockKeyword ->
                  match ClauseAndFlowLineParsers.tryParseClauseLine Set.empty ctx.RawTokens with
                  | Some(ClauseKind.DefaultPortClause _ as kind) ->
                      Some(
                          SurfaceAstNode.ClauseDeclaration
                              { Id = ctx.NodeId
                                Span = ctx.Span
                                Kind = kind
                                Tokens = ctx.SyntaxTokens })
                  | _ ->
                      match TypeAndPortLineParsers.tryParsePortLine ctx.RawTokens with
                      | Some(role, shape, portName, valueType, defaultValue, columnBinding) ->
                          Some(
                              SurfaceAstNode.PortDeclaration
                                  { Id = ctx.NodeId
                                    Span = ctx.Span
                                    Role = role
                                    PortShape = shape
                                    PortName = portName
                                    ValueType = valueType
                                    DefaultValue = defaultValue
                                    ColumnBinding = columnBinding
                                    Tokens = ctx.SyntaxTokens })
                      | None -> None
              | _ -> None }

    let flowArrow : LineGrammarDescriptor =
        { Id = "flow.arrow_link"
          TryParse = fun ctx ->
              if ctx.RawTokens |> List.exists (fun t -> t.Kind = TokenKind.FlowArrow) then
                  match ClauseAndFlowLineParsers.tryParseFlowLinkLine ctx.RawTokens with
                  | Some(fromNode, fromPort, toNode, toPort) ->
                      let sourceEndpoint = FlowEndpointSyntax.create fromNode fromPort
                      let targetEndpoint = FlowEndpointSyntax.create toNode toPort
                      Some(
                          SurfaceAstNode.FlowLinkDeclaration
                              { Id = ctx.NodeId
                                Span = ctx.Span
                                Source = sourceEndpoint
                                Target = targetEndpoint
                                FromPath = sourceEndpoint.Path
                                FromNode = fromNode
                                FromPort = fromPort
                                ToPath = targetEndpoint.Path
                                ToNode = toNode
                                ToPort = toPort
                                Tokens = ctx.SyntaxTokens })
                  | None -> None
              else
                  None }

    let clauseDirective (positionalDirectives: Set<string>) (excludedBlocks: Set<string>) : LineGrammarDescriptor =
        { Id = "clause.directive"
          TryParse = fun ctx ->
              match ctx.ContainerOpener with
              | Some opener when excludedBlocks.Contains(opener.Keyword.ToLowerInvariant()) -> None
              | _ ->
                  match ClauseAndFlowLineParsers.tryParseClauseLine positionalDirectives ctx.RawTokens with
                  | Some kind ->
                      Some(
                          SurfaceAstNode.ClauseDeclaration
                              { Id = ctx.NodeId
                                Span = ctx.Span
                                Kind = kind
                                Tokens = ctx.SyntaxTokens })
                  | None -> None }

    let standard (positionalDirectives: string seq) : LineGrammarDescriptor list =
        let dirs =
            positionalDirectives
            |> Seq.map (fun s -> s.Trim().ToLowerInvariant())
            |> Set.ofSeq
        [ typeField "type"
          portDecl "ports"
          flowArrow
          clauseDirective dirs (set [ "type"; "ports" ]) ]
