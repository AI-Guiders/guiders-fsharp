namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open Xunit
open FsCheck
open FsCheck.FSharp
open FsCheck.Xunit
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Formatting
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// Executable laws for L(Sigma) Wave 1 (GUIDERS-FSHARP-ADR-0010 / ADR-0012).
module Wave1Properties =

    // --- generators ---

    let private identChars = [ 'a' .. 'z' ] @ [ '0' .. '9' ] @ [ '_' ]

    let private genIdent : Gen<string> =
        gen {
            let! first = Gen.elements [ 'a' .. 'z' ]
            let! len = Gen.choose (2, 8)
            let! tail = Gen.arrayOfLength len (Gen.elements identChars)
            let s = string first + System.String(tail)
            return if LanguageAlphabet.isCoreKeyword s then "id_" + s else s
        }

    let private genAlphabet : Gen<LanguageAlphabet> =
        Gen.elements [ TestAlphabets.miniDash; TestAlphabets.miniGdl ]

    let private genPropValue (alpha: LanguageAlphabet) : Gen<string> =
        let baseGens =
            [ genIdent
              Gen.choose (0, 500) |> Gen.map string
              Gen.elements [ "true"; "false" ]
              genIdent |> Gen.map (fun s -> $"\"{s}\"") ]

        let literalGens =
            if alpha.Name = TestAlphabets.miniDash.Name then
                [ Gen.elements [ "#ff00aa"; "#0a0"; "-7d"; "UTC+3"; "Europe/Moscow" ] ]
            else
                []

        Gen.oneof (baseGens @ literalGens)

    let private genPropertyLine (alpha: LanguageAlphabet) : Gen<string> =
        gen {
            let! key = genIdent
            let! value = genPropValue alpha
            return $"{key} = {value}"
        }

    let private genTableBlock (alpha: LanguageAlphabet) : Gen<string list> =
        gen {
            let! anonKw = Gen.elements (Set.toList alpha.AnonymousBlockKeywords)
            let! col1 = genIdent
            let! col2 = genIdent
            let! v1 = genIdent
            let! v2 = genIdent
            return
                [ anonKw
                  $"| {col1} | {col2} |"
                  "|---|---|"
                  $"| {v1} | {v2} |"
                  $"end {anonKw}" ]
        }

    let private genDocumentFor (alpha: LanguageAlphabet) : Gen<string> =
        gen {
            let openModules =
                alpha.ModuleKeywords
                |> Set.filter (fun m ->
                    not (alpha.SuppressChildBlocksIn.Contains m)
                    && not (alpha.AllowedSubBlocksByContainer.ContainsKey m))
                |> Set.toList
            let! modKw = Gen.elements openModules
            let! modId = genIdent
            let! ns = genIdent
            let! importDef = Gen.elements (UnitManifest.definitions alpha.Units |> Array.toList)
            let! namedKw = Gen.elements (Set.toList alpha.NamedBlockKeywords)
            let! namedId = genIdent
            let! prop1 = genPropertyLine alpha
            let! prop2 = genPropertyLine alpha
            let! tableLines = genTableBlock alpha
            let! useBrace = ArbMap.defaults |> ArbMap.generate<bool>

            let namedBlockLines =
                if useBrace then
                    [ $"{namedKw} {namedId} {{"
                      $"    {prop1}"
                      $"    {prop2}"
                      "}" ]
                else
                    [ $"{namedKw} {namedId}"
                      $"    {prop1}"
                      $"    {prop2}"
                      $"end {namedKw} {namedId}" ]

            let allLines =
                [ $"module {modKw} {modId}"
                  $"import {importDef.Keyword} from {ns}"
                  "" ]
                @ namedBlockLines
                @ [ "" ]
                @ tableLines
                @ [ $"end {modKw}" ]

            return String.Join("\n", allLines) + "\n"
        }

    // --- 1. Operator algebra laws ---

    [<Property>]
    let ``Operator algebra: n-dash flowArrow round-trips through token kind`` (PositiveInt n) =
        let dashes = (n % 8) + 1
        let op = Operator.flowArrowOfDashCount dashes
        let formatted = Operator.format op
        let kindOpt = Operator.tryToTokenKind op
        let roundTripped = kindOpt |> Option.bind (fun k -> Operator.tryOfToken k formatted)
        Operator.isFlowArrow op
        && formatted = System.String('-', dashes) + ">"
        && kindOpt = Some TokenKind.FlowArrow
        && roundTripped = Some op

    // --- 2. Lexing span invariants across both alphabets ---

    [<Property>]
    let ``Lexer spans are valid and monotonic across independent alphabets`` () =
        Prop.forAll (Arb.fromGen genAlphabet) (fun alpha ->
            Prop.forAll (Arb.fromGen (genDocumentFor alpha)) (fun doc ->
                let tokens = Lexer.tokenize alpha doc
                let nonEof =
                    tokens
                    |> Seq.filter (fun t -> t.Kind <> TokenKind.Eof)
                    |> Seq.toList

                let validBounds =
                    nonEof
                    |> List.forall (fun t ->
                        t.Start >= 0 && t.Length >= 0 && t.Start + t.Length <= doc.Length)

                let monotonic =
                    nonEof
                    |> List.pairwise
                    |> List.forall (fun (a, b) -> a.Start <= b.Start)

                validBounds && monotonic))

    // --- 3. Alphabet isolation ---

    [<Fact>]
    let ``Keywords and domain literals are strictly isolated per Sigma`` () =
        let dashDoc = "module dashboard main\ncard c1\n    color = #ff00aa\n    tz = Europe/Moscow\nend card\nend dashboard\n"
        let gdlDoc = "module deck main\nslot s1\n    target = alpha\nend slot\nend deck\n"

        // GDL keywords are plain identifiers under Dash alphabet
        let gdlUnderDash = SyntaxClassifier.classify TestAlphabets.miniDash gdlDoc
        let deckTokUnderDash = gdlUnderDash |> Seq.find (fun s -> gdlDoc.Substring(s.Start, s.Length) = "deck")
        let slotTokUnderDash = gdlUnderDash |> Seq.find (fun s -> gdlDoc.Substring(s.Start, s.Length) = "slot")
        Assert.Equal(LanguageSyntaxKind.Identifier, deckTokUnderDash.Kind)
        Assert.Equal(LanguageSyntaxKind.Identifier, slotTokUnderDash.Kind)

        // Dash keywords are plain identifiers under GDL alphabet
        let dashUnderGdl = SyntaxClassifier.classify TestAlphabets.miniGdl "module deck m\n    card = dashboard\n"
        let cardTokUnderGdl = dashUnderGdl |> Seq.find (fun s -> s.Start = 18)
        Assert.Equal(LanguageSyntaxKind.Identifier, cardTokUnderGdl.Kind)

        // HexColor / IanaZone / TimeShift / RelativeDay active in miniDash, inactive in miniGdl
        let dashTree = SurfaceSyntax.parse TestAlphabets.miniDash dashDoc
        let cardProps =
            SurfaceAst.descendants dashTree.Root
            |> Seq.choose (function SurfaceAstNode.PropertyAssignment p -> Some(p.Key, p.Value) | _ -> None)
            |> Map.ofSeq
        Assert.Equal(PropertyValueSyntax.DomainLiteral("HexColor", "#ff00aa"), cardProps.["color"])
        Assert.Equal(PropertyValueSyntax.DomainLiteral("IanaZone", "Europe/Moscow"), cardProps.["tz"])

        // `#` has no prefix literal classifier in miniGdl -> cleanly rejects with UnexpectedToken
        Assert.Throws<LanguageUnexpectedTokenException>(fun () ->
            Lexer.tokenize TestAlphabets.miniGdl "color = #ff00aa" |> ignore)
        |> ignore

        // `Europe/Moscow` in miniGdl lexes as Ident + Slash + Ident (not IanaZone)
        let gdlSlashTokens =
            Lexer.tokenize TestAlphabets.miniGdl "Europe/Moscow"
            |> Seq.map (fun t -> t.Kind)
            |> Seq.toList
        Assert.Equal<TokenKind list>(
            [ TokenKind.Ident; TokenKind.Slash; TokenKind.Ident; TokenKind.Eof ],
            gdlSlashTokens)

    // --- 4. Span containment & RuleChecks across both alphabets ---

    [<Property>]
    let ``SurfaceSyntax preserves span containment and balanced documents have zero findings`` () =
        Prop.forAll (Arb.fromGen genAlphabet) (fun alpha ->
            Prop.forAll (Arb.fromGen (genDocumentFor alpha)) (fun doc ->
                let tree = SurfaceSyntax.parse alpha doc
                let findings = RuleChecks.findings alpha tree.Root

                let rec spansContained (node: SurfaceAstNode) =
                    let parentSpan = SurfaceAst.span node
                    SurfaceAst.members node
                    |> Array.forall (fun child ->
                        let cs = SurfaceAst.span child
                        parentSpan.Start <= cs.Start
                        && cs.End <= parentSpan.End
                        && spansContained child)

                findings.IsEmpty && spansContained tree.Root))

    [<Fact>]
    let ``RuleChecks detects unclosed, mismatched, extra end, and import-after-code`` () =
        let unclosed = "module deck d1\nslot s1\n    target = a\n"
        let f1 = (SurfaceSyntax.parse TestAlphabets.miniGdl unclosed).Root |> RuleChecks.findings TestAlphabets.miniGdl
        Assert.Contains(f1, fun f -> f.Rule = LanguageRule.UnclosedBlock)

        let mismatched = "module deck d1\nslot s1\n    target = a\nend route\n"
        let f2 = (SurfaceSyntax.parse TestAlphabets.miniGdl mismatched).Root |> RuleChecks.findings TestAlphabets.miniGdl
        Assert.Contains(f2, fun f -> f.Rule = LanguageRule.MismatchedEndKeyword)

        let extraEnd = "module deck d1\nend slot\n"
        let f3 = (SurfaceSyntax.parse TestAlphabets.miniGdl extraEnd).Root |> RuleChecks.findings TestAlphabets.miniGdl
        Assert.Contains(f3, fun f -> f.Rule = LanguageRule.ExtraEndBlock)

        let importLate = "module deck d1\nslot s1\n    target = a\nend slot\nimport catalogs from Foo\n"
        let f4 = (SurfaceSyntax.parse TestAlphabets.miniGdl importLate).Root |> RuleChecks.findings TestAlphabets.miniGdl
        Assert.Contains(f4, fun f -> f.Rule = LanguageRule.ImportAfterCode)

    // --- 5. BlockFormatter idempotence & outline preservation ---

    [<Property>]
    let ``BlockFormatter is idempotent and preserves structural outline across alphabets`` () =
        Prop.forAll (Arb.fromGen genAlphabet) (fun alpha ->
            Prop.forAll (Arb.fromGen (genDocumentFor alpha)) (fun doc ->
                let opts = FormatOptions.defaultOptions
                let once = BlockFormatter.format alpha doc opts
                let twice = BlockFormatter.format alpha once opts
                let origOutline = SurfaceAst.outline (SurfaceSyntax.parse alpha doc).Root
                let fmtOutline = SurfaceAst.outline (SurfaceSyntax.parse alpha once).Root
                once = twice && origOutline = fmtOutline))

    // --- 6. AstPrinter synthesis round-trip ---

    [<Fact>]
    let ``AstPrinter synthesizes module and block that round-trip through SurfaceSyntax`` () =
        let mutable counter = 0L
        let nextId () =
            counter <- counter + 1L
            NodeId.mint (NumericId.ofCounter counter)

        for alpha in [ TestAlphabets.miniDash; TestAlphabets.miniGdl ] do
            let modKw = alpha.ModuleKeywords |> Seq.head
            let blkKw = alpha.NamedBlockKeywords |> Seq.head
            let propNode =
                AstPrinter.synthesizeProperty
                    nextId
                    "title"
                    [| AstPrinter.stringLit "Hello" |]
                    (PropertyValueSyntax.StringLiteral "Hello")
            let blkNode =
                AstPrinter.synthesizeBlock
                    alpha
                    nextId
                    (BlockOpener.Named(blkKw, "item_1"))
                    [| propNode |]
                    true
            let modNode =
                AstPrinter.synthesizeModule alpha nextId modKw "unit_1" [| blkNode |]
            let unitNode =
                SurfaceAstNode.CompilationUnit
                    { Id = nextId ()
                      Span = TextSpan.Create 0 0
                      Members = [| modNode |] }

            let printed = AstPrinter.print unitNode FormatOptions.defaultOptions
            let reparsed = SurfaceSyntax.parse alpha printed
            let findings = RuleChecks.findings alpha reparsed.Root
            Assert.Empty(findings)
            Assert.Equal(SurfaceAst.outline unitNode, SurfaceAst.outline reparsed.Root)

    [<Fact>]
    let ``CompositeBlockHeaders and AllowedSubBlocksByContainer obey Sigma`` () =
        let layoutDoc = "module layout l1\nlayout grid\n    columns = 2\nend grid\nend layout\n"
        let t1 = SurfaceSyntax.parse TestAlphabets.miniDash layoutDoc
        Assert.Empty(RuleChecks.findings TestAlphabets.miniDash t1.Root)
        let blocks1 =
            SurfaceAst.descendants t1.Root
            |> Seq.choose (function SurfaceAstNode.BlockDeclaration b -> Some b.Opener.Keyword | _ -> None)
            |> Seq.toList
        Assert.Equal<string list>([ "grid" ], blocks1)

        let gdlDoc = "module deck d1\ncommand bind\n    gesture = ctrl_k\nend bindings\nend deck\n"
        let t2 = SurfaceSyntax.parse TestAlphabets.miniGdl gdlDoc
        Assert.Empty(RuleChecks.findings TestAlphabets.miniGdl t2.Root)
        let blocks2 =
            SurfaceAst.descendants t2.Root
            |> Seq.choose (function SurfaceAstNode.BlockDeclaration b -> Some b.Opener.Keyword | _ -> None)
            |> Seq.toList
        Assert.Equal<string list>([ "bindings" ], blocks2)
