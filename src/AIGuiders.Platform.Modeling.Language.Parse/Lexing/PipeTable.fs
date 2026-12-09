namespace AIGuiders.Platform.Modeling.Language.Parse.Lexing

open System
open System.Text

/// <summary>Input-boundary scanner for pipe tables (<c>| a | b |</c>), CSV cells, dot segments, and quoted strings.</summary>
module PipeTable =

    let splitCells (row: string) : string[] =
        if String.IsNullOrWhiteSpace row then
            [||]
        else
            let trimmed = row.Trim()
            let inner = if trimmed.StartsWith("|", StringComparison.Ordinal) then trimmed.Substring(1) else trimmed
            let body = if inner.EndsWith("|", StringComparison.Ordinal) then inner.Substring(0, inner.Length - 1) else inner
            body.Replace("\\|", "\u001F", StringComparison.Ordinal)
                .Split('|')
            |> Array.map (fun c -> c.Replace("\u001F", "|", StringComparison.Ordinal).Trim())

    let isSeparator (cells: string[]) : bool =
        cells.Length > 0
        && cells
           |> Array.forall (fun c ->
               let t = c.Trim()
               t.Length > 0 && t |> Seq.forall (fun ch -> ch = '-' || ch = ':'))

    let parseRows (tableText: string) : string[][] =
        if String.IsNullOrWhiteSpace tableText then
            [||]
        else
            let lines =
                tableText.Split([| '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries)
                |> Array.map (fun l -> l.Trim())
                |> Array.filter (fun l -> l.StartsWith("|", StringComparison.Ordinal))

            if lines.Length <= 1 then
                [||]
            else
                lines.[1..]
                |> Array.map splitCells
                |> Array.filter (fun cells -> cells.Length > 0 && not (isSeparator cells))

    let parseKeyedRows (rows: string list) : Map<string, string> list =
        match rows |> List.map splitCells with
        | header :: rest ->
            let keys = header |> Array.map (fun h -> h.ToLowerInvariant())

            rest
            |> List.filter (fun cells -> not (isSeparator cells))
            |> List.map (fun cells ->
                [ for i in 0 .. (min (cells.Length - 1) (keys.Length - 1)) do
                    if keys.[i].Length > 0 then
                        yield keys.[i], cells.[i] ]
                |> Map.ofList)
        | [] -> []

    let splitCsv (raw: string) : string[] =
        if String.IsNullOrWhiteSpace raw || raw = "-" then
            [||]
        else
            raw.Split(',', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)

    let splitDotSegments (raw: string) : string[] =
        if String.IsNullOrWhiteSpace raw then
            [||]
        else
            raw.Trim().Split('.', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)

    let unquote (raw: string) : string =
        if isNull raw then
            ""
        else
            let t = raw.Trim()
            if t.Length >= 2 && ((t.[0] = '"' && t.[t.Length - 1] = '"') || (t.[0] = '\'' && t.[t.Length - 1] = '\'')) then
                t.Substring(1, t.Length - 2)
            else
                t

    let normalizeCommaSpacing (raw: string) : string =
        if String.IsNullOrWhiteSpace raw then ""
        else raw.Replace(" , ", ", ", StringComparison.Ordinal)

    let slicePrefix (text: string) (len: int) : string =
        if String.IsNullOrEmpty text || len <= 0 then ""
        else text.Substring(0, min len text.Length)

    let lineStartOffset (text: string) (caretOffset: int) : int =
        if String.IsNullOrEmpty text then
            0
        else
            let mutable lineStart = max 0 (min caretOffset text.Length)
            while lineStart > 0 && text.[lineStart - 1] <> '\n' do
                lineStart <- lineStart - 1
            lineStart

    let parseOptionalTypeTokens (rawType: string) : bool * string[] =
        if String.IsNullOrWhiteSpace rawType then
            false, [||]
        else
            let parts = rawType.Split(' ', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
            if parts.Length = 0 then
                false, [||]
            elif String.Equals(parts.[0], "optional", StringComparison.OrdinalIgnoreCase) then
                true, parts.[1..]
            elif parts.[0].StartsWith('?') && parts.[0].Length > 1 then
                true, Array.append [| parts.[0].Substring(1) |] parts.[1..]
            else
                false, parts

    let splitColumnAlias (text: string) : string * string option =
        let idx = text.IndexOf(" as ", StringComparison.OrdinalIgnoreCase)
        if idx > 0 then
            let colPart = text.Substring(0, idx).Trim()
            let lblPart = unquote (text.Substring(idx + 4).Trim())
            colPart, Some lblPart
        else
            unquote text, None

    let splitBracketOrCommaItems (raw: string) : string[] =
        let v = raw.Trim()
        let inner =
            if v.StartsWith("[", StringComparison.Ordinal) && v.EndsWith("]", StringComparison.Ordinal) then
                v.Substring(1, v.Length - 2)
            else
                v
        inner.Split(',', StringSplitOptions.RemoveEmptyEntries)
        |> Array.map (fun part -> unquote (part.Trim()))
        |> Array.filter (fun s -> not (String.IsNullOrWhiteSpace s))
