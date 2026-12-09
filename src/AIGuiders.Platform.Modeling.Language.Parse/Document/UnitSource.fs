namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open System.Collections.Generic
open System.IO
open System.Text.RegularExpressions
open AIGuiders.Platform.Modeling.Paths
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>Unit source registry and header metadata readers (one unit per file: `module &lt;kind&gt; &lt;id&gt;`, optional `namespace` and `import` header lines).</summary>
module UnitSource =

    let private namespaceLine = Regex(@"^\s*namespace\s+([A-Za-z_][\w.]*)\s*$", RegexOptions.Compiled)

    let private isHeaderLine (line: string) =
        let trimmed = line.Trim()

        trimmed = ""
        || trimmed.StartsWith("namespace ", StringComparison.Ordinal)
        || trimmed.StartsWith("import ", StringComparison.Ordinal)
        || trimmed.StartsWith("from ", StringComparison.Ordinal)

    let private moduleIndex (lines: string[]) =
        lines |> Array.tryFindIndex (fun line -> line.TrimStart().StartsWith("module ", StringComparison.Ordinal))

    let blankHeader (text: string) =
        let lines = text.Split('\n')

        match moduleIndex lines with
        | None -> text
        | Some start ->
            let headerEnd =
                start + 1 + (lines |> Array.skip (start + 1) |> Array.takeWhile isHeaderLine |> Array.length)

            lines
            |> Array.mapi (fun index line -> if index > start && index < headerEnd then String.replicate line.Length " " else line)
            |> String.concat "\n"

    let private embeddedUnits = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)

    let private normalizeKey (path: string) = (LogicalPath.Create path).Value

    let registerEmbeddedUnits (units: seq<string * string>) =
        for (path, text) in units do
            embeddedUnits.[normalizeKey path] <- text

    let registerCoreStdlib () =
        registerEmbeddedUnits (CoreStdlib.allResources ())

    let embeddedUnitPaths () : string list = List.ofSeq embeddedUnits.Keys

    let existsUnitWithSource (source: ILanguageWorkspaceSource) (path: string) =
        embeddedUnits.ContainsKey(normalizeKey path) || source.FileExists path

    let existsUnit (path: string) =
        existsUnitWithSource (LanguageWorkspaceSource.active ()) path

    let tryReadRawWithSource (source: ILanguageWorkspaceSource) (path: string) =
        match embeddedUnits.TryGetValue(normalizeKey path) with
        | true, text -> Some text
        | false, _ -> source.TryReadText path

    let tryReadRaw (path: string) =
        tryReadRawWithSource (LanguageWorkspaceSource.active ()) path

    let readUnitWithSource (source: ILanguageWorkspaceSource) (path: string) =
        match tryReadRawWithSource source path with
        | Some text -> text
        | None -> raise (FileNotFoundException($"module file not found: '{path}'.", path))

    let readUnit (path: string) =
        readUnitWithSource (LanguageWorkspaceSource.active ()) path

    let moduleIdOf (text: string) : string option =
        let lines = text.Split('\n')

        match moduleIndex lines with
        | None -> None
        | Some start ->
            let parts = lines.[start].Trim().Split([| ' '; '\t' |], StringSplitOptions.RemoveEmptyEntries)
            if parts.Length >= 3 then Some parts.[2] else None

    let moduleKindOf (alphabet: LanguageAlphabet) (text: string) : string option =
        let lines = text.Split('\n')

        match moduleIndex lines with
        | None -> None
        | Some start ->
            let parts = lines.[start].Trim().Split([| ' '; '\t' |], StringSplitOptions.RemoveEmptyEntries)

            if
                parts.Length >= 2
                && LanguageAlphabet.isModuleKeyword alphabet parts.[1]
            then
                Some(parts.[1].ToLowerInvariant())
            else
                None

    let tryKindAndId (text: string) : string * string =
        let lines = text.Split('\n')

        match moduleIndex lines with
        | None -> "", ""
        | Some start ->
            let parts = lines.[start].Trim().Split([| ' '; '\t' |], StringSplitOptions.RemoveEmptyEntries)
            if parts.Length >= 3 then parts.[1].ToLowerInvariant(), parts.[2] else "", ""

    let namespaceOf (text: string) : string option =
        let lines = text.Split('\n')

        match moduleIndex lines with
        | None -> None
        | Some start ->
            lines
            |> Array.skip (start + 1)
            |> Array.takeWhile isHeaderLine
            |> Array.tryPick (fun line ->
                let m = namespaceLine.Match(line)
                if m.Success then Some m.Groups.[1].Value else None)
