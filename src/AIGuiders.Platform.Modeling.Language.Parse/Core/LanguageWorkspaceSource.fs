namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System
open System.Collections.Generic
open AIGuiders.Platform.Modeling.Paths

/// <summary>Port for unit and project file discovery/reads — Execution binds a physical adapter; Modeling never calls File.* or Directory.* directly.</summary>
type ILanguageWorkspaceSource =
    abstract FileExists: path: string -> bool
    abstract DirectoryExists: path: string -> bool
    abstract TryReadText: path: string -> string option
    abstract EnumerateFiles: directory: string * pattern: string * recursive: bool -> string[]

module LanguageWorkspaceSource =

    let private emptySource =
        { new ILanguageWorkspaceSource with
            member _.FileExists _ = false
            member _.DirectoryExists _ = false
            member _.TryReadText _ = None
            member _.EnumerateFiles(_, _, _) = [||] }

    let empty : ILanguageWorkspaceSource = emptySource

    let inMemory (units: (string * string) seq) : ILanguageWorkspaceSource =
        let map = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        for path, text in units do
            map.[(LogicalPath.Create path).Value] <- text

        { new ILanguageWorkspaceSource with
            member _.FileExists path = map.ContainsKey((LogicalPath.Create path).Value)
            member _.DirectoryExists _ = false
            member _.TryReadText path =
                match map.TryGetValue((LogicalPath.Create path).Value) with
                | true, text -> Some text
                | false, _ -> None
            member _.EnumerateFiles(_, _, _) = [||] }
