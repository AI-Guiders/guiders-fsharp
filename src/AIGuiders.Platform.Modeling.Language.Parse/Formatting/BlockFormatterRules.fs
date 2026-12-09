namespace AIGuiders.Platform.Modeling.Language.Parse.Formatting

open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module BlockFormatterRules =

    type LineKind = BlockSurfaceLineClassifier.LineKind

    let classifyLine (alphabet: LanguageAlphabet) (trimmed: string) =
        BlockSurfaceLineClassifier.classifyTrimmedLine alphabet trimmed
