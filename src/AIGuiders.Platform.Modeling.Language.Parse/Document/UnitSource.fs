namespace AIGuiders.Platform.Modeling.Language.Parse.Document

open System
open System.Collections.Generic
open System.IO
open System.Text
open AIGuiders.Platform.Modeling.Paths
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

type UnitHeaderMeta =
    { Kind: string option
      RawKind: string
      ModuleId: string option
      Namespace: string option }

/// <summary>Unit source header metadata readers and immutable stdlib lookup (one unit per file: `module &lt;kind&gt; &lt;id&gt;`, optional `namespace` and `import` header lines).</summary>
module UnitSource =

    let private eqCI a b = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)

    let private normalizeKey (path: string) = (LogicalPath.Create path).Value

    let readHeaderMeta (alphabet: LanguageAlphabet) (text: string) : UnitHeaderMeta =
        try
            let lines = Lexer.tokenizeHeader alphabet text
            let modIdx =
                lines
                |> List.tryFindIndex (function
                    | first :: _ when first.Kind = TokenKind.Ident && eqCI first.Value "module" -> true
                    | _ -> false)

            match modIdx with
            | None ->
                { Kind = None
                  RawKind = ""
                  ModuleId = None
                  Namespace = None }
            | Some idx ->
                let modLine = lines.[idx]
                let rawKind, kindOpt, idOpt =
                    match modLine with
                    | _ :: kindTok :: idTok :: _ when kindTok.Kind = TokenKind.Ident && idTok.Kind = TokenKind.Ident ->
                        let rk = kindTok.Value.ToLowerInvariant()
                        let ko = if LanguageAlphabet.isModuleKeyword alphabet kindTok.Value then Some rk else None
                        rk, ko, Some idTok.Value
                    | _ :: kindTok :: _ when kindTok.Kind = TokenKind.Ident ->
                        let rk = kindTok.Value.ToLowerInvariant()
                        let ko = if LanguageAlphabet.isModuleKeyword alphabet kindTok.Value then Some rk else None
                        rk, ko, None
                    | _ -> "", None, None

                let nsOpt =
                    lines
                    |> List.skip (idx + 1)
                    |> List.tryPick (function
                        | kwTok :: rest when kwTok.Kind = TokenKind.Ident && eqCI kwTok.Value "namespace" && not rest.IsEmpty ->
                            let sb = StringBuilder()
                            for tok in rest do
                                match tok.Kind with
                                | TokenKind.Dot -> sb.Append('.') |> ignore
                                | TokenKind.Ident -> sb.Append(tok.Value) |> ignore
                                | _ -> ()
                            let ns = sb.ToString()
                            if String.IsNullOrWhiteSpace ns then None else Some ns
                        | _ -> None)

                { Kind = kindOpt
                  RawKind = rawKind
                  ModuleId = idOpt
                  Namespace = nsOpt }
        with :? LanguageParseException ->
            { Kind = None
              RawKind = ""
              ModuleId = None
              Namespace = None }

    let coreStdlibUnits : Lazy<IReadOnlyDictionary<string, string>> =
        lazy
            (let map = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
             for path, text in CoreStdlib.allResources () do
                 map.[normalizeKey path] <- text
             map :> IReadOnlyDictionary<_, _>)

    let coreStdlibPaths () : string list =
        coreStdlibUnits.Value.Keys |> Seq.toList

    let existsUnitWith
        (embedded: IReadOnlyDictionary<string, string>)
        (source: ILanguageWorkspaceSource)
        (path: string)
        : bool =
        embedded.ContainsKey(normalizeKey path) || source.FileExists path

    let existsUnitWithSource (source: ILanguageWorkspaceSource) (path: string) =
        existsUnitWith coreStdlibUnits.Value source path

    let tryReadRawWith
        (embedded: IReadOnlyDictionary<string, string>)
        (source: ILanguageWorkspaceSource)
        (path: string)
        : string option =
        match embedded.TryGetValue(normalizeKey path) with
        | true, text -> Some text
        | false, _ -> source.TryReadText path

    let tryReadRawWithSource (source: ILanguageWorkspaceSource) (path: string) =
        tryReadRawWith coreStdlibUnits.Value source path

    let readUnitWithSource (source: ILanguageWorkspaceSource) (path: string) =
        match tryReadRawWithSource source path with
        | Some text -> text
        | None -> raise (FileNotFoundException($"module file not found: '{path}'.", path))

    let moduleIdOf (text: string) : string option =
        (readHeaderMeta (LanguageAlphabet.empty "header") text).ModuleId

    let moduleKindOf (alphabet: LanguageAlphabet) (text: string) : string option =
        (readHeaderMeta alphabet text).Kind

    let tryKindAndId (text: string) : string * string =
        let meta = readHeaderMeta (LanguageAlphabet.empty "header") text
        match meta.ModuleId with
        | Some id -> meta.RawKind, id
        | None -> "", ""

    let namespaceOf (text: string) : string option =
        (readHeaderMeta (LanguageAlphabet.empty "header") text).Namespace
