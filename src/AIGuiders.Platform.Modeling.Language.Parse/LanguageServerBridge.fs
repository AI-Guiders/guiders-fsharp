namespace AIGuiders.Platform.Modeling.Language.Parse

open System
open AIGuiders.Platform.Modeling.Language
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Document
open AIGuiders.Platform.Modeling.Language.Parse.Lexing
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <summary>Projection bridge from L(Sigma) parse/compile layer to <c>AIGuiders.Platform.Modeling.Language</c> IDE contracts.</summary>
module LanguageServerBridge =

    let private mapSeverity (severity: LanguageDiagnosticSeverity) : Severity =
        match severity with
        | LanguageDiagnosticSeverity.Error -> Severity.Error
        | LanguageDiagnosticSeverity.Warning -> Severity.Warning
        | LanguageDiagnosticSeverity.Information -> Severity.Info

    let toKernelSpan (path: string) (text: string) (span: TextSpan) : AIGuiders.Platform.Modeling.Language.SourceSpan =
        let sl, sc = RuleChecks.positionOf text span.Start
        let el, ec = RuleChecks.positionOf text span.End
        { Path = path
          Line = sl + 1
          Column = sc + 1
          EndLine = el + 1
          EndColumn = ec + 1 }

    let toKernelDiagnostic (languageName: string) (path: string) (diag: Core.LanguageDiagnostic) : AIGuiders.Platform.Modeling.Language.LanguageDiagnostic =
        { Id = diag.Code |> Option.defaultValue "LP000"
          Severity = mapSeverity diag.Severity
          Message = diag.Message
          Span =
            { Path = path
              Line = diag.Span.Line + 1
              Column = diag.Span.Character + 1
              EndLine = diag.Span.EndLine + 1
              EndColumn = diag.Span.EndCharacter + 1 }
          Tags = [||]
          Language = languageName }

    let diagnosticsFromCompilation (alphabet: LanguageAlphabet) (result: CompilationResult) : DiagnosticsResult =
        { Diagnostics =
            result.Diagnostics
            |> Array.map (fun d -> toKernelDiagnostic alphabet.Name d.Path d.Diagnostic) }

    let diagnosticsForText
        (alphabet: LanguageAlphabet)
        (registry: UnitProjectorRegistry)
        (path: string)
        (text: string)
        : DiagnosticsResult =
        let opts = { LanguageCompileOptions.defaultFor alphabet with IncludeStdlib = false }
        let res = LanguageCompiler.compileInMemory alphabet registry opts [ (path, text) ]
        diagnosticsFromCompilation alphabet res

    let rec private projectNodeSymbol (path: string) (text: string) (containerName: string) (node: SurfaceAstNode) : LanguageSymbol option =
        let mk name kind span children =
            Some
                { Name = name
                  Kind = kind
                  Span = toKernelSpan path text span
                  Container = containerName
                  Children = children }

        match node with
        | SurfaceAstNode.ModuleDeclaration m ->
            let label = $"{m.Directive.Kind} {m.Directive.Identifier}"
            let children = m.Members |> Array.choose (projectNodeSymbol path text label)
            mk label "Module" m.Span children
        | SurfaceAstNode.BlockDeclaration b ->
            let label =
                match b.Opener with
                | BlockOpener.Named(kw, bid) -> $"{kw} {bid}"
                | BlockOpener.Anonymous kw -> kw
            let children = b.Members |> Array.choose (projectNodeSymbol path text label)
            mk label "Block" b.Span children
        | SurfaceAstNode.PropertyAssignment p ->
            mk p.Key "Property" p.Span [||]
        | SurfaceAstNode.TypeFieldDeclaration f ->
            mk f.FieldName "Field" f.Span [||]
        | SurfaceAstNode.PortDeclaration p ->
            mk p.PortName "Port" p.Span [||]
        | _ -> None

    let documentSymbols
        (alphabet: LanguageAlphabet)
        (grammars: LineGrammarDescriptor list)
        (path: string)
        (text: string)
        : DocumentSymbolsResult =
        let tree = SurfaceSyntax.parseWithGrammars grammars alphabet text
        let children =
            SurfaceAst.members tree.Root
            |> Array.choose (projectNodeSymbol path text "")
        { Root =
            { Name = path
              Kind = "File"
              Span = toKernelSpan path text (SurfaceAst.span tree.Root)
              Container = ""
              Children = children } }

    let private offsetOfLineCol (text: string) (line1Based: int) (col1Based: int) : int =
        let targetLine = max 0 (line1Based - 1)
        let targetCol = max 0 (col1Based - 1)
        let mutable curLine = 0
        let mutable i = 0
        while i < text.Length && curLine < targetLine do
            if text.[i] = '\n' then
                curLine <- curLine + 1
            i <- i + 1
        min text.Length (i + targetCol)

    let completionsAt
        (alphabet: LanguageAlphabet)
        (config: GrammarConfig)
        (grammars: LineGrammarDescriptor list)
        (text: string)
        (line1Based: int)
        (col1Based: int)
        : CompletionsResult =
        let tree = SurfaceSyntax.parseWithGrammars grammars alphabet text
        let offset = offsetOfLineCol text line1Based col1Based
        let query = GrammarGraph.expectedAt alphabet config tree offset
        let items =
            query.Expectations
            |> List.collect (fun exp ->
                match exp with
                | GrammarExpectation.ValueDomain(_, values) ->
                    values
                    |> List.map (fun v ->
                        { Label = v
                          Kind = "Value"
                          Detail = "Allowed value"
                          InsertText = v })
                | other ->
                    let label, kind, detail = GrammarGraph.describeExpectation other
                    [ { Label = label
                        Kind = kind
                        Detail = detail
                        InsertText = label } ])
            |> List.filter (fun item ->
                String.IsNullOrEmpty query.Prefix
                || item.Label.StartsWith(query.Prefix, StringComparison.OrdinalIgnoreCase))
            |> Array.ofList
        { Items = items }
