namespace AIGuiders.Platform.Modeling.Language.Parse.Lexing

open System

/// <summary>Shared keyword helpers over a <see cref="LanguageAlphabet"/> Sigma.</summary>
module LanguageKeywords =

    let identEquals (left: string) (right: string) =
        String.Equals(left, right, StringComparison.OrdinalIgnoreCase)

    let isControlKeyword (alphabet: LanguageAlphabet) (value: string) =
        LanguageAlphabet.isControlKeyword alphabet value

    let isModuleDirective (alphabet: LanguageAlphabet) (value: string) =
        LanguageAlphabet.isModuleKeyword alphabet value
