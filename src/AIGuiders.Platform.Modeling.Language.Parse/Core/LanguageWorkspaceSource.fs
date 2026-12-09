namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System

/// <summary>Port for unit and project file discovery/reads — Execution binds a physical adapter; Modeling never calls File.* or Directory.* directly.</summary>
type ILanguageWorkspaceSource =
    abstract FileExists: path: string -> bool
    abstract DirectoryExists: path: string -> bool
    abstract TryReadText: path: string -> string option
    abstract EnumerateFiles: directory: string * pattern: string * recursive: bool -> string[]

module LanguageWorkspaceSource =

    type private UnboundSource() =
        interface ILanguageWorkspaceSource with
            member _.FileExists _ = false
            member _.DirectoryExists _ = false
            member _.TryReadText _ = None
            member _.EnumerateFiles(_, _, _) = [||]

    let mutable private boundSource: ILanguageWorkspaceSource option = None

    let active () : ILanguageWorkspaceSource =
        match boundSource with
        | Some source -> source
        | None -> UnboundSource() :> ILanguageWorkspaceSource

    let bind (source: ILanguageWorkspaceSource) =
        if isNull (box source) then
            invalidArg "source" "Workspace source cannot be null."
        boundSource <- Some source

    let clear () =
        boundSource <- None
