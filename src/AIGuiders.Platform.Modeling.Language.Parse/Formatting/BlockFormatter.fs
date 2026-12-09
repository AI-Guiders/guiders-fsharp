namespace AIGuiders.Platform.Modeling.Language.Parse.Formatting

open System
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>AST-based formatter over <see cref="SurfaceAstNode"/> for any L(Sigma) dialect.</summary>
module BlockFormatter =

    let private pad (indentUnits: int) (unit: string) (content: string) =
        if indentUnits <= 0 || String.IsNullOrEmpty content then content
        else String.Concat(Array.create indentUnits unit) + content

    let formatTokens (tokens: SyntaxToken[]) : string =
        if tokens.Length = 0 then
            ""
        elif tokens.Length = 1 && tokens.[0].LexKind = TokenKind.Raw then
            tokens.[0].Value
        else
            let sb = System.Text.StringBuilder()
            for i in 0 .. tokens.Length - 1 do
                let cur = tokens.[i]
                if i > 0 then
                    let prev = tokens.[i - 1]
                    let noSpace =
                        prev.LexKind = TokenKind.Dot
                        || cur.LexKind = TokenKind.Dot
                        || prev.LexKind = TokenKind.DotDot
                        || cur.LexKind = TokenKind.DotDot
                        || prev.LexKind = TokenKind.At
                        || prev.LexKind = TokenKind.Bang
                        || prev.LexKind = TokenKind.LParen
                        || cur.LexKind = TokenKind.RParen
                        || cur.LexKind = TokenKind.Comma
                        || (cur.LexKind = TokenKind.LParen && prev.LexKind = TokenKind.Ident && prev.Keyword.IsNone)
                        || (prev.LexKind = TokenKind.Colon && cur.LexKind = TokenKind.Ident && i >= 2 && tokens.[i - 2].LexKind = TokenKind.Ident)
                        || (cur.LexKind = TokenKind.Colon && prev.LexKind = TokenKind.Ident && i + 1 < tokens.Length && (Int32.TryParse(tokens.[i + 1].Text) |> fst))
                    if not noSpace then
                        sb.Append(' ') |> ignore
                sb.Append(cur.Text) |> ignore
            sb.ToString()

    let private trailingBlankCount (output: ResizeArray<string>) =
        let mutable count = 0
        let mutable i = output.Count - 1
        while i >= 0 && output.[i].Length = 0 do
            count <- count + 1
            i <- i - 1
        count

    let private dropTrailingBlanks (output: ResizeArray<string>) =
        while output.Count > 0 && output.[output.Count - 1].Length = 0 do
            output.RemoveAt(output.Count - 1)

    let private ensureTrailingBlank (output: ResizeArray<string>) =
        if output.Count > 0 && output.[output.Count - 1].Length > 0 then
            output.Add("")

    let formatNode (root: SurfaceAstNode) (options: FormatOptions) : string =
        let unit = FormatOptions.indentUnit options
        let indentEnabled = options.IndentBlockBody
        let maxBlanks = max 0 options.MaxConsecutiveBlankLines
        let output = ResizeArray<string>()

        let emitLine (depth: int) (tokens: SyntaxToken[]) =
            let text = formatTokens tokens
            let trimmed = if options.TrimTrailingWhitespace then text.TrimEnd() else text
            let effectiveDepth = if indentEnabled then depth else 0
            output.Add(pad effectiveDepth unit trimmed)

        let emitBlank () =
            if output.Count > 0 && trailingBlankCount output < maxBlanks then
                output.Add("")

        let rec renderChildren (depth: int) (children: SurfaceAstNode[]) =
            let mutable prevWasClosedBlock = false
            for idx in 0 .. children.Length - 1 do
                let child = children.[idx]
                match child with
                | SurfaceAstNode.BlankLine _ ->
                    emitBlank ()
                | SurfaceAstNode.EndBlock endNode ->
                    if options.PreserveBlankLineBeforeEnd then
                        if idx > 0 then
                            match children.[idx - 1] with
                            | SurfaceAstNode.BlankLine _
                            | SurfaceAstNode.BlockDeclaration _
                            | SurfaceAstNode.ModuleDeclaration _ -> ()
                            | _ -> ensureTrailingBlank output
                    else
                        dropTrailingBlanks output
                    emitLine (max 0 (depth - 1)) endNode.Tokens
                    prevWasClosedBlock <- false
                | SurfaceAstNode.ModuleDeclaration m ->
                    if options.BlankLineBetweenBlocks && prevWasClosedBlock then
                        ensureTrailingBlank output
                    emitLine depth m.Tokens
                    renderChildren (depth + 1) m.Members
                    prevWasClosedBlock <- true
                | SurfaceAstNode.BlockDeclaration b ->
                    if options.BlankLineBetweenBlocks && prevWasClosedBlock then
                        ensureTrailingBlank output
                    emitLine depth b.Tokens
                    renderChildren (depth + 1) b.Members
                    let hasClosingEnd =
                        b.Members |> Array.exists SurfaceAst.isEndBlock
                    prevWasClosedBlock <- hasClosingEnd
                | other ->
                    if options.BlankLineBetweenBlocks && prevWasClosedBlock then
                        ensureTrailingBlank output
                    emitLine depth (SurfaceAst.tokens other)
                    prevWasClosedBlock <- false

        match root with
        | SurfaceAstNode.CompilationUnit cu ->
            renderChildren 0 cu.Members
        | other ->
            renderChildren 0 [| other |]

        dropTrailingBlanks output
        let nl = FormatOptions.newLine options
        String.Join(nl, output)

    let format (alphabet: LanguageAlphabet) (text: string) (options: FormatOptions) : string =
        let tree = SurfaceSyntax.parse alphabet text
        let formatted = formatNode tree.Root options
        let nl = FormatOptions.newLine options
        if String.IsNullOrEmpty formatted then
            ""
        elif options.InsertFinalNewline && not (formatted.EndsWith(nl, StringComparison.Ordinal)) then
            formatted + nl
        else
            formatted
