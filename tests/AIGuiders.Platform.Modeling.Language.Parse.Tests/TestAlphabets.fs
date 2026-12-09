namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open System
open System.IO
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Two independent language alphabets Sigma loaded from `.ds` fixture manifests (GUIDERS-FSHARP-ADR-0012).
module TestAlphabets =

    let diskWorkspaceSource : ILanguageWorkspaceSource =
        { new ILanguageWorkspaceSource with
            member _.FileExists path = File.Exists path
            member _.DirectoryExists path = Directory.Exists path
            member _.TryReadText path =
                if File.Exists path then Some(File.ReadAllText path) else None
            member _.EnumerateFiles(directory, pattern, recursive) =
                if Directory.Exists directory then
                    let opt =
                        if recursive then SearchOption.AllDirectories else SearchOption.TopDirectoryOnly
                    Directory.EnumerateFiles(directory, pattern, opt) |> Seq.toArray
                else
                    [||] }

    let readFixture (relativePath: string) : string =
        let fullPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", relativePath)
        if not (File.Exists fullPath) then
            raise (FileNotFoundException($"Fixture not found: {fullPath}", fullPath))
        File.ReadAllText fullPath

    let miniDash : LanguageAlphabet =
        { LanguageAlphabet.empty "mini-dash" with
            UnitFileExtensions = [ ".ds" ]
            ProjectFileExtensions = [ ".dsproj" ]
            EntryKeywords = [ "host" ]
            ModuleKeywords = set [ "dashboard"; "section"; "flow"; "types"; "layout"; "template"; "registry"; "texts"; "project" ]
            HeaderOnlyModuleKeywords = set [ "section" ]
            NamedBlockKeywords = set [ "card"; "diagram"; "source"; "transformer"; "type"; "page" ]
            AnonymousBlockKeywords = set [ "filters"; "layout"; "ports"; "grid"; "chrome"; "click"; "report" ]
            ControlKeywords = set [ "show"; "use"; "title"; "color"; "range"; "when" ]
            CompositeBlockHeaders =
                [ ([| "layout"; "grid" |], "grid")
                  ([| "on"; "click" |], "click") ]
            ColonWeightedBlockKeywords = set [ "vstack"; "hstack" ]
            UnitHeaderAliases = [ ("template", "report", "template") ]
            SuppressChildBlocksIn = set [ "type"; "ports" ]
            AllowedSubBlocksByContainer =
                Map.ofList [ ("layout", set [ "grid"; "vstack"; "hstack"; "import" ]) ]
            PrefixLiterals =
                [ StandardLiteralClassifiers.hexColor
                  StandardLiteralClassifiers.relativeDay ]
            IdentLiterals =
                [ StandardLiteralClassifiers.timeShift
                  StandardLiteralClassifiers.ianaZone ]
            LiteralKindsAsNumberSyntax = set [ "hexcolor"; "relativeday"; "timeshift" ]
            LiteralKindsAsStringSyntax = set [ "ianazone" ]
            Subgrammars =
                SubgrammarRegistry.ofTables
                    (readFixture "mini-dash/operators.ds")
                    (readFixture "mini-dash/subgrammars.ds")
            Units = UnitManifest.ofPipeTable (readFixture "mini-dash/units.ds") }
        |> LanguageAlphabet.normalize

    let miniGdl : LanguageAlphabet =
        { LanguageAlphabet.empty "mini-gdl" with
            UnitFileExtensions = [ ".gdl" ]
            ProjectFileExtensions = [ ".gdlproj" ]
            EntryKeywords = [ "deck" ]
            ModuleKeywords = set [ "deck"; "catalog"; "topology"; "types"; "registry"; "project" ]
            NamedBlockKeywords = set [ "slot"; "route"; "lane"; "type" ]
            AnonymousBlockKeywords = set [ "bindings"; "commands"; "rules"; "ports" ]
            ControlKeywords = set [ "target"; "weight"; "gesture"; "priority" ]
            CompositeBlockHeaders =
                [ ([| "command"; "bind" |], "bindings") ]
            ColonWeightedBlockKeywords = Set.empty
            UnitHeaderAliases = []
            SuppressChildBlocksIn = set [ "commands"; "type"; "ports" ]
            AllowedSubBlocksByContainer = Map.empty
            PrefixLiterals = []
            IdentLiterals = []
            LiteralKindsAsNumberSyntax = Set.empty
            LiteralKindsAsStringSyntax = Set.empty
            Subgrammars = SubgrammarRegistry.empty
            Units = UnitManifest.ofPipeTable (readFixture "mini-gdl/units.gdl") }
        |> LanguageAlphabet.normalize
