namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open Xunit
open FsCheck
open FsCheck.FSharp
open FsCheck.Xunit
open AIGuiders.Platform.Modeling.Language
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Document
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// Executable laws for L(Sigma) Wave 3: compiler pipeline, GrammarGraph, and IDE bridge.
module Wave3Properties =

    let private identChars = [ 'a' .. 'z' ] @ [ '0' .. '9' ] @ [ '_' ]

    let private genIdent : Gen<string> =
        gen {
            let! first = Gen.elements [ 'a' .. 'z' ]
            let! len = Gen.choose (2, 7)
            let! tail = Gen.arrayOfLength len (Gen.elements identChars)
            let s = string first + System.String(tail)
            return if LanguageAlphabet.isCoreKeyword s then "id_" + s else s
        }

    let private genAlpha = Gen.elements [ TestAlphabets.miniDash; TestAlphabets.miniGdl ]

    [<Property>]
    let ``LanguageCompiler compiles valid multi-unit in-memory projects with zero diagnostics`` () =
        let genCase =
            gen {
                let! alpha = genAlpha
                let! ns = genIdent
                let! typeName = genIdent
                let! fieldName = genIdent
                let! modId = genIdent
                let! consumerId = genIdent
                return alpha, ns, typeName, fieldName, modId, consumerId
            }

        Prop.forAll (Arb.fromGen genCase) (fun (alpha, ns, typeName, fieldName, modId, consumerId) ->
            let typesDoc =
                $"module types {modId}\nnamespace {ns}.Types\nimport types from Language.Std\n\ntype {typeName}\n    Date Day\n    string {fieldName}\nend type {typeName}\n"
            let consumerKw =
                if alpha.Name = TestAlphabets.miniDash.Name then "flow" else "topology"
            let consumerDoc =
                $"module {consumerKw} {consumerId}\nnamespace {ns}.App\nimport types from {ns}.Types\n\nports\n    input stream src: {typeName}\n    output stream dst: {typeName}\nend ports\n\nsrc -> dst\nend {consumerKw}\n"

            let opts = LanguageCompileOptions.defaultFor alpha
            let result =
                LanguageCompiler.compileInMemory
                    alpha
                    UnitProjectorRegistry.core
                    opts
                    [ ("types.ds", typesDoc); ("app.ds", consumerDoc) ]

            not result.HasErrors
            && result.Diagnostics.Length = 0
            && (TypeCatalog.tryGet result.TypeCatalog typeName |> Option.isSome)
            && (TypeCatalog.tryGet result.TypeCatalog "DateTime" |> Option.isSome))

    [<Property>]
    let ``LanguageServerBridge emits zero diagnostics and non-empty symbols for valid units`` () =
        let genDoc =
            gen {
                let! alpha = genAlpha
                let! modId = genIdent
                let! blkId = genIdent
                let! propKey = genIdent
                let! propVal = genIdent
                let modKw =
                    if alpha.Name = TestAlphabets.miniDash.Name then "flow" else "topology"
                let blkKw =
                    if alpha.Name = TestAlphabets.miniDash.Name then "card" else "route"
                let text =
                    $"module {modKw} {modId}\n{blkKw} {blkId}\n    {propKey} = \"{propVal}\"\nend {blkKw} {blkId}\nend {modKw}\n"
                return alpha, text
            }

        Prop.forAll (Arb.fromGen genDoc) (fun (alpha, text) ->
            let diags = LanguageServerBridge.diagnosticsForText alpha UnitProjectorRegistry.core "unit.ds" text
            let syms = LanguageServerBridge.documentSymbols alpha (Wave2LineGrammars.standard alpha.ControlKeywords) "unit.ds" text
            diags.Diagnostics.Length = 0
            && syms.Root.Children.Length = 1
            && syms.Root.Children.[0].Kind = "Module"
            && syms.Root.Children.[0].Children.Length = 1)

    [<Property>]
    let ``GrammarGraph expectedAt after 'module ' returns exactly Sigma module keywords`` () =
        Prop.forAll (Arb.fromGen genAlpha) (fun alpha ->
            let text = "module "
            let tree = SurfaceSyntax.parse alpha text
            let query = GrammarGraph.expectedAt alpha GrammarConfig.empty tree text.Length
            let labels =
                query.Expectations
                |> List.choose (function GrammarExpectation.Keyword(w, _) -> Some w | _ -> None)
                |> Set.ofList
            labels = alpha.ModuleKeywords)
