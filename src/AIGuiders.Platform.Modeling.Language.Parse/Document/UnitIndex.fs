namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open System.Collections.Generic
open System.IO
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Project

type UnitIndexEntry =
    { Path: string
      Namespace: string
      Kind: string option
      ModuleId: string option }

/// <summary>Namespace and module-id index built from project membership + registered stdlib units.</summary>
type UnitIndex(entries: IReadOnlyList<UnitIndexEntry>) =

    let byNamespace = Dictionary<string, ResizeArray<UnitIndexEntry>>(StringComparer.OrdinalIgnoreCase)

    do
        for entry in entries do
            if not (String.IsNullOrWhiteSpace entry.Namespace) then
                match byNamespace.TryGetValue entry.Namespace with
                | true, bucket -> bucket.Add entry
                | false, _ ->
                    let bucket = ResizeArray<UnitIndexEntry>()
                    bucket.Add entry
                    byNamespace.[entry.Namespace] <- bucket

    member _.Entries = entries

    member _.Find(namespaceName: string) : UnitIndexEntry list =
        match byNamespace.TryGetValue namespaceName with
        | true, bucket -> List.ofSeq bucket
        | false, _ -> []

    member this.FindForKind(namespaceName: string, keyword: string, unitKeyword: string) : UnitIndexEntry list =
        let candidates =
            [ yield! this.Find namespaceName
              if not (String.IsNullOrWhiteSpace keyword) then
                  yield! this.Find $"{namespaceName}.{keyword}"
              if not (String.IsNullOrWhiteSpace unitKeyword)
                 && not (String.Equals(keyword, unitKeyword, StringComparison.OrdinalIgnoreCase)) then
                  yield! this.Find $"{namespaceName}.{unitKeyword}" ]

        let seen = HashSet<string>(StringComparer.OrdinalIgnoreCase)
        [ for entry in candidates do
              let kindMatches =
                  match entry.Kind with
                  | None -> true
                  | Some k -> String.Equals(k, unitKeyword, StringComparison.OrdinalIgnoreCase)
              if kindMatches && seen.Add entry.Path then
                  yield entry ]

    member this.TryFindUnit(kindKeyword: string, idOrNamespace: string) : UnitIndexEntry option =
        if String.IsNullOrWhiteSpace idOrNamespace then
            None
        else
            let needle = idOrNamespace.Trim()
            let matchesKind (e: UnitIndexEntry) =
                match e.Kind with
                | Some k -> String.Equals(k, kindKeyword, StringComparison.OrdinalIgnoreCase)
                | None -> false

            entries
            |> Seq.tryFind (fun e ->
                matchesKind e
                && (match e.ModuleId with
                    | Some mid -> String.Equals(mid, needle, StringComparison.OrdinalIgnoreCase)
                    | None -> false))
            |> Option.orElseWith (fun () ->
                this.FindForKind(needle, kindKeyword + "s", kindKeyword) |> List.tryHead)

