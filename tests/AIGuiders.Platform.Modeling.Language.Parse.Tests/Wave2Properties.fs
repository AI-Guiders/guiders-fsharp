namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open System.Collections.Generic
open Xunit
open FsCheck
open FsCheck.FSharp
open FsCheck.Xunit
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.DataFlow
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax
open AIGuiders.Platform.Modeling.Language.Parse.Types

/// Executable laws for L(Sigma) Wave 2: tables, constructs, properties, ports, flow links, types.
module Wave2Properties =

    type private RouteRow =
        { Id: string
          Target: string
          Weight: int }

    let private identChars = [ 'a' .. 'z' ] @ [ '0' .. '9' ] @ [ '_' ]

    let private genIdent : Gen<string> =
        gen {
            let! first = Gen.elements [ 'a' .. 'z' ]
            let! len = Gen.choose (2, 7)
            let! tail = Gen.arrayOfLength len (Gen.elements identChars)
            let s = string first + System.String(tail)
            return
                if LanguageAlphabet.isCoreKeyword s || s = "route" || s = "type" || s = "ports" || s = "end" then
                    "id_" + s
                else
                    s
        }

    let private makeRouteDecl (sink: ResizeArray<RouteRow>) : Construct.Declaration<RouteRow> =
        { Name = "route"
          Vocabulary = [ "id"; "target"; "weight" ]
          CellsToRow = fun m ->
              { Id = Construct.requireCell m "route" "?" "id" |> Construct.unquote
                Target = Construct.requireCell m "route" "?" "target" |> Construct.unquote
                Weight = Construct.tryCell m "weight" |> Construct.tryParseInt |> Option.defaultValue 0 }
          ConstructRow = sink.Add }

    // --- 1. TableLiteral invariant ---

    [<Property>]
    let ``TableLiteral.parseRows produces identical maps with or without separator rows`` () =
        let genRowPair =
            gen {
                let! k1 = genIdent
                let! k2 = genIdent
                let! v1 = genIdent
                let! v2 = Gen.choose (1, 999) |> Gen.map string
                return k1, k2, v1, v2
            }

        Prop.forAll (Arb.fromGen genRowPair) (fun (k1, k2, v1, v2) ->
            let k2Distinct = if k1 = k2 then k2 + "_b" else k2
            let header = $"| {k1} | {k2Distinct} |"
            let sep = "|---|---|"
            let data = $"| {v1} | {v2} |"
            let withoutSep = TableLiteral.parseRows [ header; data ]
            let withSep = TableLiteral.parseRows [ header; sep; data ]
            withoutSep = withSep
            && withoutSep.Length = 1
            && withoutSep.[0].[k1] = v1
            && withoutSep.[0].[k2Distinct] = v2)

    // --- 2. Construct multi-form equivalence across both alphabets ---

    [<Property>]
    let ``Construct produces identical domain rows from TableForm, BlockForm, and DottedForm`` () =
        let genSpec =
            gen {
                let! alpha = Gen.elements [ TestAlphabets.miniDash; TestAlphabets.miniGdl ]
                let! id1 = genIdent
                let! id2Raw = genIdent
                let id2 = if id1 = id2Raw then id2Raw + "_2" else id2Raw
                let! t1 = genIdent
                let! t2 = genIdent
                let! w1 = Gen.choose (1, 100)
                let! w2 = Gen.choose (1, 100)
                return alpha, [ (id1, t1, w1); (id2, t2, w2) ]
            }

        Prop.forAll (Arb.fromGen genSpec) (fun (alpha, items) ->
            let modKw =
                if alpha.Name = TestAlphabets.miniDash.Name then "flow" else "topology"
            let blockKw =
                if alpha.Name = TestAlphabets.miniDash.Name then "card" else "route"

            let tableDoc =
                let rows =
                    items
                    |> List.map (fun (id, t, w) -> $"| {id} | {t} | {w} |")
                String.Join("\n", [ $"module {modKw} c_tbl"; "| id | target | weight |" ] @ rows @ [ $"end {modKw}" ])

            let blockDoc =
                let blocks =
                    items
                    |> List.collect (fun (id, t, w) ->
                        [ $"{blockKw} {id}"; $"    target = \"{t}\""; $"    weight = {w}"; $"end {blockKw} {id}" ])
                String.Join("\n", [ $"module {modKw} c_blk" ] @ blocks @ [ $"end {modKw}" ])

            let dottedDoc =
                let props =
                    items
                    |> List.collect (fun (id, t, w) ->
                        [ $"{id}.target = \"{t}\""; $"{id}.weight = {w}" ])
                String.Join("\n", [ $"module {modKw} c_dot" ] @ props @ [ $"end {modKw}" ])

            let parseRows (doc: string) (blkKw: string option) =
                let sink = ResizeArray<RouteRow>()
                UnitGrammar.parseUnit alpha modKw (fun env ->
                    Construct.projectAst (makeRouteDecl sink) blkKw "id" env.Body) doc
                sink |> Seq.sortBy (fun r -> r.Id) |> Seq.toList

            let fromTable = parseRows tableDoc None
            let fromBlocks = parseRows blockDoc (Some blockKw)
            let fromDotted = parseRows dottedDoc None
            fromTable.Length = 2 && fromTable = fromBlocks && fromBlocks = fromDotted)

    // --- 3. FlowLink AST projection across both alphabets ---

    [<Property>]
    let ``FlowLinkParser projects arrow links with optional ports identically across alphabets`` () =
        let genEdge =
            gen {
                let! alpha = Gen.elements [ TestAlphabets.miniDash; TestAlphabets.miniGdl ]
                let! pNode = genIdent
                let! cNode = genIdent
                let! pPort = Gen.elements [ None; Some "out_p" ]
                let! cPort = Gen.elements [ None; Some "in_p" ]
                return alpha, pNode, pPort, cNode, cPort
            }

        Prop.forAll (Arb.fromGen genEdge) (fun (alpha, pNode, pPort, cNode, cPort) ->
            let modKw =
                if alpha.Name = TestAlphabets.miniDash.Name then "flow" else "topology"
            let left =
                match pPort with
                | Some p -> $"{pNode} [{p}]"
                | None -> pNode
            let right =
                match cPort with
                | Some p -> $"[{p}] {cNode}"
                | None -> cNode
            let doc = $"module {modKw} f1\n{left} -> {right}\nend {modKw}\n"
            let projected =
                UnitGrammar.parseUnit alpha modKw (fun env ->
                    FlowLinkParser.tryProjectLinksFromAst env.Body) doc
            match projected with
            | Some [ link ] ->
                link.FromNode = pNode
                && link.FromPort = pPort
                && link.ToNode = cNode
                && link.ToPort = cPort
            | _ -> false)

    // --- 4. TypeProjector surface vs table equivalence ---

    [<Property>]
    let ``TypeProjector yields identical RowTypeDef for field lines and table rows`` () =
        let genTypeSpec =
            gen {
                let! alpha = Gen.elements [ TestAlphabets.miniDash; TestAlphabets.miniGdl ]
                let! typeName = genIdent
                let! f1 = genIdent
                let! f2Raw = genIdent
                let f2 = if f1 = f2Raw then f2Raw + "_2" else f2Raw
                let! prim1 = Gen.elements [ "int"; "string"; "bool"; "decimal" ]
                let! prim2 = Gen.elements [ "int"; "string"; "date" ]
                let! opt2 = ArbMap.defaults |> ArbMap.generate<bool>
                return alpha, typeName, f1, prim1, f2, prim2, opt2
            }

        Prop.forAll (Arb.fromGen genTypeSpec) (fun (alpha, typeName, f1, prim1, f2, prim2, opt2) ->
            let optPrefix = if opt2 then "optional " else ""
            let optFlag = if opt2 then "true" else "false"
            let lineDoc =
                $"module types t_line\ntype {typeName}\n    {prim1} {f1}\n    {optPrefix}{prim2} {f2}\nend type {typeName}\n"
            let tableDoc =
                $"module types t_tbl\ntype {typeName}\n| name | type | optional |\n| {f1} | {prim1} | false |\n| {f2} | {prim2} | {optFlag} |\nend type {typeName}\n"

            let d1 = TypeProjector.parseTypesModule alpha lineDoc
            let d2 = TypeProjector.parseTypesModule alpha tableDoc
            d1.Length = 1
            && d2.Length = 1
            && TypeCatalog.rowTypesStructurallyEqual d1.[0] d2.[0])

    // --- 5. PropertyBlockParser schema enforcement ---

    [<Property>]
    let ``PropertyBlockParser projects typed properties and rejects unknown keys when closed`` () =
        let genProps =
            gen {
                let! alpha = Gen.elements [ TestAlphabets.miniDash; TestAlphabets.miniGdl ]
                let! title = genIdent
                let! preset = genIdent
                return alpha, title, preset
            }

        Prop.forAll (Arb.fromGen genProps) (fun (alpha, title, preset) ->
            let modKw =
                if alpha.Name = TestAlphabets.miniDash.Name then "flow" else "topology"
            let blkKw =
                if alpha.Name = TestAlphabets.miniDash.Name then "card" else "slot"
            let doc =
                $"module {modKw} p1\n{blkKw} item1\n    use {preset}\n    title = \"{title}\"\n    weight = 5\nend {blkKw} item1\nend {modKw}\n"
            let schema =
                [ PropertySchemas.spec "use" PropertySchemas.Scalar
                  PropertySchemas.spec "title" PropertySchemas.String
                  PropertySchemas.spec "weight" PropertySchemas.Scalar ]
            let props =
                UnitGrammar.parseUnit alpha modKw (fun env ->
                    PropertyBlockParser.projectPropertiesFromAst env.View.Blocks.[0].Members schema blkKw false) doc

            let badDoc =
                $"module {modKw} p2\n{blkKw} item1\n    unknown_prop = 1\nend {blkKw} item1\nend {modKw}\n"
            let threw =
                try
                    UnitGrammar.parseUnit alpha modKw (fun env ->
                        PropertyBlockParser.projectPropertiesFromAst env.View.Blocks.[0].Members schema blkKw false |> ignore) badDoc
                    false
                with :? LanguageUnknownPropertyException -> true

            props.["title"] = title && props.["use"] = preset && props.["weight"] = "5" && threw)
