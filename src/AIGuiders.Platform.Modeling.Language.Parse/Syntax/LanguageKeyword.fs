namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// First-class core structural keyword kind shared across L(Sigma) dialects.
[<RequireQualifiedAccess>]
type CoreKeyword =
    | Module
    | End
    | From
    | Import
    | As
    | Scope
    | Namespace
    | Use
    | Default
    | Block of name: string
    | Control of name: string

module CoreKeyword =

    let tryParse (alphabet: LanguageAlphabet) (raw: string) : CoreKeyword option =
        if System.String.IsNullOrWhiteSpace raw then
            None
        else
            let lower = raw.Trim().ToLowerInvariant()
            match lower with
            | "module" -> Some CoreKeyword.Module
            | "end" -> Some CoreKeyword.End
            | "from" -> Some CoreKeyword.From
            | "import" -> Some CoreKeyword.Import
            | "as" -> Some CoreKeyword.As
            | "scope" -> Some CoreKeyword.Scope
            | "namespace" -> Some CoreKeyword.Namespace
            | "use" -> Some CoreKeyword.Use
            | "default" -> Some CoreKeyword.Default
            | _ when LanguageAlphabet.isNamedBlockKeyword alphabet lower || LanguageAlphabet.isAnonymousBlockKeyword alphabet lower ->
                Some(CoreKeyword.Block lower)
            | _ when LanguageAlphabet.isControlKeyword alphabet lower ->
                Some(CoreKeyword.Control lower)
            | _ -> None
