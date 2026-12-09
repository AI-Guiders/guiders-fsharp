namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

type LanguageSyntaxKind =
    | Comment = 0
    | ModuleHeader = 1
    | Keyword = 2
    | EndKeyword = 3
    | String = 4
    | Number = 5
    | Operator = 6
    | Identifier = 7
    | Punctuation = 8
    | Table = 9
    | Literal = 10

[<CLIMutable>]
type LanguageSyntaxSpan =
    { Start: int
      Length: int
      Kind: LanguageSyntaxKind }
