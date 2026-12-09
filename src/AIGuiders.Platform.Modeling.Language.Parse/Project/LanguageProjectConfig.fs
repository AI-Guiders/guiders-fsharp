namespace AIGuiders.Platform.Modeling.Language.Parse.Project

open System
open System.Collections.Generic
open System.IO
open AIGuiders.Platform.Modeling.Language.Parse
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

type LanguageProjectOptions =
    { ProjectFilePatterns: string list
      UnitFilePatterns: string list
      EntryKeywords: string list }

module LanguageProjectOptions =

    let private toGlob (ext: string) =
        let trimmed = ext.Trim().TrimStart('*')
        if trimmed.StartsWith('.') then "*" + trimmed else "*." + trimmed

    let fromAlphabet (alphabet: LanguageAlphabet) : LanguageProjectOptions =
        let normalized = LanguageAlphabet.normalize alphabet
        let projPatterns =
            match normalized.ProjectFileExtensions with
            | [] -> [ "*.langproj" ]
            | exts -> exts |> List.map toGlob
        let unitPatterns =
            match normalized.UnitFileExtensions with
            | [] -> [ "*.lang" ]
            | exts -> exts |> List.map toGlob
        { ProjectFilePatterns = projPatterns
          UnitFilePatterns = unitPatterns
          EntryKeywords = [ "host"; "entry"; "deck" ] }

    let defaultOptions : LanguageProjectOptions =
        { ProjectFilePatterns = [ "*.langproj" ]
          UnitFilePatterns = [ "*.lang" ]
          EntryKeywords = [ "host"; "entry"; "deck" ] }

/// <summary>Typed project configuration (<c>module project &lt;id&gt;</c>) shared by compiler and IDE bridge.</summary>
type LanguageProjectConfig =
    { ProjectRoot: string
      RootNamespace: string option
      EntryTarget: DotSyntax option
      SourceRoots: IReadOnlyList<string>
      Files: IReadOnlyList<string>
      Exclude: IReadOnlyList<string>
      ImplicitImports: IReadOnlyList<ImportDeclarationSyntax> }

    member this.EntryId : string option =
        this.EntryTarget |> Option.map (fun h -> h.Text)

