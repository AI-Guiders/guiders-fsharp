namespace AIGuiders.Platform.Modeling.LanguageIntelligence.Relations

open System
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Paths

type TextSpan = { StartLine: int; StartCol: int; EndLine: int; EndCol: int }

type LineRangeHint = { StartLine: int; EndLine: int option }

/// Buffer offset range [Start, End) in document text.
[<Struct; StructuralEquality; StructuralComparison>]
type LineRange = { Start: int; End: int }

module LineRange =
    let create start end_ = { Start = start; End = end_ }

    let length (range: LineRange) = range.End - range.Start

    let contains offset (range: LineRange) = range.Start <= offset && offset < range.End

module internal TextLineMap =
    let lineBounds (text: string) : (int * int) array =
        if String.IsNullOrEmpty text then
            [| (0, 0) |]
        else
            let rawLines = text.Split('\n')
            let offsets = rawLines |> Array.scan (fun offset line -> offset + line.Length + 1) 0

            Array.init rawLines.Length (fun i ->
                let line = rawLines[i]

                let contentLen =
                    if line.Length > 0 && line[line.Length - 1] = '\r' then
                        line.Length - 1
                    else
                        line.Length

                (offsets[i], contentLen))

    let clamp (lo: int) (hi: int) (value: int) = max lo (min hi value)

    let offsetAtBounds (bounds: (int * int) array) (line: int) (col: int) =
        let lineIdx = clamp 0 (bounds.Length - 1) (line - 1)
        let lineStart, contentLen = bounds[lineIdx]
        let colIdx = clamp 0 contentLen (col - 1)
        lineStart + colIdx

    let positionAtBounds (bounds: (int * int) array) (offset: int) =
        let clampedOffset = max 0 offset

        let lineIdx =
            bounds
            |> Array.tryFindIndexBack (fun (lineStart, _) -> lineStart <= clampedOffset)
            |> Option.defaultValue 0

        let lineStart, contentLen = bounds[lineIdx]
        let col = (min contentLen (clampedOffset - lineStart)) + 1
        (lineIdx + 1, col)

module TextSpan =
    let create startLine startCol endLine endCol =
        { StartLine = startLine
          StartCol = startCol
          EndLine = endLine
          EndCol = endCol }

    let toLineRange (text: string) (span: TextSpan) : LineRange =
        let bounds = TextLineMap.lineBounds text
        let startOffset = TextLineMap.offsetAtBounds bounds span.StartLine span.StartCol
        let endOffset = max startOffset (TextLineMap.offsetAtBounds bounds span.EndLine span.EndCol)
        { Start = startOffset; End = endOffset }

    let ofLineRange (text: string) (range: LineRange) : TextSpan =
        let bounds = TextLineMap.lineBounds text
        let maxOffset = if isNull text then 0 else text.Length
        let startOffset = TextLineMap.clamp 0 maxOffset range.Start
        let endOffset = max startOffset (TextLineMap.clamp 0 maxOffset range.End)
        let sl, sc = TextLineMap.positionAtBounds bounds startOffset
        let el, ec = TextLineMap.positionAtBounds bounds endOffset
        { StartLine = sl; StartCol = sc; EndLine = el; EndCol = ec }

    let forLineCorridor (text: string) (startLine: int) (endLine: int option) : TextSpan =
        let bounds = TextLineMap.lineBounds text
        let ls = TextLineMap.clamp 1 bounds.Length startLine
        let le = TextLineMap.clamp ls bounds.Length (defaultArg endLine ls)
        let _, endLen = bounds[le - 1]
        { StartLine = ls; StartCol = 1; EndLine = le; EndCol = endLen + 1 }

