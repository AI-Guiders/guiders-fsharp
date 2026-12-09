namespace AIGuiders.Platform.Modeling.Language.Parse.Lexing

open System
open System.Collections.Generic
open System.Text
open AIGuiders.Platform.Modeling.Language.Parse.Core

/// Character scanner parameterized by <see cref="LanguageAlphabet"/> Sigma — keywords recognized by parser, not lexer.
module Lexer =

    let private isIdentStart (c: char) =
        Char.IsLetter c || c = '_' || Char.IsDigit c

    let private isIdentPart (c: char) = Char.IsLetterOrDigit c || c = '_'

    let private skipToEndOfLine (text: string) (i: byref<int>) =
        while i < text.Length && text.[i] <> '\r' && text.[i] <> '\n' do
            i <- i + 1

    let private tryReadLineComment (text: string) (i: byref<int>) atLineStart =
        if not atLineStart || i + 1 >= text.Length || text.[i + 1] <> '/' then None
        else
            let start = i
            let isDoc =
                i + 2 < text.Length
                && text.[i + 2] = '/'
                && (i + 3 >= text.Length || text.[i + 3] <> '/')
            i <- i + 2
            skipToEndOfLine text &i
            let kind = if isDoc then TokenKind.DocComment else TokenKind.LineComment
            let rawSlice = text.[start..i - 1]
            let value =
                if isDoc then
                    let afterSlashes = if rawSlice.Length >= 3 then rawSlice.[3..] else ""
                    if afterSlashes.Length > 0 && afterSlashes.[0] = ' ' then afterSlashes.[1..] else afterSlashes
                else
                    rawSlice
            Some { Kind = kind; Value = value; Start = start; Length = i - start }

    let private tryReadBlockComment (text: string) (i: byref<int>) (atLineStart: byref<bool>) =
        if i + 1 >= text.Length || text.[i + 1] <> '*' then None
        else
            let start = i
            i <- i + 2
            let mutable closed = false
            while i < text.Length && not closed do
                if text.[i] = '\r' || text.[i] = '\n' then
                    if text.[i] = '\r' then i <- i + 1
                    if i < text.Length && text.[i] = '\n' then i <- i + 1
                    atLineStart <- true
                elif text.[i] = '*' && i + 1 < text.Length && text.[i + 1] = '/' then
                    i <- i + 2
                    if i < text.Length && text.[i] <> '\r' && text.[i] <> '\n' then
                        atLineStart <- false
                    closed <- true
                else
                    i <- i + 1
            if closed then
                Some { Kind = TokenKind.BlockComment; Value = text.[start..i - 1]; Start = start; Length = i - start }
            else
                raise (LanguageUnclosedTokenException("Unterminated block comment (/* … */).", start))

    let private readString (text: string) (i: byref<int>) start =
        i <- i + 1
        let sb = StringBuilder()
        while i < text.Length && text.[i] <> '"' do
            if text.[i] = '\\' && i + 1 < text.Length then
                i <- i + 1
                sb.Append(if text.[i] = 'n' then '\n' else text.[i]) |> ignore
                i <- i + 1
            else
                sb.Append(text.[i]) |> ignore
                i <- i + 1
        if i >= text.Length then
            raise (LanguageUnclosedTokenException("Unterminated string literal.", start))
        i <- i + 1
        { Kind = TokenKind.String; Value = sb.ToString(); Start = start; Length = i - start }

    let private readMultilineString (text: string) (i: byref<int>) start =
        i <- i + 3
        let sb = StringBuilder()
        let mutable finished = false
        let mutable token = Unchecked.defaultof<Token>

        while i < text.Length && not finished do
            if i + 2 < text.Length && text.[i] = '"' && text.[i + 1] = '"' && text.[i + 2] = '"' then
                i <- i + 3
                token <-
                    { Kind = TokenKind.String
                      Value = sb.ToString()
                      Start = start
                      Length = i - start }
                finished <- true
            elif text.[i] = '\r' then
                sb.Append('\n') |> ignore
                i <- i + 1
                if i < text.Length && text.[i] = '\n' then i <- i + 1
            else
                sb.Append(text.[i]) |> ignore
                i <- i + 1

        if finished then token
        else raise (LanguageUnclosedTokenException("Unterminated multiline string literal (\"\"\").", start))

    let private readFencedBlock (text: string) (i: byref<int>) start =
        let mutable lineStart = start
        while lineStart > 0 && text.[lineStart - 1] <> '\n' && text.[lineStart - 1] <> '\r' do
            lineStart <- lineStart - 1
        let baseIndent = start - lineStart

        let mutable fenceLen = 0
        while i + fenceLen < text.Length && text.[i + fenceLen] = '`' do
            fenceLen <- fenceLen + 1
        let fence = System.String('`', fenceLen)
        i <- i + fenceLen
        let sb = StringBuilder(fence)
        let mutable finished = false
        let mutable token = Unchecked.defaultof<Token>
        let mutable atNewline = false
        let mutable skippedIndent = 0

        while i < text.Length && not finished do
            if i + fenceLen <= text.Length
               && String.CompareOrdinal(text, i, fence, 0, fenceLen) = 0
               && (i + fenceLen = text.Length || text.[i + fenceLen] <> '`') then
                sb.Append(fence) |> ignore
                i <- i + fenceLen
                token <-
                    { Kind = TokenKind.Raw
                      Value = sb.ToString()
                      Start = start
                      Length = i - start }
                finished <- true
            elif text.[i] = '\r' then
                sb.Append('\n') |> ignore
                i <- i + 1
                if i < text.Length && text.[i] = '\n' then i <- i + 1
                atNewline <- true
                skippedIndent <- 0
            elif text.[i] = '\n' then
                sb.Append('\n') |> ignore
                i <- i + 1
                atNewline <- true
                skippedIndent <- 0
            elif atNewline && skippedIndent < baseIndent && (text.[i] = ' ' || text.[i] = '\t') then
                skippedIndent <- skippedIndent + 1
                i <- i + 1
            else
                atNewline <- false
                sb.Append(text.[i]) |> ignore
                i <- i + 1

        if finished then token
        else raise (LanguageUnclosedTokenException($"Unterminated fenced block ({fence}).", start))

    let private readComposedOperator (text: string) (i: byref<int>) (start: int) (initialAtom: OperatorAtom) : Token =
        let mutable current = Operator.Atom initialAtom
        let mutable len = 1
        i <- i + 1
        let mutable composing = true

        while composing && i < text.Length do
            match OperatorAtom.tryOfChar text.[i] with
            | Some nextAtom ->
                match Operator.tryCompose current nextAtom with
                | Some composed ->
                    current <- composed
                    len <- len + 1
                    i <- i + 1
                | None ->
                    composing <- false
            | None ->
                composing <- false

        match Operator.tryToTokenKind current with
        | Some kind ->
            { Kind = kind
              Value = Operator.format current
              Start = start
              Length = len }
        | None when Operator.isMinusChain current ->
            raise (
                LanguageUnexpectedTokenException(
                    $"Invalid '-' at position {start}. Use -+> for flow links or a registered prefix literal.",
                    start
                ))
        | None ->
            raise (LanguageUnexpectedTokenException($"Unexpected operator '{Operator.format current}' at position {start}.", start))

    let private tryMatchPrefixLiteral (alphabet: LanguageAlphabet) (text: string) (start: int) : LiteralScanResult option =
        let ch = text.[start]
        alphabet.PrefixLiterals
        |> List.tryPick (fun clf ->
            if clf.TriggerChars.IsEmpty || clf.TriggerChars.Contains ch then
                clf.TryScan text start
            else
                None)

    let private tryMatchIdentLiteral (alphabet: LanguageAlphabet) (text: string) (start: int) (afterIdent: int) (value: string) : LiteralScanResult option =
        alphabet.IdentLiterals
        |> List.tryPick (fun clf -> clf.TryExtendIdent text start afterIdent value)

    let splitDotSegments (raw: string) : string[] =
        if String.IsNullOrWhiteSpace raw then
            [||]
        else
            raw.Trim().Split('.', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)

    let splitTableRowCells (rawRow: string) : string[] =
        rawRow.Split('|', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)

    let splitCommaValues (rawCell: string) : string[] =
        if String.IsNullOrWhiteSpace rawCell || rawCell = "-" then
            [||]
        else
            rawCell.Split(',', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)

    /// Substitute `@text(<key>)` placeholders in a doc-comment string using a text resolver.
    let substituteTextPlaceholders (tryResolveText: string -> string option) (input: string) : string =
        if String.IsNullOrWhiteSpace input || not (input.Contains("@text(", StringComparison.OrdinalIgnoreCase)) then
            input
        else
            let sb = StringBuilder()
            let mutable i = 0
            while i < input.Length do
                if i + 6 < input.Length && String.Compare(input, i, "@text(", 0, 6, StringComparison.OrdinalIgnoreCase) = 0 then
                    let keyStart = i + 6
                    let mutable closeIdx = keyStart
                    while closeIdx < input.Length && input.[closeIdx] <> ')' && input.[closeIdx] <> '\n' && input.[closeIdx] <> '\r' do
                        closeIdx <- closeIdx + 1
                    if closeIdx < input.Length && input.[closeIdx] = ')' then
                        let key = input.[keyStart .. closeIdx - 1].Trim()
                        match tryResolveText key with
                        | Some resolved -> sb.Append(resolved) |> ignore
                        | None -> sb.Append(input.[i .. closeIdx]) |> ignore
                        i <- closeIdx + 1
                    else
                        sb.Append(input.[i]) |> ignore
                        i <- i + 1
                else
                    sb.Append(input.[i]) |> ignore
                    i <- i + 1
            sb.ToString()

    let tokenize (alphabet: LanguageAlphabet) (input: string) : IReadOnlyList<Token> =
        let text = if isNull input then "" else input
        let tokens = ResizeArray<Token>()
        let mutable i = 0
        let mutable atLineStart = true
        while i < text.Length do
            if Char.IsWhiteSpace text.[i] then
                if text.[i] = '\r' || text.[i] = '\n' then
                    tokens.Add({ Kind = TokenKind.Newline; Value = "\n"; Start = i; Length = 0 })
                    i <- i + 1
                    if i < text.Length && text.[i] = '\n' && text.[i - 1] = '\r' then i <- i + 1
                    atLineStart <- true
                else
                    i <- i + 1
            elif text.[i] = '/' then
                let mutable ii = i
                let mutable als = atLineStart
                match tryReadBlockComment text &ii &als with
                | Some comment ->
                    tokens.Add comment
                    i <- ii
                    atLineStart <- als
                | None ->
                    match tryReadLineComment text &ii atLineStart with
                    | Some comment ->
                        tokens.Add comment
                        i <- ii
                    | None ->
                        tokens.Add(readComposedOperator text &i i OperatorAtom.Slash)
                        atLineStart <- false
            else
                let start = i
                match tryMatchPrefixLiteral alphabet text start with
                | Some(LiteralScanResult.Matched(kind, value, nextIdx)) ->
                    tokens.Add({ Kind = TokenKind.DomainLiteral kind; Value = value; Start = start; Length = nextIdx - start })
                    i <- nextIdx
                    atLineStart <- false
                | Some(LiteralScanResult.Error(msg, offset)) ->
                    raise (LanguageUnexpectedTokenException(msg, offset))
                | None ->
                    match text.[i] with
                    | '[' when i + 1 < text.Length && text.[i + 1] = '[' ->
                        let mutable j = i + 2
                        let mutable foundEnd = false
                        while j < text.Length && not foundEnd do
                            if text.[j] = ']' && j + 1 < text.Length && text.[j + 1] = ']' then
                                j <- j + 2
                                foundEnd <- true
                            else
                                j <- j + 1
                        if not foundEnd then raise (LanguageUnclosedTokenException("Unterminated [[ raw block.", start))
                        tokens.Add({ Kind = TokenKind.Raw; Value = text.[start..j - 1].Trim(); Start = start; Length = j - start })
                        i <- j
                        atLineStart <- false
                    | '"' ->
                        let tok =
                            if i + 2 < text.Length && text.[i + 1] = '"' && text.[i + 2] = '"' then readMultilineString text &i start
                            else readString text &i start
                        tokens.Add tok
                        atLineStart <- false
                    | '`' when i + 2 < text.Length && text.[i + 1] = '`' && text.[i + 2] = '`' ->
                        tokens.Add(readFencedBlock text &i start)
                        atLineStart <- false
                    | c ->
                        match OperatorAtom.tryOfChar c with
                        | Some atom ->
                            tokens.Add(readComposedOperator text &i start atom)
                            atLineStart <- false
                        | None when isIdentStart c ->
                            i <- i + 1
                            while i < text.Length && isIdentPart text.[i] do i <- i + 1

                            let identVal = text.[start..i - 1]
                            match tryMatchIdentLiteral alphabet text start i identVal with
                            | Some(LiteralScanResult.Matched(kind, extVal, nextIdx)) ->
                                tokens.Add({ Kind = TokenKind.DomainLiteral kind; Value = extVal; Start = start; Length = nextIdx - start })
                                i <- nextIdx
                            | Some(LiteralScanResult.Error(msg, offset)) ->
                                raise (LanguageUnexpectedTokenException(msg, offset))
                            | None ->
                                tokens.Add({ Kind = TokenKind.Ident; Value = identVal; Start = start; Length = i - start })
                            atLineStart <- false
                        | None when c = '|' ->
                            let rowStart = i
                            while i < text.Length && text.[i] <> '\n' && text.[i] <> '\r' do
                                i <- i + 1
                            let rawRow = text.[rowStart..i - 1].Trim()
                            tokens.Add({ Kind = TokenKind.TableRow; Value = rawRow; Start = rowStart; Length = i - rowStart })
                            atLineStart <- false
                        | None ->
                            raise (LanguageUnexpectedTokenException($"Unexpected character '{c}' at position {i}.", i))
        tokens.Add({ Kind = TokenKind.Eof; Value = ""; Start = text.Length; Length = 0 })
        tokens :> IReadOnlyList<Token>

    let tokenizeDefault (text: string) : IReadOnlyList<Token> =
        tokenize (LanguageAlphabet.empty "default") text

    /// Tokenize only up to the end of the unit header (`module <kind> <id>` + contiguous `namespace`/`import`/`from` lines),
    /// never scanning the unit body.
    let tokenizeHeader (alphabet: LanguageAlphabet) (input: string) : Token list list =
        let text = if isNull input then "" else input
        let lines = ResizeArray<Token list>()
        let current = ResizeArray<Token>()
        let mutable i = 0
        let mutable atLineStart = true
        let mutable seenModule = false
        let mutable stop = false

        let eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        let isHeaderKw w = eqCI w "namespace" || eqCI w "import" || eqCI w "from"

        let flushLine () =
            if current.Count > 0 then
                let line = List.ofSeq current
                current.Clear()
                match line with
                | first :: _ when not seenModule ->
                    lines.Add line
                    if first.Kind = TokenKind.Ident && eqCI first.Value "module" then
                        seenModule <- true
                | first :: _ when first.Kind = TokenKind.Ident && isHeaderKw first.Value ->
                    lines.Add line
                | _ ->
                    stop <- true

        while i < text.Length && not stop do
            if Char.IsWhiteSpace text.[i] then
                if text.[i] = '\r' || text.[i] = '\n' then
                    flushLine ()
                    i <- i + 1
                    if i < text.Length && text.[i] = '\n' && text.[i - 1] = '\r' then i <- i + 1
                    atLineStart <- true
                else
                    i <- i + 1
            elif text.[i] = '/' then
                let mutable ii = i
                let mutable als = atLineStart
                match tryReadBlockComment text &ii &als with
                | Some _ ->
                    i <- ii
                    atLineStart <- als
                | None ->
                    match tryReadLineComment text &ii atLineStart with
                    | Some _ -> i <- ii
                    | None ->
                        current.Add(readComposedOperator text &i i OperatorAtom.Slash)
                        atLineStart <- false
            else
                let start = i
                match tryMatchPrefixLiteral alphabet text start with
                | Some(LiteralScanResult.Matched(kind, value, nextIdx)) ->
                    current.Add({ Kind = TokenKind.DomainLiteral kind; Value = value; Start = start; Length = nextIdx - start })
                    i <- nextIdx
                    atLineStart <- false
                | Some(LiteralScanResult.Error(msg, offset)) ->
                    raise (LanguageUnexpectedTokenException(msg, offset))
                | None ->
                    match text.[i] with
                    | '"' ->
                        let tok =
                            if i + 2 < text.Length && text.[i + 1] = '"' && text.[i + 2] = '"' then readMultilineString text &i start
                            else readString text &i start
                        current.Add tok
                        atLineStart <- false
                    | c ->
                        match OperatorAtom.tryOfChar c with
                        | Some atom ->
                            current.Add(readComposedOperator text &i start atom)
                            atLineStart <- false
                        | None when isIdentStart c ->
                            i <- i + 1
                            while i < text.Length && isIdentPart text.[i] do i <- i + 1
                            let identVal = text.[start..i - 1]
                            current.Add({ Kind = TokenKind.Ident; Value = identVal; Start = start; Length = i - start })
                            atLineStart <- false
                        | None ->
                            stop <- true

        if not stop then
            flushLine ()
        List.ofSeq lines

