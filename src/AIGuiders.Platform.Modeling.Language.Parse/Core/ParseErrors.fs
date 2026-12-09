namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System

/// <summary>A model-composition or contract violation surfaced past the syntax layer.</summary>
type LanguageModelException(message: string) =
    inherit Exception(message)
