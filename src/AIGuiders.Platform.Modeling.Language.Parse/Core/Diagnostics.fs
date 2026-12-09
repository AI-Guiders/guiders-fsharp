namespace AIGuiders.Platform.Modeling.Language.Parse.Core

/// <summary>Declare-time diagnostic severity for parametric L(Sigma) languages.</summary>
type LanguageDiagnosticSeverity =
    | Error
    | Warning
    | Information

/// <summary>Zero-based source span for language fragments.</summary>
[<CLIMutable>]
type SourceSpan =
    { Line: int
      Character: int
      EndLine: int
      EndCharacter: int }

/// <summary>Accumulated parse/validation diagnostic.</summary>
[<CLIMutable>]
type LanguageDiagnostic =
    { Span: SourceSpan
      Message: string
      Severity: LanguageDiagnosticSeverity
      Code: string option }

module LanguageDiagnostic =
    let create line character endLine endCharacter message severity =
        { Span =
            { Line = line
              Character = character
              EndLine = endLine
              EndCharacter = endCharacter }
          Message = message
          Severity = severity
          Code = None }

    let withCode (code: string) (diagnostic: LanguageDiagnostic) =
        { diagnostic with Code = Some code }

    let error line character endLine endCharacter message =
        create line character endLine endCharacter message LanguageDiagnosticSeverity.Error
