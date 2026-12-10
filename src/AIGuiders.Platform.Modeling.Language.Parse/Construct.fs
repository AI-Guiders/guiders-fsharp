namespace AIGuiders.Platform.Modeling.Language.Parse

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>
/// Multi-form construct declaration: one vocabulary, multiple surface forms
/// (<c>TableForm</c>, <c>BlockForm</c>, <c>DottedForm</c>, <c>LineForm</c>), one semantics.
/// </summary>
module Construct =

    [<RequireQualifiedAccess>]
    type ConstructForm =
        | TableForm of rows: string[][]
        | BlockForm of headerBindings: (string * string) seq * properties: seq<KeyValuePair<string, string>>
        | DottedForm of instances: (string * (string * string) list) list
        | LineForm of bindings: (string * string) seq

    type Declaration<'Row> =
        { Name: string
          Vocabulary: string list
          CellsToRow: Map<string, string> -> 'Row
          ConstructRow: 'Row -> unit }

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let private isUnset (cell: string) =
        String.IsNullOrWhiteSpace cell || cell = "-"

    let unquote (raw: string) : string = PipeTable.unquote raw

    let tryParseBool (raw: string option) : bool option =
        match raw with
        | Some s when not (String.IsNullOrWhiteSpace s) ->
            match (unquote s).Trim().ToLowerInvariant() with
            | "true" | "yes" | "1" -> Some true
            | "false" | "no" | "0" -> Some false
            | _ -> None
        | _ -> None

    let tryParseInt (raw: string option) : int option =
        match raw with
        | Some s when not (String.IsNullOrWhiteSpace s) ->
            match Int32.TryParse((unquote s).Trim()) with
            | true, v -> Some v
            | _ -> None
        | _ -> None

    let tryCell (m: Map<string, string>) (name: string) : string option =
        match m |> Map.tryPick (fun k v -> if eqCI k name then Some v else None) with
        | Some v when not (isUnset v) -> Some(v.Trim())
        | _ -> None

    let requireCell (m: Map<string, string>) (declName: string) (rowId: string) (name: string) : string =
        match tryCell m name with
        | Some v -> v
        | None ->
            raise (LanguageMissingMemberException(name, $"{declName} table row '{rowId}' requires a '{name}' cell."))

    let private bindingsToMap (pairs: (string * string) seq) : Map<string, string> =
        let mutable m = Map.empty<string, string>

        for k, v in pairs do
            if not (String.IsNullOrWhiteSpace k) && not (isUnset v) then
                m <- m |> Map.add (k.Trim().ToLowerInvariant()) (v.Trim())

        m

    let private tableCellsToMaps (declName: string) (rows: string[][]) : Map<string, string> list =
        match rows |> Array.toList with
        | header :: rest ->
            let keys = header |> Array.map (fun h -> h.Trim().ToLowerInvariant())

            let dataRows =
                rest
                |> List.filter (fun cells -> not (TableLiteral.isSeparator cells))

            if dataRows.IsEmpty then
                raise (LanguageTableStructureException(declName, $"{declName} table requires at least one row after the header."))

            dataRows
            |> List.map (fun cells ->
                [ for i in 0 .. (min (cells.Length - 1) (keys.Length - 1)) do
                    if keys.[i].Length > 0 then
                        yield keys.[i], cells.[i].Trim() ]
                |> Map.ofList)
        | [] ->
            raise (LanguageTableStructureException(declName, $"{declName} table requires at least one row after the header."))

    let private validateVocabulary (decl: Declaration<'Row>) (maps: Map<string, string> list) =
        let allowed = HashSet<string>(decl.Vocabulary, StringComparer.OrdinalIgnoreCase)

        for m in maps do
            for k in m.Keys do
                if not (allowed.Contains k) then
                    let vocabularyList = String.Join(", ", decl.Vocabulary)

                    raise (
                        LanguageUnknownPropertyException(
                            k,
                            $"{decl.Name} table attribute '{k}' is not one of: {vocabularyList}.")
                    )

    let private mergeDefaults (defaults: Map<string, string>) (row: Map<string, string>) : Map<string, string> =
        if defaults.IsEmpty then
            row
        else
            let mutable merged = defaults
            for KeyValue(k, v) in row do
                merged <- merged |> Map.add k v
            merged

    let private applyWithDefaults (defaults: Map<string, string>) (decl: Declaration<'Row>) (form: ConstructForm) : unit =
        let rawMaps =
            match form with
            | ConstructForm.TableForm rows ->
                tableCellsToMaps decl.Name rows
            | ConstructForm.BlockForm(headerBindings, properties) ->
                let combined =
                    seq {
                        yield! headerBindings
                        for kv in properties do
                            yield kv.Key, kv.Value
                    }
                [ bindingsToMap combined ]
            | ConstructForm.DottedForm instances ->
                instances
                |> List.map (fun (_, pairs) -> bindingsToMap pairs)
            | ConstructForm.LineForm bindings ->
                [ bindingsToMap bindings ]

        let maps = rawMaps |> List.map (mergeDefaults defaults)
        validateVocabulary decl maps
        for m in maps do
            decl.CellsToRow m |> decl.ConstructRow

    let apply (decl: Declaration<'Row>) (form: ConstructForm) : unit =
        applyWithDefaults Map.empty decl form

    let private isKeyHeader (cell: string) =
        match cell.Trim().ToLowerInvariant() with
        | "key" | "property" | "prop" | "name" | "field" -> true
        | _ -> false

    let private isValueHeader (cell: string) =
        match cell.Trim().ToLowerInvariant() with
        | "value" | "val" -> true
        | _ -> false

    let normalizeObjectTableCells (rawRows: string[][]) (isKnownKey: string -> bool) : (string * string) list =
        let dataRows =
            rawRows
            |> Array.filter (fun cells -> cells.Length > 0 && not (TableLiteral.isSeparator cells))

        if dataRows.Length = 0 then
            []
        else
            let pairs = ResizeArray<string * string>()
            let addPair (rawK: string) (rawV: string) =
                let k = unquote (rawK.Trim())
                let v = rawV.Trim()
                if not (String.IsNullOrWhiteSpace k) && not (isUnset v) then
                    pairs.Add(k, v)

            let row0 = dataRows.[0]
            if dataRows.Length >= 2 && row0.Length = 2 && isKeyHeader row0.[0] && isValueHeader row0.[1] then
                for r in dataRows.[1..] do
                    if r.Length >= 2 then
                        addPair r.[0] r.[1]
            elif dataRows.Length = 2
                 && row0.Length >= 2
                 && (row0.Length > 2
                     || (isKnownKey (row0.[0].Trim()) && isKnownKey (row0.[1].Trim()))) then
                let valRow = dataRows.[1]
                for i in 0 .. (min (row0.Length - 1) (valRow.Length - 1)) do
                    addPair row0.[i] valRow.[i]
            else
                for r in dataRows do
                    if r.Length >= 2 then
                        addPair r.[0] r.[1]

            List.ofSeq pairs

    let fromAstBlock (headerBindings: (string * string) seq) (block: BlockDeclarationSyntax) : ConstructForm =
        let props = ResizeArray<KeyValuePair<string, string>>()
        let tableRows = ResizeArray<string[]>()

        for m in block.Members do
            match m with
            | SurfaceAstNode.PropertyAssignment p ->
                props.Add(KeyValuePair(p.Key, p.ValueText))
            | SurfaceAstNode.TableRowDeclaration r ->
                tableRows.Add(r.Cells)
            | _ -> ()

        if tableRows.Count > 0 then
            for k, v in normalizeObjectTableCells (tableRows.ToArray()) (fun _ -> true) do
                props.Add(KeyValuePair(k, v))

        ConstructForm.BlockForm(headerBindings, props)

    let tryFromAstTable (members: SurfaceAstNode[]) : ConstructForm option =
        let rows =
            members
            |> Array.choose (function
                | SurfaceAstNode.TableRowDeclaration r -> Some r.Cells
                | _ -> None)

        if rows.Length = 0 then None else Some(ConstructForm.TableForm rows)

    let tryFromAstDottedWithPrefixes
        (decl: Declaration<'Row>)
        (kindPrefix: string option)
        (objectKindPrefixes: Set<string>)
        (idAttribute: string)
        (members: SurfaceAstNode[])
        : ConstructForm option
        =
        let allowed = HashSet<string>(decl.Vocabulary, StringComparer.OrdinalIgnoreCase)
        let order = ResizeArray<string>()
        let byId = Dictionary<string, ResizeArray<string * string>>(StringComparer.OrdinalIgnoreCase)

        let addProp (objId: string) (propName: string) (valText: string) =
            if not (byId.ContainsKey objId) then
                order.Add objId
                byId.[objId] <- ResizeArray<string * string>()
                if not (String.IsNullOrWhiteSpace idAttribute) then
                    byId.[objId].Add(idAttribute, objId)
            byId.[objId].Add(propName, valText)

        for m in members do
            match m with
            | SurfaceAstNode.PropertyAssignment p when p.KeyPath.IsQualified ->
                match p.KeyPath.Segments with
                | [| objId; propName |] when allowed.Contains propName ->
                    addProp objId propName p.ValueText
                | [| prefix; objId; propName |] when allowed.Contains propName ->
                    match kindPrefix with
                    | Some kp when eqCI prefix kp ->
                        addProp objId propName p.ValueText
                    | None when eqCI prefix decl.Name ->
                        addProp objId propName p.ValueText
                    | None when objectKindPrefixes.Contains(prefix.Trim().ToLowerInvariant()) ->
                        addProp $"{prefix}.{objId}" propName p.ValueText
                    | _ -> ()
                | _ -> ()
            | _ -> ()

        if order.Count = 0 then
            None
        else
            let instances =
                [ for objId in order -> objId, (byId.[objId] |> Seq.toList) ]
            Some(ConstructForm.DottedForm instances)

    let tryFromAstDotted
        (decl: Declaration<'Row>)
        (kindPrefix: string option)
        (idAttribute: string)
        (members: SurfaceAstNode[])
        : ConstructForm option
        =
        tryFromAstDottedWithPrefixes decl kindPrefix Set.empty idAttribute members

    let private updateDefaultsFromWith (current: Map<string, string>) (block: BlockDeclarationSyntax) : Map<string, string> =
        let mutable next = current
        for m in block.Members do
            match m with
            | SurfaceAstNode.PropertyAssignment p ->
                let k = p.Key.Trim().ToLowerInvariant()
                match p.Value with
                | PropertyValueSyntax.BracketList [||] ->
                    next <- next |> Map.remove k
                | PropertyValueSyntax.BracketList items
                | PropertyValueSyntax.CommaList items ->
                    let joined =
                        items
                        |> Array.map (fun it -> unquote it.Text)
                        |> Array.filter (fun s -> not (String.IsNullOrWhiteSpace s))
                        |> fun xs -> String.Join(", ", xs)
                    if isUnset joined then next <- next |> Map.remove k
                    else next <- next |> Map.add k joined
                | PropertyValueSyntax.StringLiteral s ->
                    if isUnset s then next <- next |> Map.remove k
                    else next <- next |> Map.add k (s.Trim())
                | _ ->
                    let v = unquote p.ValueText
                    if isUnset v then next <- next |> Map.remove k
                    else next <- next |> Map.add k v
            | _ -> ()
        next

    let private isRepeatOrNewHeader (allowed: HashSet<string>) (activeHeaders: string[] option) (cells: string[]) : bool =
        if cells.Length = 0 then
            false
        else
            let cleaned = cells |> Array.map (fun c -> c.Trim().ToLowerInvariant())
            match activeHeaders with
            | None -> true
            | Some prev ->
                let sameAsPrev =
                    cleaned.Length = prev.Length
                    && Array.forall2 (fun a b -> a = b) cleaned prev
                let allInVocabMulti =
                    cleaned.Length > 1
                    && cleaned |> Array.forall (fun c -> c.Length > 0 && allowed.Contains c)
                sameAsPrev || allInVocabMulti

    let projectAstWithLines
        (decl: Declaration<'Row>)
        (blockKeyword: string option)
        (idAttribute: string)
        (tryProjectLine: (SurfaceAstNode -> (string * string) seq option) option)
        (members: SurfaceAstNode[])
        : unit
        =
        let hasWith =
            members
            |> Array.exists (function
                | SurfaceAstNode.BlockDeclaration b when eqCI b.Opener.Keyword "with" -> true
                | _ -> false)

        if not hasWith then
            match tryFromAstTable members with
            | Some tableForm -> apply decl tableForm
            | None -> ()

            match blockKeyword with
            | None -> ()
            | Some kw ->
                for m in members do
                    match m with
                    | SurfaceAstNode.BlockDeclaration b ->
                        match b.Opener with
                        | BlockOpener.Named(bkw, itemId) when eqCI bkw kw ->
                            let header =
                                if String.IsNullOrWhiteSpace idAttribute then [] else [ idAttribute, itemId ]
                            apply decl (fromAstBlock header b)
                        | BlockOpener.Anonymous bkw when eqCI bkw kw ->
                            apply decl (fromAstBlock [] b)
                        | _ -> ()
                    | _ -> ()

            match tryFromAstDotted decl blockKeyword idAttribute members with
            | Some dottedForm -> apply decl dottedForm
            | None -> ()

            match tryProjectLine with
            | None -> ()
            | Some lineProjector ->
                for m in members do
                    match lineProjector m with
                    | Some bindings -> apply decl (ConstructForm.LineForm bindings)
                    | None -> ()
        else
            let allowed = HashSet<string>(decl.Vocabulary, StringComparer.OrdinalIgnoreCase)
            let mutable activeDefaults = Map.empty<string, string>
            let mutable activeHeaders : string[] option = None
            let pendingTableRows = ResizeArray<string[]>()

            let flushTableRows () =
                if pendingTableRows.Count > 0 then
                    let rows = Seq.toList pendingTableRows
                    pendingTableRows.Clear()
                    let mutable sawData = false
                    let maps = ResizeArray<Map<string, string>>()

                    for cells in rows do
                        if TableLiteral.isSeparator cells then
                            ()
                        elif isRepeatOrNewHeader allowed activeHeaders cells then
                            activeHeaders <- Some(cells |> Array.map (fun c -> c.Trim().ToLowerInvariant()))
                        else
                            match activeHeaders with
                            | None ->
                                activeHeaders <- Some(cells |> Array.map (fun c -> c.Trim().ToLowerInvariant()))
                            | Some keys ->
                                sawData <- true
                                let rowMap =
                                    [ for i in 0 .. (min (cells.Length - 1) (keys.Length - 1)) do
                                        if keys.[i].Length > 0 && not (isUnset cells.[i]) then
                                            yield keys.[i], cells.[i].Trim() ]
                                    |> Map.ofList
                                    |> mergeDefaults activeDefaults
                                maps.Add rowMap

                    if not sawData && maps.Count = 0 then
                        raise (LanguageTableStructureException(decl.Name, $"{decl.Name} table requires at least one row after the header."))

                    let listMaps = List.ofSeq maps
                    validateVocabulary decl listMaps
                    for m in listMaps do
                        decl.CellsToRow m |> decl.ConstructRow

            for m in members do
                match m with
                | SurfaceAstNode.BlockDeclaration b when eqCI b.Opener.Keyword "with" ->
                    flushTableRows ()
                    activeDefaults <- updateDefaultsFromWith activeDefaults b
                | SurfaceAstNode.TableRowDeclaration r ->
                    pendingTableRows.Add r.Cells
                | SurfaceAstNode.BlockDeclaration b ->
                    match blockKeyword with
                    | Some kw ->
                        match b.Opener with
                        | BlockOpener.Named(bkw, itemId) when eqCI bkw kw ->
                            flushTableRows ()
                            let header =
                                if String.IsNullOrWhiteSpace idAttribute then [] else [ idAttribute, itemId ]
                            applyWithDefaults activeDefaults decl (fromAstBlock header b)
                        | BlockOpener.Anonymous bkw when eqCI bkw kw ->
                            flushTableRows ()
                            applyWithDefaults activeDefaults decl (fromAstBlock [] b)
                        | _ -> ()
                    | None -> ()
                | _ ->
                    match tryProjectLine with
                    | Some lineProjector ->
                        match lineProjector m with
                        | Some bindings ->
                            flushTableRows ()
                            applyWithDefaults activeDefaults decl (ConstructForm.LineForm bindings)
                        | None -> ()
                    | None -> ()

            flushTableRows ()
            match tryFromAstDotted decl blockKeyword idAttribute members with
            | Some dottedForm -> applyWithDefaults activeDefaults decl dottedForm
            | None -> ()

    let projectAst
        (decl: Declaration<'Row>)
        (blockKeyword: string option)
        (idAttribute: string)
        (members: SurfaceAstNode[])
        : unit
        =
        projectAstWithLines decl blockKeyword idAttribute None members

    let applyTableRows (decl: Declaration<'Row>) (rows: string list) : unit =
        let cellRows = rows |> List.map TableLiteral.splitCells |> List.toArray
        apply decl (ConstructForm.TableForm cellRows)

    type TableConsumer =
        { ConsumeRow: string -> unit
          Complete: unit -> unit }

    let createTableConsumer (decl: Declaration<'Row>) : TableConsumer =
        let cellRows = ResizeArray<string[]>()

        let consumeRow (rawRow: string) =
            cellRows.Add(TableLiteral.splitCells rawRow)

        let complete () =
            if cellRows.Count > 0 then
                apply decl (ConstructForm.TableForm(cellRows.ToArray()))

        { ConsumeRow = consumeRow
          Complete = complete }
