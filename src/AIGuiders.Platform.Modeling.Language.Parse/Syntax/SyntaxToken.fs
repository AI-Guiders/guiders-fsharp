namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open AIGuiders.Platform.Modeling.Language.Parse.Lexing

type SyntaxToken =
    { Kind: LanguageSyntaxKind
      LexKind: TokenKind
      Keyword: CoreKeyword option
      Text: string
      Value: string
      Span: TextSpan }

    member this.Operator : Operator option =
        Operator.tryOfToken this.LexKind this.Text
