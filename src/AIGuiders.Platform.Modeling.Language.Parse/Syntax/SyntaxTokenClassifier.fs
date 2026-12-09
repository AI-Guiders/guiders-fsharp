namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module SyntaxTokenClassifier =

    let private isTrivia kind =
        kind = TokenKind.Newline
        || kind = TokenKind.Eof
        || kind = TokenKind.LineComment
        || kind = TokenKind.DocComment
        || kind = TokenKind.BlockComment

    let private prevNonTrivia (tokens: Token[]) index =
        let mutable i = index - 1
        while i >= 0 && isTrivia tokens.[i].Kind do
            i <- i - 1
        if i >= 0 then Some i else None

    let private identAt (tokens: Token[]) index value =
        tokens.[index].Kind = TokenKind.Ident && LanguageKeywords.identEquals tokens.[index].Value value

    let private classifyIdent (alphabet: LanguageAlphabet) (tokens: Token[]) index =
        let value = tokens.[index].Value
        match prevNonTrivia tokens index with
        | Some prev when tokens.[prev].Kind = TokenKind.At ->
            if LanguageKeywords.isModuleDirective alphabet value then LanguageSyntaxKind.ModuleHeader
            else LanguageSyntaxKind.Identifier
        | Some prev when identAt tokens prev "end" -> LanguageSyntaxKind.Keyword
        | _ ->
            match CoreKeyword.tryParse alphabet value with
            | Some CoreKeyword.Module -> LanguageSyntaxKind.ModuleHeader
            | Some CoreKeyword.End -> LanguageSyntaxKind.EndKeyword
            | Some _ -> LanguageSyntaxKind.Keyword
            | None ->
                if LanguageKeywords.isControlKeyword alphabet value then LanguageSyntaxKind.Keyword
                else LanguageSyntaxKind.Identifier

    let classifyToken (alphabet: LanguageAlphabet) (tokens: Token[]) index (token: Token) =
        match token.Kind with
        | TokenKind.LineComment | TokenKind.DocComment | TokenKind.BlockComment -> LanguageSyntaxKind.Comment
        | TokenKind.String | TokenKind.Raw -> LanguageSyntaxKind.String
        | TokenKind.DomainLiteral litKind ->
            let lower = litKind.Trim().ToLowerInvariant()
            if alphabet.LiteralKindsAsNumberSyntax.Contains lower then LanguageSyntaxKind.Number
            elif alphabet.LiteralKindsAsStringSyntax.Contains lower then LanguageSyntaxKind.String
            else LanguageSyntaxKind.Literal
        | TokenKind.At | TokenKind.Bang -> LanguageSyntaxKind.Keyword
        | TokenKind.Eq -> LanguageSyntaxKind.Operator
        | TokenKind.TableRow -> LanguageSyntaxKind.Table
        | TokenKind.Ident -> classifyIdent alphabet tokens index
        | TokenKind.LBrace | TokenKind.RBrace | TokenKind.Comma | TokenKind.Colon | TokenKind.FlowArrow | TokenKind.DotDot | TokenKind.Dot | TokenKind.Slash
        | TokenKind.LBracket | TokenKind.RBracket | TokenKind.LParen | TokenKind.RParen -> LanguageSyntaxKind.Punctuation
        | TokenKind.EmptyCell -> LanguageSyntaxKind.Keyword
        | TokenKind.Newline | TokenKind.Eof -> failwith "trivia token passed to classifyToken"

    let toSyntaxToken (alphabet: LanguageAlphabet) (source: string) (tokens: Token[]) index (token: Token) =
        let tokenText =
            if token.Length > 0 && token.Start >= 0 && token.Start + token.Length <= source.Length then
                source.[token.Start .. token.Start + token.Length - 1]
            else
                token.Value
        let kw =
            if token.Kind = TokenKind.Ident then CoreKeyword.tryParse alphabet tokenText
            else None
        { Kind = classifyToken alphabet tokens index token
          LexKind = token.Kind
          Keyword = kw
          Text = tokenText
          Value = token.Value
          Span = TextSpan.Create token.Start (max 1 token.Length) }
