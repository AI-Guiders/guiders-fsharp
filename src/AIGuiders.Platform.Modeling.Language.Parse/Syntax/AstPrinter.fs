namespace AIGuiders.Platform.Modeling.Language.Parse.Syntax

open System
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Language.Parse.Formatting
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>Pure AST synthesis helpers and AST -> text projection.</summary>
module AstPrinter =

    let private emptySpan = TextSpan.Create 0 0

    let mkToken (kind: LanguageSyntaxKind) (lexKind: TokenKind) (kw: CoreKeyword option) (text: string) (value: string) : SyntaxToken =
        { Kind = kind
          LexKind = lexKind
          Keyword = kw
          Text = text
          Value = value
          Span = emptySpan }

    let keyword (alphabet: LanguageAlphabet) (text: string) : SyntaxToken =
        mkToken LanguageSyntaxKind.Keyword TokenKind.Ident (CoreKeyword.tryParse alphabet text) text text

    let ident (text: string) : SyntaxToken =
        mkToken LanguageSyntaxKind.Identifier TokenKind.Ident None text text

    let stringLit (value: string) : SyntaxToken =
        let escaped = value.Replace("\"", "\\\"")
        mkToken LanguageSyntaxKind.String TokenKind.String None $"\"{escaped}\"" value

    let eqTok () : SyntaxToken =
        mkToken LanguageSyntaxKind.Operator TokenKind.Eq None "=" "="

    let synthesizeEndBlock (alphabet: LanguageAlphabet) (nextId: unit -> NodeId) (endKeyword: string) (endId: string option) : SurfaceAstNode =
        let tokens =
            match endId with
            | Some eid -> [| keyword alphabet "end"; keyword alphabet endKeyword; ident eid |]
            | None -> [| keyword alphabet "end"; keyword alphabet endKeyword |]

        SurfaceAstNode.EndBlock
            { Id = nextId ()
              Span = emptySpan
              EndKeyword = endKeyword
              EndId = endId
              Tokens = tokens }

    let synthesizeProperty (nextId: unit -> NodeId) (key: string) (valueTokens: SyntaxToken[]) (value: PropertyValueSyntax) : SurfaceAstNode =
        let keyToks = [| ident key |]
        let eq = eqTok ()
        let allToks = Array.concat [ keyToks; [| eq |]; valueTokens ]
        SurfaceAstNode.PropertyAssignment
            { Id = nextId ()
              Span = emptySpan
              KeyPath = DotSyntax.parse key
              Key = key
              Value = value
              ValueText = value.Text
              KeyTokens = keyToks
              EqualsToken = eq
              ValueTokens = valueTokens
              Tokens = allToks }

    let synthesizeBlock
        (alphabet: LanguageAlphabet)
        (nextId: unit -> NodeId)
        (opener: BlockOpener)
        (children: SurfaceAstNode[])
        (includeEnd: bool)
        : SurfaceAstNode =
        let headerTokens =
            match opener with
            | BlockOpener.Named(kw, bid) -> [| keyword alphabet kw; ident bid |]
            | BlockOpener.Anonymous kw -> [| keyword alphabet kw |]

        let members =
            if includeEnd then
                Array.append children [| synthesizeEndBlock alphabet nextId opener.Keyword opener.Identifier |]
            else
                children

        SurfaceAstNode.BlockDeclaration
            { Id = nextId ()
              Span = emptySpan
              Opener = opener
              Bodyless = false
              HeaderSpan = emptySpan
              Tokens = headerTokens
              Members = members }

    let synthesizeModule
        (alphabet: LanguageAlphabet)
        (nextId: unit -> NodeId)
        (kind: string)
        (moduleId: string)
        (members: SurfaceAstNode[])
        : SurfaceAstNode =
        SurfaceAstNode.ModuleDeclaration
            { Id = nextId ()
              Span = emptySpan
              Directive = ModuleDirective.Module(kind, moduleId)
              HeaderSpan = emptySpan
              Tokens =
                  [| mkToken LanguageSyntaxKind.ModuleHeader TokenKind.Ident (Some CoreKeyword.Module) "module" "module"
                     keyword alphabet kind
                     ident moduleId |]
              Members = members }

    let print (root: SurfaceAstNode) (options: FormatOptions) : string =
        let rendered = BlockFormatter.formatNode root options
        let nl = FormatOptions.newLine options
        if String.IsNullOrEmpty rendered then ""
        elif options.InsertFinalNewline && not (rendered.EndsWith(nl, StringComparison.Ordinal)) then rendered + nl
        else rendered
