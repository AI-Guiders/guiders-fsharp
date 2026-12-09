namespace AIGuiders.Platform.Modeling.Language.Parse

open System
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>Domain-neutral property schema definitions for block parsers.</summary>
module PropertySchemas =

    type PropertyValueType =
        | Scalar
        | String
        | DateRange
        | QualifiedName
        | CommaList
        | RestOfLine
        | ColumnBinding

    type PropertySpec =
        { Name: string
          ValueType: PropertyValueType }

    let spec name valueType : PropertySpec =
        { Name = name
          ValueType = valueType }

    /// <summary>Default end-keyword resolver for multi-word block headers: uses the last segment unless overridden.</summary>
    let resolveEndKind (blockName: string) : string =
        let tokens =
            Lexer.tokenize (LanguageAlphabet.empty "schema") blockName
            |> Seq.filter (fun t -> t.Kind <> TokenKind.Newline && t.Kind <> TokenKind.Eof)
            |> Seq.toArray
        if tokens.Length = 0 then blockName
        else tokens.[tokens.Length - 1].Value