module TextNeedle =
    let tryFindUniqueLine (text: string) (needle: string) : Result<TextSpan * LineRange, string> =
        if String.IsNullOrWhiteSpace needle then
            Error "need_T"
        elif isNull text then
            Error "needle_not_found"
        else
            let trimmed = needle.Trim()
            let bounds = TextLineMap.lineBounds text

            let hits =
                bounds
                |> Array.mapi (fun i (lineStart, contentLen) ->
                    if contentLen > 0 && text.IndexOf(trimmed, lineStart, contentLen, StringComparison.Ordinal) >= 0 then
                        Some(i + 1, lineStart, contentLen)
                    else
                        None)
                |> Array.choose id

            match hits with
            | [||] -> Error "needle_not_found"
            | [| (lineNo, lineStart, contentLen) |] ->
                let span =
                    { StartLine = lineNo
                      StartCol = 1
                      EndLine = lineNo
                      EndCol = contentLen + 1 }

                let range = { Start = lineStart; End = lineStart + contentLen }
                Ok(span, range)
            | many -> Error $"needle_ambiguous:{many.Length}"

    let TryFindUniqueLine
        (text: string)
        (needle: string)
        (span: outref<TextSpan>)
        (range: outref<LineRange>)
        (detail: outref<string>)
        : bool =
        match tryFindUniqueLine text needle with
        | Ok(s, r) ->
            span <- s
            range <- r
            detail <- "line_needle"
            true
        | Error err ->
            span <- { StartLine = 0; StartCol = 0; EndLine = 0; EndCol = 0 }
            range <- { Start = 0; End = 0 }
            detail <- err
            false

type SymbolRef =
    { Container: string list
      Name: string
      Arity: int option }

type AdrObligationId = AdrObligationId of id: string

type DocumentPlace =
    | Fragment of path: LogicalPath * anchor: string
    | Obligation of AdrObligationId
    | Package of packageId: string * memberName: string option

[<CustomEquality; CustomComparison>]
type DocumentRef =
    | DocId of DocId
    | File of LogicalPath

    override this.Equals o =
        match o with
        | :? DocumentRef as other ->
            match this, other with
            | DocId left, DocId right -> left = right
            | File left, File right -> left = right
            | _ -> false
        | _ -> false

    override this.GetHashCode() =
        match this with
        | DocId d -> hash (0, d)
        | File p -> hash (1, p)

    interface System.IComparable with
        member this.CompareTo(other: obj) =
            match other with
            | :? DocumentRef as otherRef -> DocumentRef.Comparison(this, otherRef)
            | _ -> invalidArg "other" "not a DocumentRef"

    static member Comparison(left: DocumentRef, right: DocumentRef) =
        match left, right with
        | DocId l, DocId r -> compare l r
        | DocId _, File _ -> -1
        | File _, DocId _ -> 1
        | File l, File r -> String.Compare(l.Value, r.Value, StringComparison.Ordinal)

type Locus =
    | Syntax of doc: DocId * node: NodeId * span: TextSpan
    | Semantic of doc: DocId * symbol: SymbolRef * span: TextSpan

type NavSeed =
    { Path: LogicalPath
      Line: int option
      Column: int option
      Command: string option
      Go: string option
      Solution: LogicalPath option
      Member: string option }

type ResourcePath = ResourcePath of path: LogicalPath

type SurfaceVersion = SurfaceVersion of value: int64

type DocumentText = DocumentText of text: string

module DocumentText =
    let value (DocumentText t) = t

type DocumentMeta =
    { Path: LogicalPath
      Owner: ProjectId
      SurfaceVersion: SurfaceVersion }

type DocumentRegistry = Map<DocId, DocumentMeta>

type DiagnosticRecord =
    { Code: string
      Severity: string
      Message: string
      Doc: DocId
      Span: TextSpan
      Tags: string list
      Language: string
      SurfaceVersion: SurfaceVersion }

type DiagnosticIndex = Map<DiagnosticRef, DiagnosticRecord>

type ResolveCtx =
    { ActiveDoc: DocId
      Registry: DocumentRegistry
      Diagnostics: DiagnosticIndex
      Tier: ResolveTier }

type AddressRef =
    | Diagnostic of DiagnosticRef
    | Artifact of ArtifactRef
