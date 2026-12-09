namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.DataFlow
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Project
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

type CompiledUnitDiagnostic =
    { Path: string
      Diagnostic: LanguageDiagnostic }

type CompiledUnit =
    { Path: string
      Kind: string option
      Id: string option
      Namespace: string option
      Tree: ParseTree option
      Envelope: UnitGrammar.UnitEnvelope option
      ResolvedImports: ResolvedImportUnit[]
      Payload: obj option }

type CompilationResult =
    { Units: CompiledUnit[]
      TypeCatalog: TypeCatalog
      WiringGraph: WiringGraph
      Diagnostics: CompiledUnitDiagnostic[] }

    member this.HasErrors : bool =
        this.Diagnostics
        |> Array.exists (fun d -> d.Diagnostic.Severity = LanguageDiagnosticSeverity.Error)

type LanguageCompileOptions =
    { IncludeStdlib: bool
      ProjectOptions: LanguageProjectOptions
      Grammars: LineGrammarDescriptor list }

module LanguageCompileOptions =

    let defaultFor (alphabet: LanguageAlphabet) : LanguageCompileOptions =
        { IncludeStdlib = true
          ProjectOptions = LanguageProjectOptions.fromAlphabet alphabet
          Grammars = Wave2LineGrammars.standard alphabet.ControlKeywords }

