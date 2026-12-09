namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module SyntaxTree =

    let parse (alphabet: LanguageAlphabet) (text: string) : ParseTree =
        SurfaceSyntax.parse alphabet text

    let parseWithGrammars (grammars: LineGrammarDescriptor list) (alphabet: LanguageAlphabet) (text: string) : ParseTree =
        SurfaceSyntax.parseWithGrammars grammars alphabet text

    let classifiedSpans (tree: ParseTree) : IReadOnlyList<LanguageSyntaxSpan> =
        tree.Tokens
        |> Array.choose (fun token ->
            match token.LexKind with
            | TokenKind.Newline | TokenKind.Eof -> None
            | _ ->
                Some
                    { Start = token.Span.Start
                      Length = token.Span.Length
                      Kind = token.Kind })
        |> fun spans -> spans :> IReadOnlyList<_>

    let findNodeAt (tree: ParseTree) (offset: int) : SurfaceAstNode option =
        let rec walk (node: SurfaceAstNode) =
            if not ((SurfaceAst.span node).Contains offset) then
                None
            else
                let mutable deepest = node
                for child in SurfaceAst.members node do
                    match walk child with
                    | Some deeper when (SurfaceAst.span deeper).Contains offset -> deepest <- deeper
                    | _ -> ()
                Some deepest
        walk tree.Root
