namespace AIGuiders.Platform.Modeling.Gdl.Presentation

/// Compatibility type forwarders — canonical non-GDL domain lives in AIGuiders.Platform.Modeling.Presentation.
type AttentionDisplayRole = AIGuiders.Platform.Modeling.Presentation.AttentionDisplayRole
type ZoneComposeKind = AIGuiders.Platform.Modeling.Presentation.ZoneComposeKind
type TopologyArrangement = AIGuiders.Platform.Modeling.Presentation.TopologyArrangement
type LogicalDisplayHost = AIGuiders.Platform.Modeling.Presentation.LogicalDisplayHost
type PresentationTopology = AIGuiders.Platform.Modeling.Presentation.PresentationTopology
type TopologyGrammar = AIGuiders.Platform.Modeling.Presentation.TopologyGrammar
type TopologyParseResult = AIGuiders.Platform.Modeling.Presentation.TopologyParseResult
type PhysicalScreenSelectorKind = AIGuiders.Platform.Modeling.Presentation.PhysicalScreenSelectorKind
type PhysicalScreenSelector = AIGuiders.Platform.Modeling.Presentation.PhysicalScreenSelector
type DisplayHostBinding = AIGuiders.Platform.Modeling.Presentation.DisplayHostBinding
type DisplayBindingProfile = AIGuiders.Platform.Modeling.Presentation.DisplayBindingProfile

module PhysicalScreenSelector =
    let primary = AIGuiders.Platform.Modeling.Presentation.PhysicalScreenSelector.primary
    let byIndex = AIGuiders.Platform.Modeling.Presentation.PhysicalScreenSelector.byIndex
    let ultrawide = AIGuiders.Platform.Modeling.Presentation.PhysicalScreenSelector.ultrawide

[<RequireQualifiedAccess>]
module TopologyNotation =
    let parseWithGrammar = AIGuiders.Platform.Modeling.Presentation.TopologyNotation.parseWithGrammar
    let parse = AIGuiders.Platform.Modeling.Presentation.TopologyNotation.parse
