namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System

[<RequireQualifiedAccess>]
type OperatorManifestKind =
    | Atom
    | Composite
    | Circumfix

module OperatorManifestKind =
    let parse (raw: string) =
        match raw.Trim().ToLowerInvariant() with
        | "composite" -> OperatorManifestKind.Composite
        | "circumfix" -> OperatorManifestKind.Circumfix
        | _ -> OperatorManifestKind.Atom

    let toKeyword (k: OperatorManifestKind) =
        match k with
        | OperatorManifestKind.Atom -> "atom"
        | OperatorManifestKind.Composite -> "composite"
        | OperatorManifestKind.Circumfix -> "circumfix"

type OperatorManifestEntry =
    { Id: string
      Syntax: string
      Composition: string
      Kind: OperatorManifestKind
      Scopes: string[] }

[<RequireQualifiedAccess>]
type SubgrammarManifestKind =
    | Graph
    | Matrix
    | Signature
    | Schema
    | Value
    | Construct

module SubgrammarManifestKind =
    let parse (raw: string) =
        match raw.Trim().ToLowerInvariant() with
        | "graph" -> SubgrammarManifestKind.Graph
        | "matrix" -> SubgrammarManifestKind.Matrix
        | "signature" -> SubgrammarManifestKind.Signature
        | "schema" -> SubgrammarManifestKind.Schema
        | "value" -> SubgrammarManifestKind.Value
        | _ -> SubgrammarManifestKind.Construct

    let toKeyword (k: SubgrammarManifestKind) =
        match k with
        | SubgrammarManifestKind.Graph -> "graph"
        | SubgrammarManifestKind.Matrix -> "matrix"
        | SubgrammarManifestKind.Signature -> "signature"
        | SubgrammarManifestKind.Schema -> "schema"
        | SubgrammarManifestKind.Value -> "value"
        | SubgrammarManifestKind.Construct -> "construct"

type SubgrammarManifestEntry =
    { Id: string
      Kind: SubgrammarManifestKind
      Operators: string[]
      Scopes: string[]
      AstNodeName: string }

/// <summary>Data-driven registry of language operators and block-interior subgrammars supplied by Sigma.</summary>
type SubgrammarManifest =
    { Operators: OperatorManifestEntry[]
      Subgrammars: SubgrammarManifestEntry[] }

module SubgrammarRegistry =

    let empty : SubgrammarManifest =
        { Operators = [||]
          Subgrammars = [||] }

    let private readPipeRows (tableText: string) : string[][] =
        if String.IsNullOrWhiteSpace tableText then
            [||]
        else
            let lines =
                tableText.Split([| '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries)
                |> Array.map (fun l -> l.Trim())
                |> Array.filter (fun l -> l.StartsWith('|'))
            if lines.Length <= 1 then
                [||]
            else
                lines.[1..]
                |> Array.choose (fun line ->
                    let cells =
                        line.Replace("\\|", "\u001F")
                            .Split('|', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
                        |> Array.map (fun c -> c.Replace("\u001F", "|"))
                    if cells.Length > 0 && not (cells.[0] |> Seq.forall (fun ch -> ch = '-' || ch = ':')) then
                        Some cells
                    else
                        None)

    let private splitCsv (raw: string) : string[] =
        if String.IsNullOrWhiteSpace raw then [||]
        else
            raw.Split(',', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)

    let ofTables (operatorsTable: string) (subgrammarsTable: string) : SubgrammarManifest =
        let operators =
            readPipeRows operatorsTable
            |> Array.choose (fun cells ->
                if cells.Length >= 5 then
                    Some
                        { Id = cells.[0]
                          Syntax = cells.[1]
                          Composition = cells.[2]
                          Kind = OperatorManifestKind.parse cells.[3]
                          Scopes = splitCsv cells.[4] }
                else
                    None)

        let subgrammars =
            readPipeRows subgrammarsTable
            |> Array.choose (fun cells ->
                if cells.Length >= 5 then
                    Some
                        { Id = cells.[0]
                          Kind = SubgrammarManifestKind.parse cells.[1]
                          Operators = splitCsv cells.[2]
                          Scopes = splitCsv cells.[3]
                          AstNodeName = cells.[4] }
                else
                    None)

        { Operators = operators
          Subgrammars = subgrammars }

    let tryFindSubgrammar (manifest: SubgrammarManifest) (subgrammarId: string) =
        manifest.Subgrammars
        |> Array.tryFind (fun s -> String.Equals(s.Id, subgrammarId, StringComparison.OrdinalIgnoreCase))

    let subgrammarsForScope (manifest: SubgrammarManifest) (scopeName: string) : SubgrammarManifestEntry[] =
        manifest.Subgrammars
        |> Array.filter (fun s ->
            s.Scopes |> Array.exists (fun sc -> String.Equals(sc, scopeName, StringComparison.OrdinalIgnoreCase)))

    let isScopeForSubgrammar (manifest: SubgrammarManifest) (subgrammarId: string) (scopeName: string) : bool =
        match tryFindSubgrammar manifest subgrammarId with
        | Some entry ->
            entry.Scopes |> Array.exists (fun sc -> String.Equals(sc, scopeName, StringComparison.OrdinalIgnoreCase))
        | None -> false

    let isOperatorInScope (manifest: SubgrammarManifest) (operatorId: string) (scopeName: string) : bool =
        manifest.Operators
        |> Array.exists (fun op ->
            String.Equals(op.Id, operatorId, StringComparison.OrdinalIgnoreCase)
            && op.Scopes |> Array.exists (fun sc -> String.Equals(sc, scopeName, StringComparison.OrdinalIgnoreCase)))
