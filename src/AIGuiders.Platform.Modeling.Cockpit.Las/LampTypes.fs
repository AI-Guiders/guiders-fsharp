namespace AIGuiders.Platform.Modeling.Cockpit.Las

open AIGuiders.Platform.Modeling.Gdl.Presentation

/// <summary>W/C/A annunciator lamp level (ADR 0021 / EICAS grammar).</summary>
type AnnunciatorLampLevel =
    | Ok
    | Advisory
    | Caution
    | Critical

/// <summary>One annunciator / Korry cell on a lamp strip (ADR 0063).</summary>
[<CLIMutable>]
type AnnunciatorLampItem =
    { Id: string
      Title: string
      Detail: string
      Level: AnnunciatorLampLevel
      LampShortLabel: string }

/// <summary>Static registration metadata for a LAS lamp cell.</summary>
[<CLIMutable>]
type LasLampDescriptor =
    { Id: string
      ShortLabel: string
      Title: string
      SourceId: string
      PreferredDisplay: AttentionDisplayRole
      Acknowledgeable: bool }

/// <summary>Tracked lamp cell with source ownership and operator acknowledgement state.</summary>
[<CLIMutable>]
type LasLampEntry =
    { Item: AnnunciatorLampItem
      SourceId: string
      Acknowledged: bool }

/// <summary>Aggregated strip snapshot produced by LAS for EICAS/PFD Korry strips and agent pulse.</summary>
[<CLIMutable>]
type LasStripSnapshot =
    { MasterLevel: AnnunciatorLampLevel
      ActiveLamps: AnnunciatorLampItem list
      AllLamps: AnnunciatorLampItem list
      CriticalCount: int
      CautionCount: int
      AdvisoryCount: int }
