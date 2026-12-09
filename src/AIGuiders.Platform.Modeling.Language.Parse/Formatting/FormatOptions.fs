namespace AIGuiders.Platform.Modeling.Language.Parse.Formatting

/// <summary>EditorConfig + block formatter options.</summary>
[<CLIMutable>]
type FormatOptions =
    { IndentStyle: string
      IndentSize: int
      EndOfLine: string
      TrimTrailingWhitespace: bool
      InsertFinalNewline: bool
      FormatOnSave: bool
      MaxConsecutiveBlankLines: int
      IndentBlockBody: bool
      PreserveBlankLineBeforeEnd: bool
      BlankLineBetweenBlocks: bool }

module FormatOptions =
    let defaultOptions =
        { IndentStyle = "space"
          IndentSize = 4
          EndOfLine = "lf"
          TrimTrailingWhitespace = true
          InsertFinalNewline = true
          FormatOnSave = true
          MaxConsecutiveBlankLines = 1
          IndentBlockBody = true
          PreserveBlankLineBeforeEnd = false
          BlankLineBetweenBlocks = true }

    let indentUnit (options: FormatOptions) =
        if options.IndentStyle.Equals("tab", System.StringComparison.OrdinalIgnoreCase) then "\t"
        else System.String(' ', max 1 options.IndentSize)

    let newLine (options: FormatOptions) =
        match options.EndOfLine.ToLowerInvariant() with
        | "crlf" -> "\r\n"
        | "cr" -> "\r"
        | _ -> "\n"