module LanguageProjectConfig =

    let private trimQuotes (value: string) =
        let v = value.Trim()
        if v.Length >= 2 && v.[0] = '"' && v.[v.Length - 1] = '"' then v.Substring(1, v.Length - 2)
        else v

    let private extractStringItems (prop: PropertySyntax) : string list =
        match prop.Value with
        | PropertyValueSyntax.BracketList items
        | PropertyValueSyntax.CommaList items ->
            items
            |> Array.map (fun item -> trimQuotes item.Text)
            |> Array.filter (fun s -> not (String.IsNullOrWhiteSpace s))
            |> Array.toList
        | PropertyValueSyntax.StringLiteral s when not (String.IsNullOrWhiteSpace s) ->
            [ s.Trim() ]
        | _ ->
            let inner =
                prop.ValueText.Trim()
                |> fun v ->
                    if v.StartsWith("[") && v.EndsWith("]") then v.Substring(1, v.Length - 2)
                    else v

            inner.Split(',', StringSplitOptions.RemoveEmptyEntries)
            |> Array.map (fun part -> trimQuotes (part.Trim()))
            |> Array.filter (fun s -> not (String.IsNullOrWhiteSpace s))
            |> Array.toList

    let parseTextWithOptions
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (projectRoot: string)
        (text: string)
        : LanguageProjectConfig =
        let tree =
            SurfaceSyntax.parseWithGrammars
                (Wave2LineGrammars.standard alphabet.ControlKeywords)
                alphabet
                text

        let mutable rootNamespace: string option = None
        let mutable entryTarget: DotSyntax option = None
        let mutable sourceRoots = [ "." ]
        let files = ResizeArray<string>()
        let exclude = ResizeArray<string>()
        let implicitImports = ResizeArray<ImportDeclarationSyntax>()
        let entrySet =
            options.EntryKeywords
            |> List.map (fun k -> k.Trim().ToLowerInvariant())
            |> Set.ofList

        let applyContainer (view: UnitGrammar.ContainerView) (rawMembers: SurfaceAstNode[]) =
            for node in rawMembers do
                match node with
                | SurfaceAstNode.ImportDeclaration imp ->
                    implicitImports.Add imp
                | _ -> ()

            for clause in view.Clauses do
                match clause.Kind with
                | ClauseKind.NamespaceClause ns when rootNamespace.IsNone ->
                    rootNamespace <- Some ns
                | ClauseKind.UseClause(kind, target) when entrySet.Contains(kind.Trim().ToLowerInvariant()) ->
                    entryTarget <- Some(DotSyntax.parse (trimQuotes target))
                | ClauseKind.DirectiveClause(kw, args)
                    when entrySet.Contains(kw.Trim().ToLowerInvariant()) && args.Length >= 1 ->
                    entryTarget <- Some(DotSyntax.parse (trimQuotes args.[0]))
                | _ -> ()

            for prop in view.Properties do
                let keyLower = prop.Key.Trim().ToLowerInvariant()
                if keyLower = "namespace" || keyLower = "root_namespace" then
                    rootNamespace <- Some(trimQuotes prop.ValueText)
                elif entrySet.Contains keyLower then
                    let dot =
                        match prop.Value with
                        | PropertyValueSyntax.Member d -> d
                        | _ -> DotSyntax.parse (trimQuotes prop.ValueText)
                    if not (String.IsNullOrWhiteSpace dot.Text) then
                        entryTarget <- Some dot
                elif keyLower = "source_roots" then
                    let roots = extractStringItems prop
                    if not roots.IsEmpty then
                        sourceRoots <- roots
                elif keyLower = "files" then
                    files.AddRange(extractStringItems prop)
                elif keyLower = "exclude" then
                    exclude.AddRange(extractStringItems prop)

        match UnitGrammar.tryUnwrap alphabet "project" tree.Root with
        | Some env ->
            rootNamespace <- env.Namespace
            implicitImports.AddRange env.Imports
            applyContainer env.View [||]
        | None ->
            let rootMembers = SurfaceAst.members tree.Root
            applyContainer (UnitGrammar.view rootMembers) rootMembers

        { ProjectRoot = projectRoot
          RootNamespace = rootNamespace
          EntryTarget = entryTarget
          SourceRoots = sourceRoots :> IReadOnlyList<_>
          Files = files :> IReadOnlyList<_>
          Exclude = exclude :> IReadOnlyList<_>
          ImplicitImports = implicitImports :> IReadOnlyList<_> }

    let parseText (alphabet: LanguageAlphabet) (projectRoot: string) (text: string) : LanguageProjectConfig =
        parseTextWithOptions alphabet LanguageProjectOptions.defaultOptions projectRoot text

    let loadWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (path: string)
        =
        if String.IsNullOrWhiteSpace path then invalidArg "path" "Path is required."
        match source.TryReadText path with
        | None -> raise (FileNotFoundException($"Project file not found: '{path}'.", path))
        | Some text ->
            let projectRoot = Path.GetDirectoryName path |> Option.ofObj |> Option.defaultValue ""
            parseTextWithOptions alphabet options projectRoot text

    let loadWithOptions (alphabet: LanguageAlphabet) (options: LanguageProjectOptions) (path: string) =
        loadWithSource (LanguageWorkspaceSource.active ()) alphabet options path

    let load (alphabet: LanguageAlphabet) (path: string) =
        loadWithOptions alphabet LanguageProjectOptions.defaultOptions path

