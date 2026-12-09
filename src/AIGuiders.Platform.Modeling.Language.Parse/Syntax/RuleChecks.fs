namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>One language rule violation found on the surface tree.</summary>
type RuleFinding =
    { Rule: LanguageRule
      Message: string
      Span: TextSpan }

    member this.Descriptor = LanguageRules.descriptor this.Rule
    member this.Code = this.Descriptor.Code
    member this.Severity = this.Descriptor.Severity
    member this.ToException() = this.Descriptor.CreateException(this.Message, Some this.Span.Start)

/// <summary>Language rules evaluated in one document-order pass over the surface tree.</summary>
module RuleChecks =

    type private BlockFrame =
        { Keyword: string
          Identifier: string option
          Span: TextSpan }

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let private moduleParticipatesInBlockBalance (node: SurfaceAstNode) (directive: ModuleDirective) =
        SurfaceAst.members node
        |> Array.exists (function
            | SurfaceAstNode.EndBlock n -> eqCI n.EndKeyword directive.Kind
            | _ -> false)

    let private blockFrame (opener: BlockOpener) (span: TextSpan) : BlockFrame =
        match opener with
        | BlockOpener.Named(keyword, identifier) ->
            { Keyword = keyword; Identifier = Some identifier; Span = span }
        | BlockOpener.Anonymous keyword ->
            { Keyword = keyword; Identifier = None; Span = span }

    let private participatesInBlockBalance (alphabet: LanguageAlphabet) (node: SurfaceAstNode) =
        match node with
        | SurfaceAstNode.BlockDeclaration n ->
            let hasBraceOnHeader =
                n.Tokens |> Array.exists (fun t -> t.LexKind = TokenKind.LBrace)

            if hasBraceOnHeader || n.Bodyless then
                false
            else
                match n.Opener with
                | BlockOpener.Named(kw, id) when LanguageAlphabet.isHeaderOnlyModuleKeyword alphabet kw ->
                    SurfaceAst.hasClosingEndBlock node kw (Some id)
                | _ -> true
        | _ -> true

    /// <summary>Zero-based line and character for a source offset.</summary>
    let positionOf (text: string) (offset: int) : int * int =
        let limit = min (max offset 0) text.Length
        let mutable line = 0
        let mutable lineStart = 0

        for i in 0 .. limit - 1 do
            if text.[i] = '\n' then
                line <- line + 1
                lineStart <- i + 1

        line, limit - lineStart

    let findings (rawAlphabet: LanguageAlphabet) (root: SurfaceAstNode) : RuleFinding list =
        let alphabet = LanguageAlphabet.normalize rawAlphabet
        let violations = ResizeArray<RuleFinding>()
        let blockStack = Stack<BlockFrame>()

        let signal (rule: LanguageRule) (message: string) (span: TextSpan) =
            violations.Add { Rule = rule; Message = message; Span = span }

        let rec walk (node: SurfaceAstNode) =
            match node with
            | SurfaceAstNode.ModuleDeclaration n ->
                if moduleParticipatesInBlockBalance node n.Directive then
                    blockStack.Push { Keyword = n.Directive.Kind; Identifier = Some n.Directive.Identifier; Span = n.Span }
                let mutable seenCode = false

                for child in SurfaceAst.members node do
                    match child with
                    | SurfaceAstNode.ImportDeclaration import when seenCode ->
                        signal LanguageRule.ImportAfterCode $"'{import.Keyword}' belongs in the module header, before code sections." import.Span
                    | SurfaceAstNode.BlockDeclaration b when eqCI b.Opener.Keyword "import" ->
                        if seenCode then
                            signal LanguageRule.ImportAfterCode "'import' belongs in the module header, before code sections." b.Span
                    | SurfaceAstNode.ImportDeclaration _
                    | SurfaceAstNode.ClauseDeclaration { Kind = ClauseKind.NamespaceClause _ }
                    | SurfaceAstNode.BlankLine _ -> ()
                    | _ when SurfaceAst.isTrivia child -> ()
                    | _ -> seenCode <- true

                    walk child
            | SurfaceAstNode.BlockDeclaration n ->
                if participatesInBlockBalance alphabet node then
                    blockStack.Push(blockFrame n.Opener n.Span)

                for child in SurfaceAst.members node do
                    walk child
            | SurfaceAstNode.EndBlock n when n.EndKeyword = "}" ->
                ()
            | SurfaceAstNode.EndBlock n ->
                if blockStack.Count = 0 then
                    signal LanguageRule.ExtraEndBlock "unexpected end block" n.Span
                else
                    let frame = blockStack.Pop()

                    if not (eqCI frame.Keyword n.EndKeyword) then
                        signal
                            LanguageRule.MismatchedEndKeyword
                            $"end {n.EndKeyword} does not match opener {frame.Keyword}"
                            n.Span

                    match frame.Identifier, n.EndId with
                    | Some openerId, Some endId when not (String.Equals(openerId, endId, StringComparison.Ordinal)) ->
                        signal LanguageRule.MismatchedEndIdentifier $"end block identifier '{endId}' does not match opener '{openerId}'" n.Span
                    | _ -> ()
            | _ ->
                for child in SurfaceAst.members node do
                    walk child

        walk root

        if blockStack.Count > 0 then
            let frame = blockStack.Peek()
            signal LanguageRule.UnclosedBlock $"unclosed block '{frame.Keyword}'" frame.Span

        List.ofSeq violations

    let toDiagnostic (text: string) (finding: RuleFinding) : LanguageDiagnostic =
        let line, character = positionOf text finding.Span.Start
        let endLine, endCharacter = positionOf text finding.Span.End

        LanguageDiagnostic.create line character endLine endCharacter finding.Message finding.Severity
        |> LanguageDiagnostic.withCode finding.Code

    let fromException (ex: LanguageParseException) : RuleFinding =
        let start = if ex.SourceOffset.HasValue then ex.SourceOffset.Value else 0
        { Rule = ex.Rule
          Message = ex.Message
          Span = TextSpan.Create start (start + 1) }
