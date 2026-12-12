# Architecture Decision Records — guiders-fsharp

**Current topology:** [CURRENT-STATE.md](../CURRENT-STATE.md) · **Lifecycle:** [status-lifecycle.md](./status-lifecycle.md) (Accepted vs Implemented).

## Index

| ADR | Title | Status | Implementation notes |
|-----|-------|--------|----------------------|
| [0001](./GUIDERS-FSHARP-ADR-0001-gdl-spine-ownership.md) | GDL spine ownership | Accepted | Modeling mirror in progress |
| [0002](./GUIDERS-FSHARP-ADR-0002-model-guild-fsharp-ownership.md) | Modeling guild F# ownership | Accepted · In progress | Wave B–D rename ongoing |
| [0003](./GUIDERS-FSHARP-ADR-0003-model-extraction-matrix.md) | Model extraction matrix | Accepted | Correspondence + Navigation + Combinations core (C2/C3) shipped; Graph + Overlay models + Conformance next |
| [0004](./GUIDERS-FSHARP-ADR-0004-ide-session-modeling-ownership.md) | Ide Session modeling SSOT | Accepted · Implemented | `Modeling.Ide.Session` v0: graph, WF, refactor, orchestrator |
| [0005](./GUIDERS-FSHARP-ADR-0005-federation-reframe-cdp-features.md) | Federation reframe CDP | Accepted · In progress | CDP `cdp_ide_session_scene` dogfood; Correspondence + Navigation modeling shipped |
| [0006](./GUIDERS-FSHARP-ADR-0006-adr-lifecycle-verifiable-facts.md) | ADR lifecycle as Correspondence | Accepted | Correspondence L1′/L3; kinds in wire JSON |
| [0007](./GUIDERS-FSHARP-ADR-0007-open-build-ssot-ftc-correspondence.md) | Open build SSOT — FTC + Correspondence | Draft | P0 F# first-class; MSBuild as legacy port |
| [0008](./GUIDERS-FSHARP-ADR-0008-invocation-surfaces-model.md) | Invocation surfaces F# model | Accepted · I0 | `Modeling.Invocation` — SurfaceId, registry, pipeline DU |
| [0009](./GUIDERS-FSHARP-ADR-0009-document-open-language-profile-routing.md) | Document open → language profile routing | Accepted · Implemented | `IDocumentLanguageProfile` (Code Center plugin routing) |
| [0010](./GUIDERS-FSHARP-ADR-0010-property-based-testing-conformance.md) | Property-based conformance (FsCheck) | Accepted | Conformance laws `∀…` (`FsCheck 3.6.0`) |
| [0012](./GUIDERS-FSHARP-ADR-0012-parametric-language-spine-from-dashspec.md) | Parametric language spine $\mathcal{L}(\Sigma)$ from `DashSpec.Modeling.Parse` | Accepted · Implemented | Branch `feat/lang-generalize`: `Language.Parse` microkernel over `dash-spec @ d2836e95` (`LanguageObjectRef`, `WiringGraph`, `GrammarGraph`, `TextBoundaryInvariantTests`) |
| [modeling/graphs/parametric-graph-kernel](./modeling/graphs/parametric-graph-kernel.md) | Parametric Graph and Syntax-Tree Kernel (`AIGuiders.Platform.Modeling.Graphs`) | Accepted · In progress | DOD ADR v2 (`schema_version: 2`); `Modeling.Graphs` shipped + `Ide.Session` wired; `lang-spec` / `dash-spec` / `arch-spec` next |

## Related

- Math: [ide-session axioms](../math/ide-session-axioms-v0.md)
- Platform: [GUIDERS-ADR-0062](https://github.com/AI-Guiders/guiders-dotnet-platform/blob/main/docs/adr/GUIDERS-ADR-0062-ide-solution-session-orchestrator.md)