module UnitIndex =

    let private enumerateUnitFiles (source: ILanguageWorkspaceSource) (patterns: string list) (directory: string) =
        if source.DirectoryExists directory then
            patterns
            |> Seq.collect (fun pat -> source.EnumerateFiles(directory, pat, true))
            |> Seq.distinct
            |> Seq.toList
        else
            []

    let private projectFilesWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (projectDirectory: string)
        =
        match LanguageProjectLocator.tryFindConfigWithSource source alphabet options (Some projectDirectory) with
        | Some cfg when cfg.Files.Count > 0 -> LanguageProjectMembership.expandWithSource source cfg |> List.ofSeq
        | Some cfg ->
            cfg.SourceRoots
            |> Seq.collect (fun root -> enumerateUnitFiles source options.UnitFilePatterns (Path.GetFullPath(Path.Combine(cfg.ProjectRoot, root))))
            |> Seq.toList
        | None -> enumerateUnitFiles source options.UnitFilePatterns (Path.GetFullPath projectDirectory)

    let corpusFilesWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (projectDirectory: string)
        : string[] =
        projectFilesWithSource source alphabet options projectDirectory |> List.toArray

    let corpusFilesWithOptions
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (projectDirectory: string)
        : string[] =
        corpusFilesWithSource (LanguageWorkspaceSource.active ()) alphabet options projectDirectory

    let corpusFiles (alphabet: LanguageAlphabet) (projectDirectory: string) : string[] =
        corpusFilesWithOptions alphabet LanguageProjectOptions.defaultOptions projectDirectory

    let private readEntryFromText (alphabet: LanguageAlphabet) (path: string) (text: string) : UnitIndexEntry option =
        let nsOpt = UnitSource.namespaceOf text
        let kindOpt = UnitSource.moduleKindOf alphabet text
        let idOpt = UnitSource.moduleIdOf text
        if nsOpt.IsSome || idOpt.IsSome then
            Some
                { Path = path
                  Namespace = nsOpt |> Option.defaultValue ""
                  Kind = kindOpt
                  ModuleId = idOpt }
        else
            None

    let private readEntry (source: ILanguageWorkspaceSource) (alphabet: LanguageAlphabet) (path: string) =
        try
            UnitSource.tryReadRawWithSource source path
            |> Option.bind (readEntryFromText alphabet path)
        with _ ->
            None

    let buildFromFilesWithSource (source: ILanguageWorkspaceSource) (alphabet: LanguageAlphabet) (paths: seq<string>) (includeEmbedded: bool) : UnitIndex =
        let allPaths =
            seq {
                yield! paths
                if includeEmbedded then
                    yield! UnitSource.embeddedUnitPaths ()
            }
        let seen = HashSet<string>(StringComparer.OrdinalIgnoreCase)
        let entries = ResizeArray<UnitIndexEntry>()
        for path in allPaths do
            if seen.Add path then
                match readEntry source alphabet path with
                | Some e -> entries.Add e
                | None -> ()
        UnitIndex(entries :> IReadOnlyList<_>)

    let buildFromFiles (alphabet: LanguageAlphabet) (paths: seq<string>) (includeEmbedded: bool) : UnitIndex =
        buildFromFilesWithSource (LanguageWorkspaceSource.active ()) alphabet paths includeEmbedded

    let buildFromUnitsWithSource (source: ILanguageWorkspaceSource) (alphabet: LanguageAlphabet) (units: seq<string * string>) (includeEmbedded: bool) : UnitIndex =
        let entries = ResizeArray<UnitIndexEntry>()
        let seen = HashSet<string>(StringComparer.OrdinalIgnoreCase)
        for path, text in units do
            if seen.Add path then
                match readEntryFromText alphabet path text with
                | Some e -> entries.Add e
                | None -> ()
        if includeEmbedded then
            for path in UnitSource.embeddedUnitPaths () do
                if seen.Add path then
                    match readEntry source alphabet path with
                    | Some e -> entries.Add e
                    | None -> ()
        UnitIndex(entries :> IReadOnlyList<_>)

    let buildFromUnits (alphabet: LanguageAlphabet) (units: seq<string * string>) (includeEmbedded: bool) : UnitIndex =
        buildFromUnitsWithSource (LanguageWorkspaceSource.active ()) alphabet units includeEmbedded

    let buildWithSource
        (source: ILanguageWorkspaceSource)
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (projectDirectory: string)
        : UnitIndex =
        let files = projectFilesWithSource source alphabet options projectDirectory
        buildFromFilesWithSource source alphabet files true

    let buildWithOptions
        (alphabet: LanguageAlphabet)
        (options: LanguageProjectOptions)
        (projectDirectory: string)
        : UnitIndex =
        buildWithSource (LanguageWorkspaceSource.active ()) alphabet options projectDirectory

    let build (alphabet: LanguageAlphabet) (projectDirectory: string) : UnitIndex =
        buildWithOptions alphabet LanguageProjectOptions.defaultOptions projectDirectory
