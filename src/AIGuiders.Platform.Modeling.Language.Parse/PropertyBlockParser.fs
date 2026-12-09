namespace AIGuiders.Platform.Modeling.Language.Parse

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// Schema-driven property blocks for fragment parsers.
module PropertyBlockParser =

    type PropertyValueType = PropertySchemas.PropertyValueType
    type PropertySpec = PropertySchemas.PropertySpec

    let resolveEndKind blockName = PropertySchemas.resolveEndKind blockName

    let readPropertyEntry =
        MemberGrammar.readPropertyEntry

    let parseWithEndKind
        (reader: TokenReader)
        (schema: PropertySpec list)
        blockName
        endKind
        allowExtensionProperties
        allowQuotedKeys
        (endId: string option)
        : Dictionary<string, string>
        =
        BlockGrammar.parseKeywordContainer
            reader
            endKind
            blockName
            [ BlockGrammar.SchemaProperties(schema, allowExtensionProperties, allowQuotedKeys) ]
            endId

    let parse (reader: TokenReader) (schema: PropertySpec list) blockName allowExtensionProperties allowQuotedKeys =
        let endKind = resolveEndKind blockName
        parseWithEndKind reader schema blockName endKind allowExtensionProperties allowQuotedKeys None

    let private unwrapQuotes (raw: string) = PipeTable.unquote raw

    /// <summary>Project property values from typed PropertyAssignment and `use` ClauseDeclaration members.</summary>
    let projectPropertiesFromAst
        (members: SurfaceAstNode[])
        (schema: PropertySpec list)
        (blockName: string)
        allowExtensionProperties
        : Dictionary<string, string> =
        let specs = Dictionary<string, PropertySpec>(StringComparer.OrdinalIgnoreCase)
        for s in schema do
            specs.[s.Name] <- s

        let values = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        let tableRows = ResizeArray<string[] * int>()

        for memberNode in members do
            match memberNode with
            | SurfaceAstNode.TableRowDeclaration r ->
                tableRows.Add(r.Cells, r.Span.Start)
            | SurfaceAstNode.PropertyAssignment p ->
                match specs.TryGetValue p.Key with
                | true, spec ->
                    match spec.ValueType with
                    | PropertyValueType.String ->
                        if p.ValueTokens.Length = 1 && p.ValueTokens.[0].LexKind = TokenKind.String then
                            values.[p.Key] <- unwrapQuotes p.ValueText
                        else
                            raise (LanguageInvalidValueException($"Property '{p.Key}' in {blockName} requires a string literal.", p.Key, p.Span.Start))
                    | PropertyValueType.Scalar ->
                        if p.ValueTokens.Length = 1 then
                            values.[p.Key] <- unwrapQuotes p.ValueText
                        else
                            raise (LanguageInvalidValueException($"Property '{p.Key}' in {blockName} requires a scalar value.", p.Key, p.Span.Start))
                    | PropertyValueType.CommaList ->
                        match p.Value with
                        | PropertyValueSyntax.CommaList items ->
                            values.[p.Key] <- String.Join(", ", items |> Array.map (fun i -> i.Text))
                        | _ ->
                            values.[p.Key] <- PipeTable.normalizeCommaSpacing p.ValueText
                    | PropertyValueType.RestOfLine
                    | PropertyValueType.DateRange
                    | PropertyValueType.QualifiedName ->
                        values.[p.Key] <- unwrapQuotes p.ValueText
                    | PropertyValueType.ColumnBinding ->
                        match p.Value with
                        | PropertyValueSyntax.Aliased(inner, title) ->
                            values.[p.Key] <- unwrapQuotes inner.Text
                            values.[p.Key + "_as"] <- title
                        | _ ->
                            values.[p.Key] <- unwrapQuotes p.ValueText
                | false, _ ->
                    if allowExtensionProperties && not (p.Key.EndsWith("_as", StringComparison.OrdinalIgnoreCase)) then
                        values.[p.Key] <- unwrapQuotes p.ValueText
                    else
                        raise (LanguageUnknownPropertyException(p.Key, $"Unknown property '{p.Key}' in {blockName} block.", p.Span.Start))
            | SurfaceAstNode.ClauseDeclaration c ->
                match c.Kind with
                | ClauseKind.NamespaceClause _ -> ()
                | ClauseKind.UsePresetClause preset when specs.ContainsKey "use" ->
                    values.["use"] <- preset
                | ClauseKind.DirectiveClause("use", [| preset |]) when specs.ContainsKey "use" ->
                    values.["use"] <- preset
                | _ ->
                    let lineText = c.Tokens |> Array.map (fun t -> t.Text) |> String.concat " "
                    raise (LanguageUnexpectedStatementException($"Unexpected directive '{lineText}' in {blockName} block.", c.Span.Start))
            | SurfaceAstNode.ImportDeclaration _
            | SurfaceAstNode.BlankLine _
            | SurfaceAstNode.EndBlock _ -> ()
            | node when SurfaceAst.isTrivia node -> ()
            | other ->
                let lineText = SurfaceAst.tokens other |> Array.map (fun t -> t.Text) |> String.concat " "
                raise (LanguageUnexpectedStatementException($"Unexpected statement '{lineText}' in {blockName} block.", (SurfaceAst.span other).Start))

        if tableRows.Count > 0 then
            let rawRows = tableRows |> Seq.map fst |> Seq.toArray
            let spanStart = snd tableRows.[0]
            BlockGrammar.applySchemaTableRows rawRows specs allowExtensionProperties blockName values spanStart

        values

    let tryProjectPropertiesFromAst
        (members: SurfaceAstNode[])
        (schema: PropertySpec list)
        allowExtensionProperties
        : Dictionary<string, string> option =
        try
            Some(projectPropertiesFromAst members schema "property" allowExtensionProperties)
        with :? LanguageParseException -> None

    let parseFlatProperties (reader: TokenReader) (schema: PropertySpec list) context allowExtensionProperties allowQuotedKeys =
        let specs =
            schema
            |> List.map (fun s -> s.Name, s)
            |> dict

        let values = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)

        while not reader.IsEof do
            reader.SkipNewlines()
            if reader.IsEof then ()
            else
                while not (reader.IsAt TokenKind.Newline) && not reader.IsEof do
                    MemberGrammar.readPropertyEntry reader specs allowExtensionProperties allowQuotedKeys context values
                reader.SkipNewlines()

        values

    let parseCommaListBlock (reader: TokenReader) endKind blockName =
        BlockSyntax.beginBlock reader
        reader.SkipNewlines()
        let names = ResizeArray<string>()

        while not (BlockSyntax.isBlockEnd reader endKind None) && not reader.IsEof do
            reader.SkipNewlines()
            if BlockSyntax.isBlockEnd reader endKind None then ()
            else
                names.Add(reader.ReadIdent())
                reader.SkipNewlines()
                if reader.CurrentKind = TokenKind.Comma then reader.Advance()

        reader.SkipNewlines()
        BlockSyntax.expectBlockEnd reader endKind None

        if names.Count = 0 then
            raise (LanguageParseException($"{blockName} block requires at least one name."))

        names :> IReadOnlyList<_>

    let parseIdentListBlock (reader: TokenReader) endKind blockName =
        parseCommaListBlock reader endKind blockName

    let parseStringMapBlock (reader: TokenReader) endKind blockName =
        MemberGrammar.parseStringMapBlock reader endKind blockName (fun r -> r.ReadString())

    let private readTitleToken (reader: TokenReader) =
        match reader.CurrentKind with
        | TokenKind.String -> reader.ReadString()
        | TokenKind.Ident -> reader.ReadIdent()
        | _ -> raise (reader.Unexpected "title")

    let parseTitleListBlock (reader: TokenReader) endKind blockName =
        BlockSyntax.beginBlock reader
        reader.SkipNewlines()
        let titles = ResizeArray<string>()

        while not (BlockSyntax.isBlockEnd reader endKind None) && not reader.IsEof do
            reader.SkipNewlines()
            if BlockSyntax.isBlockEnd reader endKind None then ()
            else
                titles.Add(readTitleToken reader)
                reader.SkipNewlines()
                if reader.CurrentKind = TokenKind.Comma then reader.Advance()

        reader.SkipNewlines()
        BlockSyntax.expectBlockEnd reader endKind None

        if titles.Count = 0 then
            raise (LanguageParseException($"{blockName} block requires at least one title."))

        titles :> IReadOnlyList<_>
