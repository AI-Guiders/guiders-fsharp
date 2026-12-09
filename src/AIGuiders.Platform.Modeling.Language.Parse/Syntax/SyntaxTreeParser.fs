namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Back-compat alias; SSOT is <see cref="SurfaceSyntax"/>.
module SyntaxTreeParser =

    let parse (alphabet: LanguageAlphabet) (text: string) = SurfaceSyntax.parse alphabet text
