namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.DataFlow
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax
open AIGuiders.Platform.Modeling.Language.Parse.Types

[<RequireQualifiedAccess>]
type UnitCompileRole =
    | Declaration
    | Consumer
    | Root

type UnitProjectionContext =
    { Alphabet: LanguageAlphabet
      Path: string
      Text: string
      Envelope: UnitGrammar.UnitEnvelope
      ProjectRoot: string option
      ResolvedImports: ResolvedImportUnit[] }

type UnitPluginDescriptor =
    { KindKeyword: string
      Role: UnitCompileRole
      Project: UnitProjectionContext -> obj }

type BlockValidatorDescriptor =
    { BlockKeyword: string
      Validate: BlockDeclarationSyntax -> unit }

type RegistryDocument =
    { Id: string
      Namespace: string option
      Columns: string[]
      Rows: Map<string, string>[] }

module RegistryProjector =

    let projectEnvelope (env: UnitGrammar.UnitEnvelope) : RegistryDocument =
        let rawRows =
            env.View.TableRows
            |> Array.map (fun r -> r.Cells)

        let columns, dataRows =
            match Array.toList rawRows with
            | [] -> [||], []
            | header :: rest ->
                let keys = header |> Array.map (fun h -> h.Trim().ToLowerInvariant())
                let maps =
                    rest
                    |> List.filter (fun cells -> not (TableLiteral.isSeparator cells))
                    |> List.map (fun cells ->
                        [ for i in 0 .. (min (cells.Length - 1) (keys.Length - 1)) do
                            if keys.[i].Length > 0 then
                                yield keys.[i], cells.[i].Trim() ]
                        |> Map.ofList)
                keys, maps

        { Id = env.Id
          Namespace = env.Namespace
          Columns = columns
          Rows = Array.ofList dataRows }

type TextBinding =
    { Target: LanguageObjectRef
      Label: string }

type TextsDocument =
    { Id: string
      Namespace: string option
      Language: string option
      Bindings: TextBinding[] }

module TextsProjector =

    let private entryDeclaration (alphabet: LanguageAlphabet) (addBinding: TextBinding -> unit) : Construct.Declaration<TextBinding> =
        let cellsToBinding (m: Map<string, string>) : TextBinding =
            let rawTarget =
                Construct.tryCell m "target"
                |> Option.orElse (Construct.tryCell m "id")
                |> Option.orElse (Construct.tryCell m "key")
                |> Option.map Construct.unquote
                |> Option.defaultWith (fun () ->
                    raise (LanguageMissingMemberException("target", "texts table row requires a 'target' (or 'id') cell.")))

            let label =
                Construct.tryCell m "label"
                |> Option.orElse (Construct.tryCell m "title")
                |> Option.orElse (Construct.tryCell m "text")
                |> Option.orElse (Construct.tryCell m "value")
                |> Option.map Construct.unquote
                |> Option.defaultValue ""

            { Target = LanguageObjectRef.parseWith alphabet rawTarget
              Label = label }

        { Name = "texts"
          Vocabulary = [ "target"; "id"; "key"; "label"; "title"; "text"; "value" ]
          CellsToRow = cellsToBinding
          ConstructRow = addBinding }

    let projectEnvelopeWith (alphabet: LanguageAlphabet) (env: UnitGrammar.UnitEnvelope) : TextsDocument =
        let bindings = ResizeArray<TextBinding>()
        let mutable language: string option = None

        Construct.projectAst (entryDeclaration alphabet bindings.Add) None "target" env.Body

        for p in env.View.Properties do
            let k = p.Key.Trim()
            let v = Construct.unquote p.ValueText
            if String.Equals(k, "language", StringComparison.OrdinalIgnoreCase)
               || String.Equals(k, "culture", StringComparison.OrdinalIgnoreCase) then
                language <- Some v
            else
                bindings.Add { Target = LanguageObjectRef.ofDotSyntaxWith alphabet p.KeyPath; Label = v }

        { Id = env.Id
          Namespace = env.Namespace
          Language = language
          Bindings = bindings.ToArray() }

    let projectEnvelope (env: UnitGrammar.UnitEnvelope) : TextsDocument =
        projectEnvelopeWith (LanguageAlphabet.empty "texts") env

