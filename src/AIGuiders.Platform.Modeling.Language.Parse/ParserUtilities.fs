namespace AIGuiders.Platform.Modeling.Language.Parse

open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module ParserUtilities =

    let createReader (alphabet: LanguageAlphabet) (text: string) =
        TokenReader(Lexer.tokenize alphabet text, sourceText = text)

    /// Reads optional `ref <id>` postfix without crossing a newline.
    let tryReadLayoutRef (reader: TokenReader) =
        if reader.TryKeywordSameLine "ref" then
            Some(reader.ReadIdentSameLine())
        else
            None

    let parseFilterPlacementList (reader: TokenReader) (endKind: string) (blockName: string) =
        if reader.IsOnNewline() then
            reader.SkipNewlines()
            PropertyBlockParser.parseCommaListBlock reader endKind blockName
        else
            reader.ReadCommaListInline()
