namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary><c>import</c> belongs in the module header; <c>use</c> binds inside blocks.</summary>
module ModuleImportGuard =

    let private isModuleImportPeek (reader: TokenReader) =
        match reader.TryPeekIdent() with
        | Some ident when String.Equals(ident, "import", StringComparison.OrdinalIgnoreCase) ->
            let saved = reader.SavePosition()
            reader.TryKeyword "import" |> ignore
            let isLegacyString = reader.IsAt TokenKind.String
            reader.RestorePosition saved
            not isLegacyString
        | _ -> false

    let rejectModuleImportInBody (reader: TokenReader) (context: string) =
        if isModuleImportPeek reader then
            raise (
                LanguageUnitHeaderException(
                    $"{context}: 'import' is only allowed in the module header. Use 'use' inside blocks."
                )
            )
