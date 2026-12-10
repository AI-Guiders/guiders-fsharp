namespace AIGuiders.Platform.Modeling.Language.Parse.Formatting

open System
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Classifies one physical line from already-lexed tokens under <see cref="LanguageAlphabet"/> Sigma.
module BlockSurfaceLineClassifier =

    type LineKind =
        | Blank
        | End of kind: string * id: string option
        | ModuleHeader of kind: string * id: string
        | BlockOpener of endKind: string * endId: string option
        | BraceOpen
        | BraceClose
        | Content

    let private isSignificant kind =
        kind <> TokenKind.Newline
        && kind <> TokenKind.Eof
        && kind <> TokenKind.LineComment
        && kind <> TokenKind.DocComment
        && kind <> TokenKind.BlockComment

    let private significantTokens (tokens: Token list) =
        tokens |> List.filter (fun t -> isSignificant t.Kind)

    let private tryReadOptionalId (tokens: Token list) =
        match tokens with
        | { Kind = TokenKind.Ident; Value = id } :: _ -> Some id
        | _ -> None

    let private hasEquals (tokens: Token list) =
        tokens |> List.exists (fun t -> t.Kind = TokenKind.Eq)

    let private eqCI a b =
        String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let private tryMatchCompositeHeader (alphabet: LanguageAlphabet) (tokens: Token list) : string option =
        alphabet.CompositeBlockHeaders
        |> List.tryPick (fun (words, targetKind) ->
            if words.Length > 0 && tokens.Length >= words.Length then
                let prefix = tokens |> List.take words.Length
                let matches =
                    List.forall2
                        (fun (tok: Token) (expected: string) ->
                            tok.Kind = TokenKind.Ident && eqCI tok.Value expected)
                        prefix
                        (Array.toList words)
                if matches then Some targetKind else None
            else
                None)

    let private tryMatchUnitAlias (alphabet: LanguageAlphabet) (tokens: Token list) : (string * string) option =
        match tokens with
        | { Kind = TokenKind.Ident; Value = kw } :: { Kind = TokenKind.Ident; Value = sub } :: { Kind = TokenKind.Ident; Value = id } :: _ ->
            alphabet.UnitHeaderAliases
            |> List.tryPick (fun (aKw, aSub, targetKind) ->
                if eqCI kw aKw && eqCI sub aSub then Some(targetKind, id) else None)
        | _ -> None

    /// Classify a line from tokens between newlines using <paramref name="alphabet"/> Sigma,
    /// returning `(LineKind, headerRuleBodyless)`.
    let classifyLineTokensDetailed (alphabet: LanguageAlphabet) (tokens: Token list) : LineKind * bool =
        let sigTokens = significantTokens tokens

        if sigTokens.IsEmpty then
            Blank, false
        else
            let normTokens =
                match sigTokens with
                | { Kind = TokenKind.Ident; Value = g } :: ({ Kind = TokenKind.Ident; Value = f } :: _ as rest)
                    when eqCI g "global" && eqCI f "from" -> rest
                | other -> other

            match normTokens with
            | [ { Kind = TokenKind.LBrace } ] -> BraceOpen, false
            | { Kind = TokenKind.RBrace } :: _ -> BraceClose, false
            | { Kind = TokenKind.Ident; Value = kw } :: { Kind = TokenKind.Ident; Value = kind } :: rest
                when eqCI kw "end" ->
                End(kind, tryReadOptionalId rest), false
            | { Kind = TokenKind.Ident; Value = kw } :: { Kind = TokenKind.Ident; Value = kind } :: { Kind = TokenKind.Ident; Value = id } :: _
                when eqCI kw "module" ->
                ModuleHeader(kind, id), false
            | _ ->
                match HeaderRule.tryMatchAll alphabet.HeaderRules normTokens with
                | Some(HeaderMatchResult.MatchedModule(kind, id)) ->
                    ModuleHeader(kind, id), false
                | Some(HeaderMatchResult.MatchedBlock(kind, idOpt, bodyless)) ->
                    BlockOpener(kind, idOpt), bodyless
                | None ->
                    match tryMatchUnitAlias alphabet normTokens with
                    | Some(targetKind, id) -> ModuleHeader(targetKind, id), false
                    | None ->
                        match tryMatchCompositeHeader alphabet normTokens with
                        | Some targetKind -> BlockOpener(targetKind, None), false
                        | None ->
                            match normTokens with
                            | { Kind = TokenKind.Ident; Value = f } :: rest
                                when alphabet.SupportsFromImportBlock
                                     && eqCI f "from"
                                     && rest |> List.exists (fun t -> t.Kind = TokenKind.Ident && eqCI t.Value "import") ->
                                let importIdx =
                                    rest |> List.findIndex (fun t -> t.Kind = TokenKind.Ident && eqCI t.Value "import")
                                let nsTokens = rest |> List.take importIdx
                                let afterImport = rest |> List.skip (importIdx + 1)
                                let nsName = nsTokens |> List.map (fun t -> t.Value) |> String.concat ""
                                match afterImport with
                                | []
                                | [ { Kind = TokenKind.LBrace } ] -> BlockOpener("import", Some nsName), false
                                | _ -> Content, false
                            | { Kind = TokenKind.Ident; Value = kw } :: { Kind = TokenKind.Ident; Value = id } :: _
                                when LanguageAlphabet.isNamedBlockKeyword alphabet kw && not (eqCI id "as") ->
                                BlockOpener(kw, Some id), false
                            | _ when hasEquals normTokens -> Content, false
                            | { Kind = TokenKind.Ident; Value = kw } :: { Kind = TokenKind.Colon } :: { Kind = TokenKind.Ident; Value = w } :: rest
                                when alphabet.ColonWeightedBlockKeywords.Contains(kw.ToLowerInvariant())
                                     && (Int32.TryParse w |> fst)
                                     && (match rest with [] | [ { Kind = TokenKind.LBrace } ] -> true | _ -> false) ->
                                BlockOpener(kw, None), false
                            | _ :: { Kind = TokenKind.Colon } :: _ -> Content, false
                            | { Kind = TokenKind.Ident; Value = kw } :: _
                                when LanguageAlphabet.isAnonymousBlockKeyword alphabet kw ->
                                BlockOpener(kw, None), false
                            | _ -> Content, false

    /// Classify a line from tokens between newlines using <paramref name="alphabet"/> Sigma.
    let classifyLineTokens (alphabet: LanguageAlphabet) (tokens: Token list) : LineKind =
        fst (classifyLineTokensDetailed alphabet tokens)

    let classifyTrimmedLine (alphabet: LanguageAlphabet) (trimmed: string) : LineKind =
        if String.IsNullOrWhiteSpace trimmed then
            Blank
        elif trimmed = "{" then
            BraceOpen
        elif trimmed = "}" || trimmed.StartsWith("}", StringComparison.Ordinal) then
            BraceClose
        else
            let tokens =
                Lexer.tokenize alphabet trimmed
                |> Seq.filter (fun t -> isSignificant t.Kind)
                |> Seq.toList

            classifyLineTokens alphabet tokens
