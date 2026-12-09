namespace AIGuiders.Platform.Modeling.Language.Parse

open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>Table literal rows: <c>| a | b |</c>. First row is the header; separator rows (<c>|---|---|</c>) are skipped.</summary>
module TableLiteral =

    let splitCells (row: string) : string[] = PipeTable.splitCells row

    let isSeparator (cells: string[]) = PipeTable.isSeparator cells

    /// <summary>Rows → one map per data row, keyed by lower-cased header cell.</summary>
    let parseRows (rows: string list) : Map<string, string> list = PipeTable.parseKeyedRows rows
