namespace AIGuiders.Platform.Modeling.Language.Parse.Types

open System
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>Projects <c>module types &lt;id&gt;</c> (<c>type &lt;Name&gt; … end type</c> and table/property forms) into <see cref="RowTypeDef"/>.</summary>
module TypeProjector =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let private parseFieldType (reader: TokenReader) =
        if reader.TryKeyword "array" then
            let elementName = reader.ReadIdent()

            match SchemaPrimitive.tryParseFieldKeyword elementName with
            | None -> raise (LanguageParseException($"array element must be a primitive, not '{elementName}'."))
            | Some element ->
                let lengthText = reader.ReadIdent()

                match Int32.TryParse lengthText with
                | true, length when length > 0 -> ()
                | _ -> raise (LanguageParseException("array requires a fixed positive integer length."))

                let length = Int32.Parse lengthText
                let fieldName = reader.ReadIdent()

                if String.IsNullOrWhiteSpace fieldName then
                    raise (LanguageParseException("array field requires a name."))

                SchemaType.FixedArray(element, length), fieldName
        else
            let typeName = reader.ReadIdent()

            if String.IsNullOrWhiteSpace typeName then
                raise (LanguageParseException("Field type is required."))

            let fieldName = reader.ReadDottedPropertyKey()

            if String.IsNullOrWhiteSpace fieldName then
                raise (LanguageParseException("Row field requires a name."))

            match SchemaPrimitive.tryParseFieldKeyword typeName with
            | Some primitive -> SchemaType.Primitive primitive, fieldName
            | None -> SchemaType.Named typeName, fieldName

    let private parseFieldLine (reader: TokenReader) =
        let mutable optional = false

        if reader.TryKeyword "optional" then
            optional <- true

        let schemaType, fieldName = parseFieldType reader
        RowFieldDef.create fieldName schemaType optional

    let parseTypeBlockAfterKeyword (reader: TokenReader) =
        let typeName = reader.ReadIdent()

        if String.IsNullOrWhiteSpace typeName then
            raise (LanguageParseException("type requires a name."))

        reader.SkipNewlines()
        let fields = ResizeArray<RowFieldDef>()

        while not (BlockSyntax.isBlockEnd reader "type" (Some typeName)) && not reader.IsEof do
            reader.SkipNewlines()

            if BlockSyntax.isBlockEnd reader "type" (Some typeName) then ()
            else fields.Add(parseFieldLine reader)

        BlockSyntax.expectBlockEnd reader "type" (Some typeName)

        if fields.Count = 0 then
            raise (LanguageParseException($"type '{typeName}' must declare at least one field."))

        { Name = typeName; Fields = fields.ToArray() }

    let parseTypeBlock (reader: TokenReader) =
        reader.ExpectKeyword "type"
        parseTypeBlockAfterKeyword reader

    let private parseTypeString (typeName: string) (rawType: string) : bool * SchemaType =
        let parts = rawType.Split(' ', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
        if parts.Length = 0 then
            raise (LanguageParseException($"type '{typeName}': field type is required."))
        let optional, rem =
            if eqCI parts.[0] "optional" then
                true, parts.[1..]
            elif parts.[0].StartsWith('?') && parts.[0].Length > 1 then
                true, Array.append [| parts.[0].Substring(1) |] parts.[1..]
            else
                false, parts
        if rem.Length = 0 then
            raise (LanguageParseException($"type '{typeName}': field type is required."))
        elif eqCI rem.[0] "array" then
            if rem.Length < 3 then
                raise (LanguageParseException($"type '{typeName}': array requires element type and length."))
            match SchemaPrimitive.tryParseFieldKeyword rem.[1], Int32.TryParse rem.[2] with
            | Some elem, (true, len) when len > 0 ->
                optional, SchemaType.FixedArray(elem, len)
            | None, _ ->
                raise (LanguageParseException($"array element must be a primitive, not '{rem.[1]}'."))
            | _ ->
                raise (LanguageParseException("array requires a fixed positive integer length."))
        else
            let tName = rem.[0]
            let st =
                match SchemaPrimitive.tryParseFieldKeyword tName with
                | Some prim -> SchemaType.Primitive prim
                | None -> SchemaType.Named tName
            optional, st

    let private extractTrailingFieldMetadata (tokens: SyntaxToken[]) : string option * string option =
        let mutable format: string option = None
        let mutable label: string option = None
        let mutable i = 0
        while i < tokens.Length do
            if i + 1 < tokens.Length
               && tokens.[i].LexKind = TokenKind.Ident
               && eqCI tokens.[i].Text "as"
               && tokens.[i + 1].LexKind = TokenKind.String then
                label <- Some(Construct.unquote tokens.[i + 1].Text)
                i <- i + 2
            elif i + 2 < tokens.Length
                 && tokens.[i].LexKind = TokenKind.Ident
                 && tokens.[i + 1].LexKind = TokenKind.Eq then
                let k = tokens.[i].Text
                let v = Construct.unquote tokens.[i + 2].Text
                if eqCI k "format" then
                    format <- Some v
                elif eqCI k "label" then
                    label <- Some v
                i <- i + 3
            else
                i <- i + 1
        format, label

    let private typeTableDeclaration (typeName: string) (addField: RowFieldDef -> unit) : Construct.Declaration<RowFieldDef> =
        { Name = $"type '{typeName}'"
          Vocabulary = [ "name"; "id"; "field"; "type"; "optional"; "format"; "label"; "title" ]
          CellsToRow = fun m ->
              let fieldName =
                  Construct.tryCell m "name"
                  |> Option.orElse (Construct.tryCell m "id")
                  |> Option.orElse (Construct.tryCell m "field")
                  |> Option.defaultWith (fun () ->
                      raise (LanguageMissingMemberException("name", $"type '{typeName}' table row requires a 'name' (or 'id'/'field') cell.")))
              let rawType =
                  Construct.tryCell m "type"
                  |> Option.defaultWith (fun () ->
                      raise (LanguageMissingMemberException("type", $"type '{typeName}' field '{fieldName}' requires a 'type' cell.")))
              let optFromType, schemaType = parseTypeString typeName rawType
              let optFromCol = Construct.tryCell m "optional" |> Construct.tryParseBool |> Option.defaultValue false
              let fmt = Construct.tryCell m "format" |> Option.map Construct.unquote
              let lbl =
                  Construct.tryCell m "label"
                  |> Option.orElse (Construct.tryCell m "title")
                  |> Option.map Construct.unquote
              { Name = fieldName
                Type = schemaType
                Optional = optFromType || optFromCol
                Format = fmt
                Label = lbl }
          ConstructRow = addField }

    let projectTypesFromAstWithKeywords
        (alphabet: LanguageAlphabet)
        (typesUnitKeyword: string)
        (typeBlockKeyword: string)
        (root: SurfaceAstNode)
        : RowTypeDef[] =
        let unitId, unitNs, containerMembers =
            match root with
            | SurfaceAstNode.CompilationUnit cu ->
                let hasModule =
                    cu.Members
                    |> Array.exists (function SurfaceAstNode.ModuleDeclaration _ -> true | _ -> false)
                if hasModule then
                    let env = UnitGrammar.unwrap alphabet typesUnitKeyword root
                    env.Id, env.Namespace, env.Body
                else
                    "default", None, cu.Members
            | _ -> "default", None, SurfaceAst.members root

        let defs = ResizeArray<RowTypeDef>()

        for node in containerMembers do
            match node with
            | SurfaceAstNode.BlockDeclaration block ->
                match block.Opener with
                | BlockOpener.Named(kw, typeName) when eqCI kw typeBlockKeyword ->
                    let hasEnd =
                        block.Members
                        |> Array.exists (function
                            | SurfaceAstNode.EndBlock e when eqCI e.EndKeyword typeBlockKeyword ->
                                match e.EndId with
                                | Some endId when not (String.Equals(endId, typeName, StringComparison.Ordinal)) ->
                                    raise (LanguageParseException($"end {typeBlockKeyword} '{endId}' does not match {typeBlockKeyword} '{typeName}'.", e.Span.Start))
                                | _ -> true
                            | SurfaceAstNode.EndBlock e ->
                                raise (LanguageParseException($"{typeBlockKeyword} '{typeName}': unexpected 'end {e.EndKeyword}'.", e.Span.Start))
                            | _ -> false)

                    if not hasEnd then
                        raise (LanguageParseException($"{typeBlockKeyword} '{typeName}' requires 'end {typeBlockKeyword}'.", block.Span.Start))

                    let fields = ResizeArray<RowFieldDef>()

                    let tryProjectFieldLine (m: SurfaceAstNode) : (string * string) seq option =
                        let appendMeta (fmt: string option) (lbl: string option) (basePairs: (string * string) list) =
                            seq {
                                yield! basePairs
                                match fmt with Some f -> yield "format", f | None -> ()
                                match lbl with Some l -> yield "label", l | None -> ()
                            }

                        match m with
                        | SurfaceAstNode.TypeFieldDeclaration f ->
                            let fmt, lbl = extractTrailingFieldMetadata f.Tokens
                            Some(
                                appendMeta fmt lbl
                                    [ "name", f.FieldName
                                      "type", SchemaType.describe f.FieldType
                                      "optional", (if f.Optional then "true" else "false") ])
                        | SurfaceAstNode.PropertyAssignment p ->
                            let rawVal, lblFromAlias =
                                match p.Value with
                                | PropertyValueSyntax.Aliased(inner, title) -> inner.Text, Some title
                                | _ -> p.ValueText, None
                            let fmt, lblFromToks = extractTrailingFieldMetadata p.ValueTokens
                            Some(
                                appendMeta fmt (lblFromAlias |> Option.orElse lblFromToks)
                                    [ "name", p.Key
                                      "type", rawVal ])
                        | SurfaceAstNode.TableRowDeclaration _
                        | SurfaceAstNode.BlankLine _
                        | SurfaceAstNode.EndBlock _ -> None
                        | node when SurfaceAst.isTrivia node -> None
                        | other ->
                            let toks = SurfaceAst.tokens other
                            if toks.Length >= 3
                               && toks.[0].LexKind = TokenKind.Ident
                               && toks.[1].LexKind = TokenKind.Eq then
                                let fieldName = toks.[0].Text
                                let valueToks = toks.[2..]
                                let typeToks =
                                    valueToks
                                    |> Array.takeWhile (fun t ->
                                        not (t.LexKind = TokenKind.Ident
                                             && (eqCI t.Text "as" || eqCI t.Text "format" || eqCI t.Text "label")))
                                let rawType = typeToks |> Array.map (fun t -> t.Text) |> String.concat " "
                                let fmt, lbl = extractTrailingFieldMetadata valueToks
                                Some(
                                    appendMeta fmt lbl
                                        [ "name", fieldName
                                          "type", rawType ])
                            else
                                let lineText = toks |> Array.map (fun t -> t.Text) |> String.concat " "
                                raise (LanguageParseException($"{typeBlockKeyword} '{typeName}': invalid field declaration '{lineText}'.", (SurfaceAst.span other).Start))

                    Construct.projectAstWithLines
                        (typeTableDeclaration typeName fields.Add)
                        None
                        "name"
                        (Some tryProjectFieldLine)
                        block.Members

                    if fields.Count = 0 then
                        raise (LanguageParseException($"{typeBlockKeyword} '{typeName}' must declare at least one field.", block.Span.Start))

                    defs.Add({ Name = typeName; Fields = fields.ToArray() } |> RowTypeDef.withOrigin unitId unitNs)
                | _ ->
                    let headerText = block.Tokens |> Array.map (fun t -> t.Text) |> String.concat " "
                    raise (LanguageParseException($"Unexpected block '{headerText}' in {typesUnitKeyword} module.", block.Span.Start))
            | SurfaceAstNode.ClauseDeclaration c ->
                match c.Kind with
                | ClauseKind.NamespaceClause _ -> ()
                | _ ->
                    let lineText = c.Tokens |> Array.map (fun t -> t.Text) |> String.concat " "
                    raise (LanguageParseException($"Unexpected directive '{lineText}' in {typesUnitKeyword} module.", c.Span.Start))
            | SurfaceAstNode.ImportDeclaration _
            | SurfaceAstNode.BlankLine _
            | SurfaceAstNode.EndBlock _ -> ()
            | n when SurfaceAst.isTrivia n -> ()
            | other ->
                let lineText = SurfaceAst.tokens other |> Array.map (fun t -> t.Text) |> String.concat " "
                raise (LanguageParseException($"Unexpected statement '{lineText}' in {typesUnitKeyword} module.", (SurfaceAst.span other).Start))

        defs.ToArray()

    let projectTypesFromAst (alphabet: LanguageAlphabet) (root: SurfaceAstNode) : RowTypeDef[] =
        projectTypesFromAstWithKeywords alphabet "types" "type" root

    let tryProjectTypesFromAst (alphabet: LanguageAlphabet) (root: SurfaceAstNode) : RowTypeDef[] option =
        try
            let defs = projectTypesFromAst alphabet root
            if defs.Length > 0 then Some defs else None
        with :? LanguageParseException -> None

    let parseTypesModule (alphabet: LanguageAlphabet) (text: string) =
        if String.IsNullOrWhiteSpace text then invalidArg "text" "Types text is required."

        let tree =
            SurfaceSyntax.parseWithGrammars
                (Wave2LineGrammars.standard alphabet.ControlKeywords)
                alphabet
                text
        let defs = projectTypesFromAst alphabet tree.Root

        let catalog = TypeCatalog.ofDefinitions defs

        match TypeCatalog.validate catalog with
        | Result.Ok () -> ()
        | Result.Error errors -> raise (LanguageParseException(String.Join("; ", errors)))

        defs
