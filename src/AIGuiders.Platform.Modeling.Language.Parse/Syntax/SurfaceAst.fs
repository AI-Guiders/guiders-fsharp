namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module SurfaceAst =

    let id (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.CompilationUnit n -> n.Id
        | SurfaceAstNode.ModuleDeclaration n -> n.Id
        | SurfaceAstNode.BlockDeclaration n -> n.Id
        | SurfaceAstNode.EndBlock n -> n.Id
        | SurfaceAstNode.Line n -> n.Id
        | SurfaceAstNode.BlankLine n -> n.Id
        | SurfaceAstNode.ImportDeclaration n -> n.Id
        | SurfaceAstNode.TypeFieldDeclaration n -> n.Id
        | SurfaceAstNode.PropertyAssignment n -> n.Id
        | SurfaceAstNode.PortDeclaration n -> n.Id
        | SurfaceAstNode.FlowLinkDeclaration n -> n.Id
        | SurfaceAstNode.ClauseDeclaration n -> n.Id
        | SurfaceAstNode.TableRowDeclaration n -> n.Id
        | SurfaceAstNode.CustomNode n -> n.Id

    let span (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.CompilationUnit n -> n.Span
        | SurfaceAstNode.ModuleDeclaration n -> n.Span
        | SurfaceAstNode.BlockDeclaration n -> n.Span
        | SurfaceAstNode.EndBlock n -> n.Span
        | SurfaceAstNode.Line n -> n.Span
        | SurfaceAstNode.BlankLine n -> n.Span
        | SurfaceAstNode.ImportDeclaration n -> n.Span
        | SurfaceAstNode.TypeFieldDeclaration n -> n.Span
        | SurfaceAstNode.PropertyAssignment n -> n.Span
        | SurfaceAstNode.PortDeclaration n -> n.Span
        | SurfaceAstNode.FlowLinkDeclaration n -> n.Span
        | SurfaceAstNode.ClauseDeclaration n -> n.Span
        | SurfaceAstNode.TableRowDeclaration n -> n.Span
        | SurfaceAstNode.CustomNode n -> n.Span

    let members (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.CompilationUnit n -> n.Members
        | SurfaceAstNode.ModuleDeclaration n -> n.Members
        | SurfaceAstNode.BlockDeclaration n -> n.Members
        | _ -> Array.empty

    let tokens (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.ModuleDeclaration n -> n.Tokens
        | SurfaceAstNode.BlockDeclaration n -> n.Tokens
        | SurfaceAstNode.EndBlock n -> n.Tokens
        | SurfaceAstNode.Line n -> n.Tokens
        | SurfaceAstNode.ImportDeclaration n -> n.Tokens
        | SurfaceAstNode.TypeFieldDeclaration n -> n.Tokens
        | SurfaceAstNode.PropertyAssignment n -> n.Tokens
        | SurfaceAstNode.PortDeclaration n -> n.Tokens
        | SurfaceAstNode.FlowLinkDeclaration n -> n.Tokens
        | SurfaceAstNode.ClauseDeclaration n -> n.Tokens
        | SurfaceAstNode.TableRowDeclaration n -> n.Tokens
        | SurfaceAstNode.CustomNode n -> n.Tokens
        | _ -> Array.empty

    let withSpan (node: SurfaceAstNode) (newSpan: TextSpan) (newMembers: SurfaceAstNode[]) =
        match node with
        | SurfaceAstNode.CompilationUnit n -> SurfaceAstNode.CompilationUnit { n with Span = newSpan; Members = newMembers }
        | SurfaceAstNode.ModuleDeclaration n -> SurfaceAstNode.ModuleDeclaration { n with Span = newSpan; Members = newMembers }
        | SurfaceAstNode.BlockDeclaration n -> SurfaceAstNode.BlockDeclaration { n with Span = newSpan; Members = newMembers }
        | _ -> node

    let nodeKind (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.CompilationUnit _ -> SurfaceAstNodeKind.CompilationUnit
        | SurfaceAstNode.ModuleDeclaration _ -> SurfaceAstNodeKind.ModuleDeclaration
        | SurfaceAstNode.BlockDeclaration _ -> SurfaceAstNodeKind.BlockDeclaration
        | SurfaceAstNode.EndBlock _ -> SurfaceAstNodeKind.EndBlock
        | SurfaceAstNode.Line _ -> SurfaceAstNodeKind.Line
        | SurfaceAstNode.BlankLine _ -> SurfaceAstNodeKind.BlankLine
        | SurfaceAstNode.ImportDeclaration _ -> SurfaceAstNodeKind.ImportDeclaration
        | SurfaceAstNode.TypeFieldDeclaration _ -> SurfaceAstNodeKind.TypeFieldDeclaration
        | SurfaceAstNode.PropertyAssignment _ -> SurfaceAstNodeKind.PropertyAssignment
        | SurfaceAstNode.PortDeclaration _ -> SurfaceAstNodeKind.PortDeclaration
        | SurfaceAstNode.FlowLinkDeclaration _ -> SurfaceAstNodeKind.FlowLinkDeclaration
        | SurfaceAstNode.ClauseDeclaration _ -> SurfaceAstNodeKind.ClauseDeclaration
        | SurfaceAstNode.TableRowDeclaration _ -> SurfaceAstNodeKind.TableRowDeclaration
        | SurfaceAstNode.CustomNode _ -> SurfaceAstNodeKind.CustomNode

    let isEndBlock (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.EndBlock _ -> true
        | _ -> false

    let outlineLabel (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.CompilationUnit _ -> "<unit>"
        | SurfaceAstNode.ModuleDeclaration n ->
            $"module {n.Directive.Kind} {n.Directive.Identifier}"
        | SurfaceAstNode.BlockDeclaration n ->
            match n.Opener with
            | BlockOpener.Named(keyword, identifier) -> $"{keyword} {identifier}"
            | BlockOpener.Anonymous keyword -> keyword
        | SurfaceAstNode.EndBlock n ->
            match n.EndId with
            | Some endId -> $"end {n.EndKeyword} {endId}"
            | None -> $"end {n.EndKeyword}"
        | SurfaceAstNode.CustomNode n when not (String.IsNullOrWhiteSpace n.OutlineLabel) ->
            n.OutlineLabel
        | _ ->
            String.Join(" ", tokens node |> Array.map (fun token -> token.Text)).Trim()

    let isTrivia (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.BlankLine _ -> true
        | SurfaceAstNode.Line n ->
            not (Array.isEmpty n.Tokens)
            && n.Tokens
               |> Array.forall (fun token ->
                   token.LexKind = TokenKind.LineComment
                   || token.LexKind = TokenKind.DocComment
                   || token.LexKind = TokenKind.BlockComment)
        | _ -> false

    let rec outline (node: SurfaceAstNode) : (SurfaceAstNodeKind * string * obj list) option =
        if isTrivia node then
            None
        else
            let childOutlines =
                members node
                |> Array.choose outline
                |> Array.map box
                |> Array.toList
            Some(nodeKind node, outlineLabel node, childOutlines)

    let tryDocCommentLine (node: SurfaceAstNode) : string option =
        match node with
        | SurfaceAstNode.Line n when
            n.Tokens.Length = 1 && n.Tokens.[0].LexKind = TokenKind.DocComment ->
            Some n.Tokens.[0].Value
        | _ -> None

    let collectLeadingDocs (root: SurfaceAstNode) : System.Collections.Generic.IReadOnlyDictionary<NodeId, string> =
        let result = System.Collections.Generic.Dictionary<NodeId, string>()
        let rec walkChildren (children: SurfaceAstNode[]) (inheritedPending: ResizeArray<string>) =
            let pending = inheritedPending
            for child in children do
                match tryDocCommentLine child with
                | Some docLine ->
                    pending.Add docLine
                | None ->
                    match child with
                    | SurfaceAstNode.BlankLine _ -> pending.Clear()
                    | _ when isTrivia child -> ()
                    | _ ->
                        if pending.Count > 0 then
                            let md = String.Join("\n", pending).Trim()
                            if not (String.IsNullOrWhiteSpace md) then
                                result.[id child] <- md
                            pending.Clear()

                        let childMembers = members child
                        if childMembers.Length > 0 then
                            walkChildren childMembers (ResizeArray<string>())

        let rootMembers = members root
        if rootMembers.Length > 0 then
            walkChildren rootMembers (ResizeArray<string>())
        result :> System.Collections.Generic.IReadOnlyDictionary<_, _>

    let isOutlineNode (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.ModuleDeclaration _
        | SurfaceAstNode.BlockDeclaration _ -> true
        | _ -> false

    let isConceptNode (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.ModuleDeclaration _
        | SurfaceAstNode.BlockDeclaration _
        | SurfaceAstNode.ImportDeclaration _
        | SurfaceAstNode.TypeFieldDeclaration _
        | SurfaceAstNode.PropertyAssignment _
        | SurfaceAstNode.PortDeclaration _
        | SurfaceAstNode.FlowLinkDeclaration _
        | SurfaceAstNode.ClauseDeclaration _
        | SurfaceAstNode.TableRowDeclaration _
        | SurfaceAstNode.CustomNode _ -> true
        | _ -> false

    let tryTitle (node: SurfaceAstNode) =
        let toks = tokens node
        toks
        |> Array.tryFindIndex (fun token -> token.Keyword = Some CoreKeyword.As)
        |> Option.bind (fun index ->
            if index + 1 < toks.Length then
                let next = toks.[index + 1]
                if next.LexKind = TokenKind.String then Some next.Value else None
            else
                None)

    let rec hasClosingEndBlock (node: SurfaceAstNode) (keyword: string) (identifier: string option) =
        match node with
        | SurfaceAstNode.EndBlock n when String.Equals(n.EndKeyword, keyword, StringComparison.OrdinalIgnoreCase) ->
            match identifier, n.EndId with
            | Some openerId, Some endId -> String.Equals(openerId, endId, StringComparison.Ordinal)
            | Some _, None -> true
            | None, Some _ -> false
            | None, None -> true
        | _ -> members node |> Array.exists (fun child -> hasClosingEndBlock child keyword identifier)

    let rec descendants (node: SurfaceAstNode) =
        seq {
            yield node
            for child in members node do
                yield! descendants child
        }
