namespace AIGuiders.Platform.Modeling.Language.Parse.Lexing

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Core

/// Token cursor over lexed L(Sigma) input.
type TokenReader(tokens: IReadOnlyList<Token>, ?sourceText: string) =
    let sourceText = sourceText
    let mutable index = 0
    let blockCloseStyles = Stack<BlockCloseStyle>()


    member _.Current = tokens.[index]

    member _.RawKind = tokens.[index].Kind

    member _.IsOnNewline() = tokens.[index].Kind = TokenKind.Newline

    member private _.IsTrivia kind =
        kind = TokenKind.Newline || kind = TokenKind.LineComment || kind = TokenKind.DocComment || kind = TokenKind.BlockComment

    member this.SkipNewlines() =
        while this.IsTrivia tokens.[index].Kind do
            index <- index + 1

    member this.Advance() = index <- index + 1

    member this.IsEof =
        this.SkipNewlines()
        tokens.[index].Kind = TokenKind.Eof

    /// End check for the surface tree: skips line breaks only, so comment-only lines still reach the line reader.
    member this.IsEofKeepingTrivia =
        this.SkipNewlinesOnly()
        tokens.[index].Kind = TokenKind.Eof

    member _.SkipNewlinesOnly() =
        while tokens.[index].Kind = TokenKind.Newline do
            index <- index + 1

    member this.IsAt kind =
        this.SkipNewlines()
        tokens.[index].Kind = kind

    member this.Expect kind =
        this.SkipNewlines()
        if tokens.[index].Kind <> kind then
            raise (this.Unexpected(string kind))
        index <- index + 1

    member this.TryKeyword keyword =
        this.SkipNewlines()
        if tokens.[index].Kind <> TokenKind.Ident then false
        elif not (String.Equals(tokens.[index].Value, keyword, StringComparison.OrdinalIgnoreCase)) then false
        else
            index <- index + 1
            true

    member this.TryKeywordSameLine keyword =
        match tokens.[index].Kind with
        | TokenKind.Newline | TokenKind.Eof -> false
        | TokenKind.Ident when String.Equals(tokens.[index].Value, keyword, StringComparison.OrdinalIgnoreCase) ->
            index <- index + 1
            true
        | _ -> false

    member this.ExpectKeyword keyword =
        if not (this.TryKeyword keyword) then
            raise (this.Unexpected keyword)

    member this.ReadIdent() =
        this.SkipNewlines()
        if tokens.[index].Kind <> TokenKind.Ident then
            raise (this.Unexpected "identifier")
        let value = tokens.[index].Value
        index <- index + 1
        value

    member this.ReadIdentSameLine() =
        if tokens.[index].Kind <> TokenKind.Ident then
            raise (this.Unexpected "identifier on the same line")
        let value = tokens.[index].Value
        index <- index + 1
        value

    member this.ReadDomainLiteral(literalKind: string) =
        this.SkipNewlines()
        match tokens.[index].Kind with
        | TokenKind.DomainLiteral k when String.Equals(k, literalKind, StringComparison.OrdinalIgnoreCase) ->
            let value = tokens.[index].Value
            index <- index + 1
            value
        | _ -> raise (this.Unexpected $"{literalKind} literal")

    member _.PushBlockClose style = blockCloseStyles.Push style

    member _.PopBlockClose() =
        if blockCloseStyles.Count > 0 then blockCloseStyles.Pop() |> ignore

    member _.PeekBlockClose() =
        if blockCloseStyles.Count > 0 then blockCloseStyles.Peek() else BlockCloseStyle.EndKeyword

    member _.SavePosition() = index

    member _.RestorePosition position = index <- position

    member this.Unexpected(?expected: string) =
        let token = tokens.[index]
        let message =
            match expected with
            | Some e -> $"Expected {e}, got '{token.Value}' ({token.Kind}) at position {token.Start}."
            | None -> $"Unexpected token '{token.Value}' ({token.Kind}) at position {token.Start}."
        LanguageParseException(message, token.Start)

    member this.ReadString() =
        this.SkipNewlines()
        if tokens.[index].Kind <> TokenKind.String then
            raise (this.Unexpected "string")
        let value = tokens.[index].Value
        index <- index + 1
        value

    member this.CurrentKind =
        this.SkipNewlines()
        tokens.[index].Kind

    /// <summary>Char offset of the current token (post-newline skip) — for positioned diagnostics.</summary>
    member this.CurrentOffset =
        this.SkipNewlines()
        tokens.[index].Start

    member this.CurrentTableRow() =
        this.SkipNewlines()
        tokens.[index].Value

    member this.ReadPropertyKey(?allowQuoted: bool) =
        let allowQuoted = defaultArg allowQuoted false
        this.SkipNewlines()
        if allowQuoted && tokens.[index].Kind = TokenKind.String then this.ReadString()
        else this.ReadDottedPropertyKey()

    /// <summary>Reads <c>filter.usage_date.range</c> style keys on one line.</summary>
    member this.ReadDottedPropertyKey() =
        let first = this.ReadIdent()
        let sb = System.Text.StringBuilder(first)

        while not (this.IsOnNewline()) && tokens.[index].Kind = TokenKind.Dot do
            this.Advance()

            if tokens.[index].Kind <> TokenKind.Ident then
                raise (this.Unexpected "identifier after '.' in property key")

            sb.Append('.') |> ignore
            sb.Append(this.ReadIdentSameLine()) |> ignore

        sb.ToString()

    member this.ReadScalarValue() =
        this.SkipNewlines()
        match tokens.[index].Kind with
        | TokenKind.String -> this.ReadString()
        | TokenKind.Ident ->
            let first = this.ReadIdent()
            let sb = System.Text.StringBuilder(first)

            while not (this.IsOnNewline()) && tokens.[index].Kind = TokenKind.Dot do
                this.Advance()

                if tokens.[index].Kind <> TokenKind.Ident then
                    raise (this.Unexpected "identifier after '.' in scalar value")

                sb.Append('.') |> ignore
                sb.Append(this.ReadIdentSameLine()) |> ignore

            sb.ToString()
        | TokenKind.DomainLiteral _ ->
            let value = tokens.[index].Value
            index <- index + 1
            value
        | _ -> raise (this.Unexpected "scalar value")

    member this.TryPeekIdent() =
        this.SkipNewlines()
        if tokens.[index].Kind <> TokenKind.Ident then None
        else Some tokens.[index].Value

    member this.ReadRawBlock() =
        this.SkipNewlines()
        if tokens.[index].Kind <> TokenKind.Raw then
            raise (this.Unexpected "[[ … ]] raw block")
        let value = tokens.[index].Value
        index <- index + 1
        value

    member private this.ReadDateBoundToken() =
        this.SkipNewlines()
        match tokens.[index].Kind with
        | TokenKind.DomainLiteral _ ->
            let value = tokens.[index].Value
            index <- index + 1
            value
        | TokenKind.Ident -> this.ReadIdent()
        | _ -> raise (this.Unexpected "range bound")

    member this.ReadDateDefaultValue() =
        let from = this.ReadDateBoundToken()
        if this.RawKind <> TokenKind.DotDot then from
        else
            index <- index + 1
            let toValue = this.ReadDateBoundToken()
            $"{from}..{toValue}"

    member private this.ReadListItem() =
        this.SkipNewlines()
        match tokens.[index].Kind with
        | TokenKind.Ident -> this.ReadIdent()
        | TokenKind.String -> this.ReadString()
        | TokenKind.DomainLiteral _ ->
            let value = tokens.[index].Value
            index <- index + 1
            value
        | _ -> raise (this.Unexpected "list item")

    member this.ReadCommaSeparatedValues() =
        let parts = ResizeArray<string>()
        parts.Add(this.ReadListItem())
        while this.CurrentKind = TokenKind.Comma do
            index <- index + 1
            parts.Add(this.ReadListItem())
        String.Join(", ", parts)

    member this.ReadCommaListInline() =
        let names = ResizeArray<string>()
        names.Add(this.ReadIdent())
        while this.CurrentKind = TokenKind.Comma do
            index <- index + 1
            names.Add(this.ReadIdent())
        names :> IReadOnlyList<_>

    member private this.FormatRestOfLine(parts: ResizeArray<string>) =
        let sb = System.Text.StringBuilder()
        let noSpaceBefore = Set [ ":"; "." ]
        for part in parts do
            if part = "," then
                sb.Append(',') |> ignore
            elif sb.Length = 0 then
                sb.Append(part) |> ignore
            elif sb.[sb.Length - 1] = ',' then
                sb.Append(' ').Append(part) |> ignore
            elif noSpaceBefore.Contains part then
                sb.Append(part) |> ignore
            elif sb.[sb.Length - 1] = ':' || sb.[sb.Length - 1] = '.' then
                sb.Append(part) |> ignore
            else
                sb.Append(' ').Append(part) |> ignore
        sb.ToString()

    member this.ReadRestOfLine() =
        let parts = ResizeArray<string>()
        let mutable continueReading = true
        while continueReading && index < tokens.Count && tokens.[index].Kind <> TokenKind.Newline do
            match tokens.[index].Kind with
            | TokenKind.Comma ->
                parts.Add(",")
                index <- index + 1
            | TokenKind.Colon ->
                parts.Add(":")
                index <- index + 1
            | TokenKind.Dot ->
                parts.Add(".")
                index <- index + 1
            | TokenKind.Ident | TokenKind.DomainLiteral _ | TokenKind.Raw | TokenKind.String ->
                parts.Add(tokens.[index].Value)
                index <- index + 1
            | _ -> continueReading <- false
        this.FormatRestOfLine(parts)

    member internal _.SourceText = sourceText

    member _.ModuleSource =
        match sourceText with
        | Some text -> text
        | None -> String.Empty

    member internal _.Tokens = tokens

    member internal _.TokenIndex = index

    member internal _.SetTokenIndex value = index <- value

    /// Independent cursor over the same token stream (for lookahead scans).
    member this.Fork() =
        let sibling = TokenReader(tokens, ?sourceText = sourceText)
        sibling.SetTokenIndex index
        sibling

    member internal _.EndOffset(tokenIndex: int) =
        let token = tokens.[tokenIndex]
        token.Start + token.Length