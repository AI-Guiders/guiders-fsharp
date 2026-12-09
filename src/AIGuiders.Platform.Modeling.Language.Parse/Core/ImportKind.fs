namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System

[<RequireQualifiedAccess>]
type UnitManifestRole =
    | Declaration
    | Consumer
    | Root

type UnitManifestEntry =
    { UnitKeyword: string
      ImportKeyword: string option
      Role: UnitManifestRole }

type ImportKindDefinition =
    { Keyword: string
      ModuleKeyword: string
      Role: UnitManifestRole }

/// <summary>Data-driven unit/import manifest supplied by a language alphabet Sigma.</summary>
type UnitManifest =
    { Entries: UnitManifestEntry[] }

module UnitManifest =

    let empty : UnitManifest = { Entries = [||] }

    let private parseRole (raw: string) =
        match raw.Trim().ToLowerInvariant() with
        | "declaration" -> UnitManifestRole.Declaration
        | "root" -> UnitManifestRole.Root
        | _ -> UnitManifestRole.Consumer

    let ofPipeTable (tableText: string) : UnitManifest =
        if String.IsNullOrWhiteSpace tableText then
            empty
        else
            let lines =
                tableText.Split([| '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries)
                |> Array.map (fun l -> l.Trim())
                |> Array.filter (fun l -> l.StartsWith('|'))

            if lines.Length <= 1 then
                empty
            else
                let entries =
                    lines.[1..]
                    |> Array.choose (fun line ->
                        let cells = line.Split('|', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
                        if cells.Length >= 3 && not (cells.[0] |> Seq.forall (fun c -> c = '-')) then
                            let unitKw = cells.[0].Trim()
                            let impKw = if cells.[1] = "-" || String.IsNullOrWhiteSpace cells.[1] then None else Some(cells.[1].Trim())
                            Some
                                { UnitKeyword = unitKw
                                  ImportKeyword = impKw
                                  Role = parseRole cells.[2] }
                        else
                            None)
                { Entries = entries }

    let definitions (manifest: UnitManifest) : ImportKindDefinition[] =
        manifest.Entries
        |> Array.choose (fun entry ->
            entry.ImportKeyword
            |> Option.map (fun impKw ->
                { Keyword = impKw
                  ModuleKeyword = entry.UnitKeyword
                  Role = entry.Role }))

    let isUnitKeyword (manifest: UnitManifest) (keyword: string) =
        not (String.IsNullOrWhiteSpace keyword)
        && manifest.Entries
           |> Array.exists (fun e -> String.Equals(e.UnitKeyword, keyword.Trim(), StringComparison.OrdinalIgnoreCase))

    let tryFindUnitEntry (manifest: UnitManifest) (unitKeyword: string) =
        manifest.Entries
        |> Array.tryFind (fun e -> String.Equals(e.UnitKeyword, unitKeyword, StringComparison.OrdinalIgnoreCase))

    let tryFindByImportKeyword (manifest: UnitManifest) (importKeyword: string) =
        definitions manifest
        |> Array.tryFind (fun d -> String.Equals(d.Keyword, importKeyword, StringComparison.OrdinalIgnoreCase))
