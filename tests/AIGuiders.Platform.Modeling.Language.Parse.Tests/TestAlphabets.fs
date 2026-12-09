namespace AIGuiders.Platform.Modeling.Language.Parse.Tests

open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// Two independent language alphabets Sigma used to prove L(Sigma) engine neutrality (GUIDERS-FSHARP-ADR-0012).
module TestAlphabets =

    let private miniDashUnitsTable =
        """| unit | import_as | role |
|---|---|---|
| dashboard | dashboards | root |
| section | sections | consumer |
| flow | flows | declaration |
| types | types | declaration |
| layout | layouts | declaration |"""

    let private miniDashSubgrammarsTable =
        """| id | kind | operators | scopes | ast_node |
|---|---|---|---|---|
| flow_link_grammar | graph | flow_arrow | flow, card | FlowLinkDeclaration |
| port_grammar | signature | colon, eq | ports | PortDeclaration |
| type_field_grammar | schema | - | type | TypeFieldDeclaration |
| grid_grammar | matrix | empty_cell, colon | layout, grid | GridRowDeclaration |"""

    let private miniDashOperatorsTable =
        """| id | syntax | composition | kind | scopes |
|---|---|---|---|---|
| flow_arrow | -> | minus + greater | composite | flow, card |
| empty_cell | [] | lbracket + rbracket | composite | layout, grid |
| dot_dot | .. | dot + dot | composite | filter |"""

    let miniDash : LanguageAlphabet =
        { LanguageAlphabet.empty "mini-dash" with
            ModuleKeywords = set [ "dashboard"; "section"; "flow"; "types"; "layout"; "template" ]
            HeaderOnlyModuleKeywords = set [ "section" ]
            NamedBlockKeywords = set [ "card"; "diagram"; "source"; "type"; "page" ]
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
            Subgrammars = SubgrammarRegistry.ofTables miniDashOperatorsTable miniDashSubgrammarsTable
            Units = UnitManifest.ofPipeTable miniDashUnitsTable }
        |> LanguageAlphabet.normalize

    let private miniGdlUnitsTable =
        """| unit | import_as | role |
|---|---|---|
| deck | decks | root |
| catalog | catalogs | declaration |
| topology | topologies | declaration |"""

    let miniGdl : LanguageAlphabet =
        { LanguageAlphabet.empty "mini-gdl" with
            ModuleKeywords = set [ "deck"; "catalog"; "topology" ]
            NamedBlockKeywords = set [ "slot"; "route"; "lane" ]
            AnonymousBlockKeywords = set [ "bindings"; "commands"; "rules" ]
            ControlKeywords = set [ "target"; "weight"; "gesture"; "priority" ]
            CompositeBlockHeaders =
                [ ([| "command"; "bind" |], "bindings") ]
            ColonWeightedBlockKeywords = Set.empty
            UnitHeaderAliases = []
            SuppressChildBlocksIn = set [ "commands" ]
            AllowedSubBlocksByContainer = Map.empty
            PrefixLiterals = []
            IdentLiterals = []
            LiteralKindsAsNumberSyntax = Set.empty
            LiteralKindsAsStringSyntax = Set.empty
            Subgrammars = SubgrammarRegistry.empty
            Units = UnitManifest.ofPipeTable miniGdlUnitsTable }
        |> LanguageAlphabet.normalize
