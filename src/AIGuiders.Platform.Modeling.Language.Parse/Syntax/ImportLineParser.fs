namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module ImportLineParser =

    /// <summary>Module-header import line: `[global] import &lt;kind&gt; from &lt;namespace&gt; [= &lt;alias&gt;]` or `[global] from &lt;namespace&gt; import &lt;kind&gt; [= &lt;alias&gt;]`.</summary>
    let tryParseImportLine (alphabet: LanguageAlphabet) (tokens: Token list) =
        if not alphabet.SupportsImportStatements then
            None
        else
            let (|Kw|_|) (t: Token) =
                if t.Kind = TokenKind.Ident then CoreKeyword.tryParse alphabet t.Value else None

            let sigTokens =
                match SurfaceLineHelpers.significantTokens tokens with
                | { Kind = TokenKind.Ident; Value = g } :: rest
                    when String.Equals(g, "global", StringComparison.OrdinalIgnoreCase) -> rest
                | other -> other
            match sigTokens with
            | Kw CoreKeyword.From :: rest when
                rest |> List.exists (function Kw CoreKeyword.Import -> true | _ -> false) ->
                let importIdx =
                    rest
                    |> List.findIndex (function Kw CoreKeyword.Import -> true | _ -> false)
                let nsTokens = rest |> List.take importIdx
                let afterImport =
                    rest
                    |> List.skip (importIdx + 1)
                    |> List.filter (fun t -> t.Kind <> TokenKind.LBrace && t.Kind <> TokenKind.RBrace)
                let target =
                    nsTokens
                    |> List.filter (fun t -> t.Kind = TokenKind.String || t.Kind = TokenKind.Ident || t.Kind = TokenKind.Dot)
                    |> List.map (fun t -> t.Value)
                    |> String.concat ""
                match afterImport with
                | { Kind = TokenKind.Ident; Value = k } :: tail ->
                    let aliasName =
                        match tail with
                        | { Kind = TokenKind.Eq } :: { Kind = TokenKind.Ident; Value = a } :: _
                        | Kw CoreKeyword.As :: { Kind = TokenKind.Ident; Value = a } :: _ -> Some a
                        | _ -> None
                    Some("import", Some k, target, aliasName)
                | _ -> None
            | Kw CoreKeyword.Import :: rest ->
                let kindOpt =
                    match rest with
                    | Kw CoreKeyword.From :: _ -> None
                    | { Kind = TokenKind.Ident; Value = k } :: _ -> Some k
                    | _ -> None

                let afterFrom =
                    match rest |> List.tryFindIndex (function Kw CoreKeyword.From -> true | _ -> false) with
                    | Some i -> rest |> List.skip (i + 1)
                    | None -> rest

                let isAliasSplitToken (t: Token) =
                    t.Kind = TokenKind.Eq
                    || (match t with Kw CoreKeyword.As -> true | _ -> false)

                let targetTokens, aliasTokens =
                    match afterFrom |> List.tryFindIndex isAliasSplitToken with
                    | Some i -> afterFrom |> List.splitAt i
                    | None -> afterFrom, []

                let target =
                    targetTokens
                    |> List.filter (fun t -> t.Kind = TokenKind.String || t.Kind = TokenKind.Ident || t.Kind = TokenKind.Dot)
                    |> List.map (fun t -> t.Value)
                    |> String.concat ""

                let aliasName =
                    aliasTokens
                    |> List.tryPick (fun t ->
                        match t with
                        | Kw CoreKeyword.As -> None
                        | { Kind = TokenKind.Ident; Value = v } -> Some v
                        | _ -> None)

                Some("import", kindOpt, target, aliasName)
            | _ -> None