/// <summary>Per-language registry of unit projector plugins and block validators parameterized by Sigma.</summary>
type UnitProjectorRegistry(descriptors: UnitPluginDescriptor seq, blockValidators: BlockValidatorDescriptor seq) =

    let map = Dictionary<string, UnitPluginDescriptor>(StringComparer.OrdinalIgnoreCase)
    let validators = Dictionary<string, BlockValidatorDescriptor>(StringComparer.OrdinalIgnoreCase)

    do
        for d in descriptors do
            map.[d.KindKeyword.Trim()] <- d
        for v in blockValidators do
            validators.[v.BlockKeyword.Trim()] <- v

    new(descriptors: UnitPluginDescriptor seq) = UnitProjectorRegistry(descriptors, [])

    member _.TryResolve(kindKeyword: string) : UnitPluginDescriptor option =
        if String.IsNullOrWhiteSpace kindKeyword then
            None
        else
            match map.TryGetValue(kindKeyword.Trim()) with
            | true, d -> Some d
            | false, _ -> None

    member _.TryResolveBlockValidator(blockKeyword: string) : BlockValidatorDescriptor option =
        if String.IsNullOrWhiteSpace blockKeyword then
            None
        else
            match validators.TryGetValue(blockKeyword.Trim()) with
            | true, v -> Some v
            | false, _ -> None

    member _.RegisteredKinds() : string list =
        map.Keys |> Seq.sort |> Seq.toList

    member _.WithPlugin(descriptor: UnitPluginDescriptor) : UnitProjectorRegistry =
        let next = ResizeArray<UnitPluginDescriptor>(map.Values)
        next.Add descriptor
        UnitProjectorRegistry(next, validators.Values)

    member _.WithBlockValidator(validator: BlockValidatorDescriptor) : UnitProjectorRegistry =
        let next = ResizeArray<BlockValidatorDescriptor>(validators.Values)
        next.Add validator
        UnitProjectorRegistry(map.Values, next)

module UnitProjectorRegistry =

    let empty = UnitProjectorRegistry([], [])

    let core : UnitProjectorRegistry =
        UnitProjectorRegistry(
            [ { KindKeyword = "registry"
                Role = UnitCompileRole.Declaration
                Project = fun ctx -> box (RegistryProjector.projectEnvelope ctx.Envelope) }
              { KindKeyword = "texts"
                Role = UnitCompileRole.Declaration
                Project = fun ctx -> box (TextsProjector.projectEnvelopeWith ctx.Alphabet ctx.Envelope) }
              { KindKeyword = "types"
                Role = UnitCompileRole.Declaration
                Project = fun ctx ->
                    box (TypeProjector.projectTypesFromAst ctx.Alphabet (SurfaceAstNode.ModuleDeclaration ctx.Envelope.ModuleNode)) }
              { KindKeyword = "flow"
                Role = UnitCompileRole.Consumer
                Project = fun ctx -> box (FlowGraphProjector.projectEnvelope ctx.Envelope) } ],
            [ { BlockKeyword = "ports"
                Validate = fun blk -> FlowGraphProjector.validatePortsBlock blk |> ignore } ])

module UnitProjector =

    let projectWithRegistry
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (grammars: LineGrammarDescriptor list)
        (text: string)
        (projectRoot: string option)
        : string * string * obj =
        if String.IsNullOrWhiteSpace text then
            invalidArg "text" "Unit text is required."

        let tree = SurfaceSyntax.parseWithGrammars grammars alphabet text
        match UnitGrammar.tryUnwrapAny alphabet tree.Root with
        | None ->
            raise (LanguageUnitHeaderException("Unit requires 'module <kind> <id>'."))
        | Some env ->
            match registry.TryResolve env.Kind with
            | None ->
                raise (LanguageUnitHeaderException($"No unit projector registered for 'module {env.Kind}'.", env.ModuleNode.Span.Start))
            | Some plugin ->
                let ctx =
                    { Alphabet = alphabet
                      Path = "<memory>"
                      Text = text
                      Envelope = env
                      ProjectRoot = projectRoot
                      ResolvedImports = [||] }
                env.Kind, env.Id, plugin.Project ctx