/// <summary>Unified compiler pipeline for L(Sigma) units and multi-file projects.</summary>
module LanguageCompiler =

    let private spanDiag (text: string) (span: TextSpan) (code: string) (severity: LanguageDiagnosticSeverity) (message: string) =
        let line, col = RuleChecks.positionOf text span.Start
        let endLine, endCol = RuleChecks.positionOf text span.End
        LanguageDiagnostic.create line col endLine endCol message severity
        |> LanguageDiagnostic.withCode code

    let private offsetDiag (text: string) (offsetOpt: int option) (code: string) (severity: LanguageDiagnosticSeverity) (message: string) =
        let off = offsetOpt |> Option.defaultValue 0
        let line, col = RuleChecks.positionOf text off
        LanguageDiagnostic.create line col line col message severity
        |> LanguageDiagnostic.withCode code

    let private parseOne
        (alphabet: LanguageAlphabet)
        (grammars: LineGrammarDescriptor list)
        (path: string)
        (text: string)
        (diags: ResizeArray<CompiledUnitDiagnostic>)
        : ParseTree option * UnitGrammar.UnitEnvelope option =
        try
            let tree = SurfaceSyntax.parseWithGrammars grammars alphabet text
            for finding in RuleChecks.findings alphabet tree.Root do
                diags.Add
                    { Path = path
                      Diagnostic =
                        spanDiag text finding.Span finding.Code finding.Severity finding.Message }

            let env = UnitGrammar.tryUnwrapAny alphabet tree.Root
            Some tree, env
        with
        | :? LanguageParseException as ex ->
            let off = if ex.SourceOffset.HasValue then Some ex.SourceOffset.Value else None
            diags.Add
                { Path = path
                  Diagnostic = offsetDiag text off ex.Code ex.Severity ex.Message }
            None, None
        | ex ->
            let desc = LanguageRules.descriptor LanguageRule.ParseError
            diags.Add
                { Path = path
                  Diagnostic = offsetDiag text None desc.Code desc.Severity ex.Message }
            None, None

    let private roleOrder (registry: UnitProjectorRegistry) (kindOpt: string option) =
        match kindOpt |> Option.bind registry.TryResolve with
        | Some d ->
            match d.Role with
            | UnitCompileRole.Declaration -> 0
            | UnitCompileRole.Consumer -> 1
            | UnitCompileRole.Root -> 2
        | None -> 1

    let private compileEntries
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (options: LanguageCompileOptions)
        (projectRoot: string option)
        (sources: (string * string) list)
        : CompilationResult =
        let diags = ResizeArray<CompiledUnitDiagnostic>()

        let parsedSources =
            sources
            |> List.map (fun (path, text) ->
                let treeOpt, envOpt = parseOne alphabet options.Grammars path text diags
                path, text, treeOpt, envOpt)

        let index =
            parsedSources
            |> Seq.map (fun (path, text, _, envOpt) -> path, text, envOpt)
            |> fun parsed -> UnitIndex.ofEnvelopes alphabet parsed options.IncludeStdlib

        let sortedSources =
            parsedSources
            |> List.sortBy (fun (path, _, _, envOpt) ->
                let kindOpt = envOpt |> Option.map (fun e -> e.Kind)
                roleOrder registry kindOpt, path)

        let typeDefs = ResizeArray<RowTypeDef>()
        let flowGraphs = ResizeArray<string * FlowGraph>()
        let compiledUnits = ResizeArray<CompiledUnit>()

        let validateContainerBlocks (path: string) (text: string) (blocks: BlockDeclarationSyntax[]) =
            for blk in blocks do
                match registry.TryResolveBlockValidator blk.Opener.Keyword with
                | Some validator ->
                    try
                        validator.Validate blk
                    with :? LanguageParseException as ex ->
                        let off = if ex.SourceOffset.HasValue then Some ex.SourceOffset.Value else Some blk.Span.Start
                        diags.Add
                            { Path = path
                              Diagnostic = offsetDiag text off ex.Code ex.Severity ex.Message }
                | None -> ()

        for (path, text, treeOpt, envOpt) in sortedSources do
            let mutable resolvedImports = [||]
            let mutable payloadOpt : obj option = None

            match envOpt with
            | Some env ->
                let impRes = ModuleImportResolver.resolve alphabet index text env.Imports
                resolvedImports <- impRes.ResolvedUnits
                for d in impRes.Diagnostics do
                    diags.Add { Path = path; Diagnostic = d }

                validateContainerBlocks path text env.View.Blocks

                match registry.TryResolve env.Kind with
                | Some plugin ->
                    try
                        let ctx =
                            { Alphabet = alphabet
                              Path = path
                              Text = text
                              Envelope = env
                              ProjectRoot = projectRoot
                              ResolvedImports = resolvedImports }
                        let payload = plugin.Project ctx
                        payloadOpt <- Some payload
                        match payload with
                        | :? (RowTypeDef[]) as defs -> typeDefs.AddRange defs
                        | :? FlowUnitProjection as fp -> flowGraphs.Add(path, fp.Graph)
                        | :? FlowGraph as fg -> flowGraphs.Add(path, fg)
                        | _ -> ()
                    with
                    | :? LanguageParseException as ex ->
                        let off = if ex.SourceOffset.HasValue then Some ex.SourceOffset.Value else Some env.ModuleNode.Span.Start
                        diags.Add
                            { Path = path
                              Diagnostic = offsetDiag text off ex.Code ex.Severity ex.Message }
                | None -> ()
            | None -> ()

            compiledUnits.Add
                { Path = path
                  Kind = envOpt |> Option.map (fun e -> e.Kind)
                  Id = envOpt |> Option.map (fun e -> e.Id)
                  Namespace = envOpt |> Option.bind (fun e -> e.Namespace)
                  Tree = treeOpt
                  Envelope = envOpt
                  ResolvedImports = resolvedImports
                  Payload = payloadOpt }

        // Build and validate TypeCatalog if any RowTypeDefs were projected
        let catalog =
            if typeDefs.Count = 0 then
                TypeCatalog.empty
            else
                let map = Dictionary<string, RowTypeDef>(StringComparer.OrdinalIgnoreCase)
                for def in typeDefs do
                    if map.ContainsKey def.Name then
                        let desc = LanguageRules.descriptor LanguageRule.DuplicateDeclaration
                        diags.Add
                            { Path = ""
                              Diagnostic =
                                LanguageDiagnostic.create 0 0 0 0 $"Duplicate type '{def.Name}'." desc.Severity
                                |> LanguageDiagnostic.withCode desc.Code }
                    else
                        map.[def.Name] <- def
                { Definitions = map :> IReadOnlyDictionary<_, _> }

        match TypeCatalog.validate catalog with
        | Result.Ok () -> ()
        | Result.Error errs ->
            let desc = LanguageRules.descriptor LanguageRule.TypeMismatch
            for err in errs do
                diags.Add
                    { Path = ""
                      Diagnostic =
                        LanguageDiagnostic.create 0 0 0 0 err desc.Severity
                        |> LanguageDiagnostic.withCode desc.Code }

        // Type-check all FlowGraphs against the compiled TypeCatalog
        for path, fg in flowGraphs do
            if fg.Nodes.Count > 0 then
                for fdiag in FlowGraph.typeCheck fg catalog do
                    diags.Add
                        { Path = path
                          Diagnostic =
                            LanguageDiagnostic.create 0 0 0 0 fdiag.Message LanguageDiagnosticSeverity.Error
                            |> LanguageDiagnostic.withCode fdiag.Code }

        let wiringGraph =
            compiledUnits
            |> Seq.map (fun u -> u.Kind, u.Id, u.Envelope, u.Payload)
            |> fun items -> WiringGraphBuilder.build items catalog

        { Units = compiledUnits.ToArray()
          TypeCatalog = catalog
          WiringGraph = wiringGraph
          Diagnostics = diags.ToArray() }

    let compileInMemory
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (options: LanguageCompileOptions)
        (units: (string * string) seq)
        : CompilationResult =
        let userList = units |> Seq.toList
        let stdlibTypeSources =
            if options.IncludeStdlib then
                match CoreStdlib.timeTypesSource.Value with
                | Some text -> [ "stdlib/types/time.lang", text ]
                | None -> []
            else
                []

        let allSources = stdlibTypeSources @ userList
        compileEntries alphabet registry options None allSources

    let compileFilesWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (options: LanguageCompileOptions)
        (paths: string seq)
        : CompilationResult =
        let fileSources =
            paths
            |> Seq.choose (fun p -> source.TryReadText p |> Option.map (fun text -> p, text))
            |> Seq.toList
        compileInMemory alphabet registry options fileSources

    let compileFiles
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (options: LanguageCompileOptions)
        (paths: string seq)
        : CompilationResult =
        compileFilesWithSource LanguageWorkspaceSource.empty alphabet registry options paths

    let compileProjectWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (options: LanguageCompileOptions)
        (projectDirectory: string)
        : CompilationResult =
        let files = UnitIndex.corpusFilesWithSource source alphabet options.ProjectOptions projectDirectory
        let userSources =
            files
            |> Array.choose (fun p -> source.TryReadText p |> Option.map (fun text -> p, text))
            |> Array.toList
        let stdlibTypeSources =
            if options.IncludeStdlib then
                match CoreStdlib.timeTypesSource.Value with
                | Some text -> [ "stdlib/types/time.lang", text ]
                | None -> []
            else
                []

        let allSources = stdlibTypeSources @ userSources
        compileEntries alphabet registry options (Some projectDirectory) allSources

    let compileProject
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (options: LanguageCompileOptions)
        (projectDirectory: string)
        : CompilationResult =
        compileProjectWithSource LanguageWorkspaceSource.empty alphabet registry options projectDirectory

    let compileUnit
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (text: string)
        : CompilationResult =
        let opts = { LanguageCompileOptions.defaultFor alphabet with IncludeStdlib = false }
        let ext =
            match alphabet.UnitFileExtensions with
            | first :: _ -> first
            | [] -> ".lang"
        compileInMemory alphabet registry opts [ ($"<memory>{ext}", text) ]
