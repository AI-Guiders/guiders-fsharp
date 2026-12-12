# AIGuiders.Platform.Modeling.Cockpit.Las

Lamp Annunciator System (LAS): pure W/C/A annunciator cell shapes, Dark Cockpit filtering, and master-lamp aggregation.

## What you get

- `AnnunciatorLampLevel` (`Ok` / `Advisory` / `Caution` / `Critical`)
- `AnnunciatorLampItem`, `LasLampDescriptor`, `LasLampEntry`, `LasStripSnapshot`
- `AnnunciatorLamp.severityRank`, `AnnunciatorLamp.maxLevel`
- `LasAlgebra.isLit`, `darkCockpit`, `bySeverityDesc`, `upsert`, `remove`, `summarize`, `unacknowledgedLit`