module LanguageProjectLocator =

    let rec private findProjectFile (source: ILanguageWorkspaceSource) (patterns: string list) (full: string) =
        if String.IsNullOrWhiteSpace full || not (source.DirectoryExists full) then
            None
        else
            let direct =
                patterns
                |> Seq.collect (fun pat -> source.EnumerateFiles(full, pat, false))
                |> Seq.sort
                |> Seq.tryHead

            match direct with
            | Some found -> Some found
            | None ->
                let parent = Path.GetDirectoryName full
                let root = Path.GetPathRoot full
                if String.IsNullOrWhiteSpace parent
                   || String.Equals(parent, full, StringComparison.OrdinalIgnoreCase)
                   || String.Equals(parent, root, StringComparison.OrdinalIgnoreCase) then
                    None
                else
                    findProjectFile source patterns parent

    let tryFindConfigWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (directoryOpt: string option)
        =
        match directoryOpt with
        | None | Some "" -> None
        | Some dir ->
            let full = Path.GetFullPath dir
            findProjectFile source options.ProjectFilePatterns full
            |> Option.map (LanguageProjectConfig.loadWithSource source alphabet options)

    let tryFindConfigWithOptions
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (directoryOpt: string option)
        =
        tryFindConfigWithSource (LanguageWorkspaceSource.active ()) alphabet options directoryOpt

    let tryFindConfig (alphabet: LanguageAlphabet) (directoryOpt: string option) =
        tryFindConfigWithOptions alphabet LanguageProjectOptions.defaultOptions directoryOpt

    let resolveProjectRootWithSource
        (source: ILanguageWorkspaceSource)
        (options: LanguageProjectOptions)
        (fileOrDirectoryPath: string)
        : string =
        if String.IsNullOrWhiteSpace fileOrDirectoryPath then
            "."
        else
            let full = Path.GetFullPath fileOrDirectoryPath
            let startDir =
                if source.DirectoryExists full then full
                else
                    let dir = Path.GetDirectoryName full
                    if String.IsNullOrWhiteSpace dir then "." else dir

            match findProjectFile source options.ProjectFilePatterns startDir with
            | Some projFile ->
                Path.GetDirectoryName projFile
                |> Option.ofObj
                |> Option.defaultValue startDir
            | None -> startDir

    let resolveProjectRootWithOptions (options: LanguageProjectOptions) (fileOrDirectoryPath: string) : string =
        resolveProjectRootWithSource (LanguageWorkspaceSource.active ()) options fileOrDirectoryPath

    let resolveProjectRoot (fileOrDirectoryPath: string) : string =
        resolveProjectRootWithOptions LanguageProjectOptions.defaultOptions fileOrDirectoryPath

module LanguageProjectMembership =

    let private isGlob (entry: string) = entry.Contains('*') || entry.Contains('?')

    let private expandEntry (source: ILanguageWorkspaceSource) (root: string) (entry: string) =
        let normalized = entry.Replace('\\', '/')

        if not (isGlob normalized) then
            [ Path.GetFullPath(Path.Combine(root, entry)) ]
        else
            let dirPart = Path.GetDirectoryName(normalized)
            let pattern = Path.GetFileName(normalized)

            let dir =
                Path.GetFullPath(Path.Combine(root, if String.IsNullOrEmpty dirPart then "." else dirPart))

            if source.DirectoryExists dir then
                source.EnumerateFiles(dir, pattern, false)
                |> Seq.map Path.GetFullPath
                |> Seq.sort
                |> Seq.toList
            else
                []

    let expandWithSource (source: ILanguageWorkspaceSource) (cfg: LanguageProjectConfig) =
        let positives =
            cfg.Files
            |> Seq.collect (expandEntry source cfg.ProjectRoot)
            |> Seq.distinct
            |> Seq.sort

        let excluded =
            cfg.Exclude
            |> Seq.collect (expandEntry source cfg.ProjectRoot)
            |> Set.ofSeq

        positives |> Seq.filter (fun p -> not (excluded.Contains p)) |> Seq.toList :> IReadOnlyList<string>

    let expand (cfg: LanguageProjectConfig) =
        expandWithSource (LanguageWorkspaceSource.active ()) cfg

    let isDeclaredWithSource (source: ILanguageWorkspaceSource) (cfg: LanguageProjectConfig) (path: string) =
        cfg.Files.Count = 0
        || (expandWithSource source cfg |> Seq.contains (Path.GetFullPath path))

    let isDeclared (cfg: LanguageProjectConfig) (path: string) =
        isDeclaredWithSource (LanguageWorkspaceSource.active ()) cfg path
