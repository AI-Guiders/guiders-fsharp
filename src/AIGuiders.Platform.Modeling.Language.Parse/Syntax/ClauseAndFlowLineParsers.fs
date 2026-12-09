namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module ClauseAndFlowLineParsers =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let tryParseClauseLine (positionalDirectives: Set<string>) (tokens: Token list) : ClauseKind option =
        let sigTokens = SurfaceLineHelpers.significantTokens tokens

        if sigTokens |> List.exists (fun t -> t.Kind = TokenKind.Eq) then
            None
        else
            match sigTokens with
            | { Kind = TokenKind.Ident; Value = kw } :: rest when eqCI kw "namespace" ->
                SurfaceLineHelpers.tryParseDottedName rest |> Option.map ClauseKind.NamespaceClause
            | [ { Kind = TokenKind.Ident; Value = kw }; { Kind = TokenKind.Ident; Value = scopeKind } ]
                when eqCI kw "scope" ->
                Some(ClauseKind.ScopeClause(scopeKind.Trim().ToLowerInvariant()))
            | [ { Kind = TokenKind.Ident; Value = kw }; { Kind = TokenKind.Ident; Value = target } ]
                when eqCI kw "use" ->
                Some(ClauseKind.UsePresetClause target)
            | [ { Kind = TokenKind.Ident; Value = kw }; { Kind = TokenKind.Ident; Value = useKind }; { Kind = TokenKind.Ident; Value = target } ]
                when eqCI kw "use" ->
                if eqCI useKind "provider" then
                    let binding =
                        if eqCI target "infer" then ProviderBindingSyntax.Infer
                        else ProviderBindingSyntax.Named target
                    Some(ClauseKind.UseProviderClause binding)
                else
                    Some(ClauseKind.UseClause(useKind.ToLowerInvariant(), target))
            | [ { Kind = TokenKind.Ident; Value = kw }; { Kind = TokenKind.Ident; Value = dir }; { Kind = TokenKind.Ident; Value = portName } ]
                when eqCI kw "default" && eqCI dir "input" ->
                Some(ClauseKind.DefaultPortClause(PortDirection.Input, portName))
            | [ { Kind = TokenKind.Ident; Value = kw }; { Kind = TokenKind.Ident; Value = dir }; { Kind = TokenKind.Ident; Value = portName } ]
                when eqCI kw "default" && eqCI dir "output" ->
                Some(ClauseKind.DefaultPortClause(PortDirection.Output, portName))
            | { Kind = TokenKind.Ident; Value = kw } :: rest
                when positionalDirectives.Contains(kw.ToLowerInvariant()) && not rest.IsEmpty ->
                let args = rest |> List.map (fun t -> t.Value) |> Array.ofList
                Some(ClauseKind.DirectiveClause(kw.ToLowerInvariant(), args))
            | _ -> None

    /// <summary>Flow-link line: `producer [outPort] -> [inPort] consumer` —
    /// the left side is endpoint-then-port, the right side is port-then-endpoint.</summary>
    let tryParseFlowLinkLine (tokens: Token list) : (string * string option * string * string option) option =
        match tokens |> List.tryFindIndex (fun t -> t.Kind = TokenKind.FlowArrow) with
        | None -> None
        | Some _ ->
            let readDotted (segment: Token list) =
                let identTokens = segment |> List.takeWhile (fun t -> t.Kind = TokenKind.Ident || t.Kind = TokenKind.Dot)

                if identTokens.IsEmpty then
                    None
                elif (List.last identTokens).Kind = TokenKind.Dot then
                    None
                else
                    Some(identTokens |> List.map (fun t -> t.Value) |> String.concat "", segment |> List.skip identTokens.Length)

            let readBracketPort (segment: Token list) =
                match segment with
                | { Kind = TokenKind.LBracket } :: rest ->
                    match readDotted rest with
                    | Some(portName, { Kind = TokenKind.RBracket } :: afterBracket) ->
                        Some(portName, afterBracket)
                    | _ -> None
                | _ -> None

            let readLeft (segment: Token list) =
                match readDotted segment with
                | None -> None
                | Some(nodeName, []) -> Some(nodeName, None)
                | Some(nodeName, afterIdents) ->
                    match readBracketPort afterIdents with
                    | Some(port, []) -> Some(nodeName, Some port)
                    | _ -> None

            let readRight (segment: Token list) =
                match segment with
                | { Kind = TokenKind.LBracket } :: _ ->
                    match readBracketPort segment with
                    | Some(port, rest) ->
                        match readDotted rest with
                        | Some(nodeName, []) -> Some(nodeName, Some port)
                        | _ -> None
                    | None -> None
                | _ ->
                    match readDotted segment with
                    | Some(nodeName, []) -> Some(nodeName, None)
                    | _ -> None

            let sigTokens = SurfaceLineHelpers.significantTokens tokens
            match sigTokens |> List.tryFindIndex (fun t -> t.Kind = TokenKind.FlowArrow) with
            | None -> None
            | Some sigArrowIdx ->
                let leftSide, rightWithArrow = sigTokens |> List.splitAt sigArrowIdx
                let rightSide = rightWithArrow |> List.skip 1

                match readLeft leftSide, readRight rightSide with
                | Some(fromNode, fromPort), Some(toNode, toPort) -> Some(fromNode, fromPort, toNode, toPort)
                | _ -> None
