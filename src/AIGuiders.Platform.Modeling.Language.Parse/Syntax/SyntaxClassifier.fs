namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module SyntaxClassifier =

    let classify (alphabet: LanguageAlphabet) (text: string) : IReadOnlyList<LanguageSyntaxSpan> =
        text |> SyntaxTree.parse alphabet |> SyntaxTree.classifiedSpans
