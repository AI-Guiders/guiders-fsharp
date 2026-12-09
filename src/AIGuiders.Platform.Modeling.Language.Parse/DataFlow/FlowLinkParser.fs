namespace AIGuiders.Platform.Modeling.Language.Parse.DataFlow

open System
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

type FlowLinkDef =
    { FromNode: string
      FromPort: string option
      ToNode: string
      ToPort: string option }

/// Flow links: <c>producer [outPort] -&gt; [inPort] consumer</c> (brackets = port names; left = output, right = input).
module FlowLinkParser =

    let private readDottedSameLine (reader: TokenReader) =
        let root = reader.ReadIdentSameLine()

        let rec extend (left: string) =
            if reader.IsOnNewline() then
                left
            elif not (reader.IsAt TokenKind.Dot) then
                left
            else
                reader.Advance()

                if reader.IsOnNewline() then
                    raise (LanguageParseException("flow link endpoint requires an identifier after '.'."))

                extend $"{left}.{reader.ReadIdentSameLine()}"

        extend root

    let readEndpointSameLine (reader: TokenReader) =
        if reader.IsOnNewline() then
            raise (LanguageParseException("flow link endpoint is required."))

        readDottedSameLine reader

    let tryReadBracketPortSameLine (reader: TokenReader) =
        if reader.IsOnNewline() then
            None
        elif reader.RawKind <> TokenKind.LBracket then
            None
        else
            reader.Advance()
            let portName = readDottedSameLine reader

            if String.IsNullOrWhiteSpace portName then
                raise (LanguageParseException("flow link port name is required inside []."))

            if reader.RawKind <> TokenKind.RBracket then
                raise (LanguageParseException("flow link port requires closing ']'."))

            reader.Advance()
            Some portName

    let tryParseLink (reader: TokenReader) (fromNode: string) (fromPort: string option) =
        if not (reader.IsAt TokenKind.FlowArrow) then
            None
        else
            reader.Advance()
            let toPortFromBracket = tryReadBracketPortSameLine reader
            let toNode = readEndpointSameLine reader

            if String.IsNullOrWhiteSpace toNode then
                raise (LanguageParseException("flow link requires a target node after ->."))

            Some
                { FromNode = fromNode
                  FromPort = fromPort
                  ToNode = toNode
                  ToPort = toPortFromBracket }

    let tryProjectLinksFromAst (members: SurfaceAstNode[]) : FlowLinkDef list option =
        let mutable ok = true
        let links = ResizeArray<FlowLinkDef>()

        for memberNode in members do
            match memberNode with
            | SurfaceAstNode.FlowLinkDeclaration link ->
                links.Add
                    { FromNode = link.FromNode
                      FromPort = link.FromPort
                      ToNode = link.ToNode
                      ToPort = link.ToPort }
            | SurfaceAstNode.BlankLine _
            | SurfaceAstNode.EndBlock _ -> ()
            | node when SurfaceAst.isTrivia node -> ()
            | _ -> ok <- false

        if ok then Some(List.ofSeq links) else None
