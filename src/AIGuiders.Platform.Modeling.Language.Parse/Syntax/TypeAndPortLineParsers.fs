namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

module TypeAndPortLineParsers =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let private splitTypeFieldTrailing (tokens: Token list) : Token list * bool =
        let nameTokens =
            tokens
            |> List.takeWhile (fun t ->
                match t with
                | { Kind = TokenKind.Ident; Value = kw }
                    when eqCI kw "as" || eqCI kw "format" -> false
                | { Kind = TokenKind.Ident }
                | { Kind = TokenKind.Dot } -> true
                | _ -> false)
        let trailing = tokens |> List.skip nameTokens.Length
        let rec checkTrailing (rest: Token list) =
            match rest with
            | [] -> true
            | { Kind = TokenKind.Ident; Value = kw } :: { Kind = TokenKind.String } :: tail
                when eqCI kw "as" ->
                checkTrailing tail
            | { Kind = TokenKind.Ident; Value = kw } :: { Kind = TokenKind.Eq } :: { Kind = TokenKind.String | TokenKind.Ident } :: tail
                when (match kw.ToLowerInvariant() with "format" | "label" -> true | _ -> false) ->
                checkTrailing tail
            | _ -> false
        nameTokens, checkTrailing trailing

    let tryParseTypeFieldLine (tokens: Token list) : (bool * SchemaType * string) option =
        let sigTokens = SurfaceLineHelpers.significantTokens tokens

        let optional, afterOpt =
            match sigTokens with
            | { Kind = TokenKind.Ident; Value = kw } :: rest when eqCI kw "optional" -> true, rest
            | _ -> false, sigTokens

        match afterOpt with
        | { Kind = TokenKind.Ident; Value = arrKw } :: { Kind = TokenKind.Ident; Value = elemName } :: { Kind = TokenKind.Ident; Value = lenText } :: restTokens
            when eqCI arrKw "array" ->
            let nameTokens, trailingOk = splitTypeFieldTrailing restTokens
            match SchemaPrimitive.tryParseFieldKeyword elemName, Int32.TryParse lenText, SurfaceLineHelpers.tryParseDottedName nameTokens with
            | Some elem, (true, len), Some fieldName when len > 0 && trailingOk ->
                Some(optional, SchemaType.FixedArray(elem, len), fieldName)
            | _ -> None
        | { Kind = TokenKind.Ident; Value = typeName } :: restTokens when not restTokens.IsEmpty ->
            let nameTokens, trailingOk = splitTypeFieldTrailing restTokens
            match SurfaceLineHelpers.tryParseDottedName nameTokens with
            | Some fieldName when trailingOk ->
                let schemaType =
                    match SchemaPrimitive.tryParseFieldKeyword typeName with
                    | Some prim -> SchemaType.Primitive prim
                    | None -> SchemaType.Named typeName
                Some(optional, schemaType, fieldName)
            | _ -> None
        | _ -> None

    /// <summary>Ports-block member line: `input|output [stream|scalar] name: type`,
    /// `param name: type [= default] [bind column]`.</summary>
    let tryParsePortLine (tokens: Token list) : (PortDeclRole * PortShapeSyntax option * string * string option * string option * string option) option =
        let sigTokens = SurfaceLineHelpers.significantTokens tokens

        let isDotted (segment: Token list) =
            not segment.IsEmpty
            && segment |> List.forall (fun t -> t.Kind = TokenKind.Ident || t.Kind = TokenKind.Dot)

        match sigTokens with
        | { Kind = TokenKind.Ident; Value = roleStr } :: rest
            when (match roleStr.ToLowerInvariant() with "input" | "output" | "param" -> true | _ -> false) ->
            let roleEnum, isParam =
                match roleStr.ToLowerInvariant() with
                | "param" -> PortDeclRole.PortParam, true
                | "output" -> PortDeclRole.PortOutput, false
                | _ -> PortDeclRole.PortInput, false

            let shape, afterShape =
                match rest with
                | { Kind = TokenKind.Ident; Value = s } :: tail when eqCI s "stream" -> Some PortShapeSyntax.Stream, tail
                | { Kind = TokenKind.Ident; Value = s } :: tail when eqCI s "scalar" -> Some PortShapeSyntax.Scalar, tail
                | _ -> None, rest

            match afterShape with
            | { Kind = TokenKind.Ident; Value = portName } :: { Kind = TokenKind.Colon } :: valueRest
                when not (String.IsNullOrWhiteSpace portName) ->
                let valueRestAfterRows =
                    match valueRest with
                    | { Kind = TokenKind.Ident; Value = r } :: tail when eqCI r "rows" -> tail
                    | _ -> valueRest

                let valueTypeTokens = valueRestAfterRows |> List.takeWhile (fun t -> t.Kind = TokenKind.Ident || t.Kind = TokenKind.Dot)
                let trailing = valueRestAfterRows |> List.skip valueTypeTokens.Length

                if not (isDotted valueTypeTokens) then
                    None
                else
                    let valueType = valueTypeTokens |> List.map (fun t -> t.Value) |> String.concat ""
                    let mutable defaultValue = None
                    let mutable columnBinding = None
                    let mutable validTrailing = true

                    if isParam then
                        let readDottedFrom (colRest: Token list) =
                            let columnTokens = colRest |> List.takeWhile (fun t -> t.Kind = TokenKind.Ident || t.Kind = TokenKind.Dot)
                            let afterCol = colRest |> List.skip columnTokens.Length
                            let column = columnTokens |> List.map (fun t -> t.Value) |> String.concat ""
                            if isDotted columnTokens && afterCol.IsEmpty then Some column else None

                        match trailing with
                        | [] -> ()
                        | { Kind = TokenKind.Eq } :: afterEq ->
                            match afterEq with
                            | { Kind = TokenKind.String; Value = s } :: bindRest ->
                                defaultValue <- Some s
                                match bindRest with
                                | [] -> ()
                                | { Kind = TokenKind.Ident; Value = b } :: columnRest when eqCI b "bind" ->
                                    match readDottedFrom columnRest with
                                    | Some col -> columnBinding <- Some col
                                    | None -> validTrailing <- false
                                | _ -> validTrailing <- false
                            | { Kind = TokenKind.Ident; Value = w } :: bindRest ->
                                defaultValue <- Some w
                                match bindRest with
                                | [] -> ()
                                | { Kind = TokenKind.Ident; Value = b } :: columnRest when eqCI b "bind" ->
                                    match readDottedFrom columnRest with
                                    | Some col -> columnBinding <- Some col
                                    | None -> validTrailing <- false
                                | _ -> validTrailing <- false
                            | _ -> validTrailing <- false
                        | { Kind = TokenKind.Ident; Value = b } :: columnRest when eqCI b "bind" ->
                            match readDottedFrom columnRest with
                            | Some col -> columnBinding <- Some col
                            | None -> validTrailing <- false
                        | _ -> validTrailing <- false
                    elif not trailing.IsEmpty then
                        validTrailing <- false

                    if validTrailing then
                        Some(roleEnum, shape, portName, Some valueType, defaultValue, columnBinding)
                    else
                        None
            | _ -> None
        | _ -> None
