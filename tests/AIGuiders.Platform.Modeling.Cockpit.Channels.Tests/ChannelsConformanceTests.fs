module AIGuiders.Platform.Modeling.Cockpit.Channels.Tests.ConformanceTests

open System.Text.Json
open Xunit
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Paths
open AIGuiders.Platform.Modeling.Cockpit.Channels
open AIGuiders.Platform.Modeling.Cockpit.DataBus
open AIGuiders.Platform.Modeling.Cockpit.Las
open AIGuiders.Platform.Modeling.Cockpit.Cds
open AIGuiders.Platform.Modeling.Cockpit.Ids
open AIGuiders.Platform.Modeling.Cockpit.Composition
open AIGuiders.Platform.Modeling.Presentation

[<Fact>]
let ``Lamp algebra: severity rank W < C < A`` () =
    Assert.True (AnnunciatorLamp.severityRank Ok < AnnunciatorLamp.severityRank Advisory)
    Assert.True (AnnunciatorLamp.severityRank Advisory < AnnunciatorLamp.severityRank Caution)
    Assert.True (AnnunciatorLamp.severityRank Caution < AnnunciatorLamp.severityRank Critical)

[<Fact>]
let ``Lamp algebra: maxLevel drives master lamp`` () =
    let strip =
        [ { Id = "a1"; Title = "t1"; Detail = "d"; Level = Ok; LampShortLabel = "OK" }
          { Id = "a2"; Title = "t2"; Detail = "d"; Level = Critical; LampShortLabel = "A" } ]
    Assert.Equal(Critical, AnnunciatorLamp.maxLevel strip)
    Assert.Equal(Ok, AnnunciatorLamp.maxLevel [])

[<Fact>]
let ``EnvReadiness: mergeExtension keeps core first, skips empty`` () =
    let core =
        { Rows =
            [ { Id = EnvironmentReadinessCellIds.Agent
                Title = "agent"
                Detail = "d"
                Level = Ok
                LampShortLabel = "G" } ] }
    let ext =
        [ { Id = "e1"; Title = "x"; Detail = "d"; Level = Advisory; LampShortLabel = "X" } ]
    let merged = EnvironmentReadiness.mergeExtension core ext
    Assert.Equal(2, List.length merged.Rows)
    Assert.Equal(EnvironmentReadinessCellIds.Agent, (List.head merged.Rows).Id)
    Assert.Equal(core, EnvironmentReadiness.mergeExtension core [])

[<Fact>]
let ``IdeHealth: decideScope — project iff startup AND signal`` () =
    let pid = ProjectId.create (LogicalPath.Create "src/Module.fsproj")
    let project = IdeHealth.decideScope (Some pid) false true
    Assert.Equal(IdeHealthScopeDecision.ProjectScope pid, project)

    let solution = IdeHealth.decideScope None false true
    Assert.Equal(IdeHealthScopeDecision.SolutionScope, solution)

    let noSignal = IdeHealth.decideScope (Some pid) false false
    Assert.Equal(IdeHealthScopeDecision.SolutionScope, noSignal)

[<Fact>]
let ``IdeHealth: classifyDebug idle/running/paused`` () =
    Assert.Equal(DebugIdle, IdeHealth.classifyDebug false false 0 0)
    Assert.Equal(DebugRunning, IdeHealth.classifyDebug true false 0 0)
    Assert.Equal(DebugPaused(3, 2), IdeHealth.classifyDebug true true 3 2)

[<Fact>]
let ``Ids: hit shape + score sort`` () =
    let h1 = IdsFeatureHit.make "go build" 5 "cdp_build"
    let h2 = IdsFeatureHit.make "go test" 9 "cdp_test"
    Assert.Equal("go build", h1.Go)
    let sorted = IdsFeatureHit.byScoreDesc [ h1; h2 ] |> List.ofSeq
    Assert.Equal("cdp_test", (List.head sorted).Tool)

[<Fact>]
let ``QRH: relatedMinusHot filters hot, keeps order, caps 4`` () =
    let suggest =
        { HotId = "qrh-nav"
          RelatedIds = [ "qrh-sys"; "qrh-nav"; ""; "qrh-chk"; "qrh-gates"; "qrh-ecl" ]
          Pulse = "qrh" }
    let related = Qrh.relatedMinusHot suggest
    Assert.Equal(4, related.Length)
    Assert.Equal<string>([ "qrh-sys"; "qrh-chk"; "qrh-gates"; "qrh-ecl" ], related)

[<Fact>]
let ``QRH: page shape surfaces (shelf taxonomy)`` () =
    let page: QrhPage =
        { Id = "qrh-nav"
          Shelf = "systems"
          Title = "Navigation"
          Condition = "always"
          Signals = []
          MemoryItems = [ "goto nav" ]
          Steps = [ { Text = "Open nav"; Go = "nav"; Action = null } ]
          Related = []
          PackAnchors = []
          LlmCue = null
          Builtin = true }
    Assert.Equal("systems", page.Shelf)
    Assert.Equal(1, page.Steps.Length)

[<Fact>]
let ``ArchBoard: canonical circuit chain transport→surface`` () =
    let chain = ArchBoard.canonicalChain
    Assert.Equal(6, chain.Length)
    // first link feeds ccu, last projects to surface
    let (from0, to0, _) = List.head chain
    Assert.Equal("transport-ingest", from0)
    let (_, toLast, kindLast) = List.last chain
    Assert.Equal("surf-core", toLast)
    Assert.Equal("projects", kindLast)

[<Fact>]
let ``ArchBoard: doc shape round-trip`` () =
    let doc: ArchBoardDoc =
        { Title = "as-built · cdp"
          Mode = "as_built"
          Profile = "cide"
          UpdatedUtc = "2026-09-06T22:00:00Z"
          Roles =
            [ { Id = "ccu-core"; Role = "ccu"; Status = "done"; Note = "units" }
              { Id = "cds-core"; Role = "cds"; Status = "open"; Note = "" } ]
          Edges = [ { FromRoleId = "ccu-core"; ToRoleId = "cds-core"; Kind = "feeds" } ]
          FocusRoleId = "ccu-core" }
    Assert.Equal(2, doc.Roles.Length)
    Assert.Equal("ccu-core", doc.Roles[0].Id)
    Assert.Equal(1, doc.Edges.Length)

[<Fact>]
let ``Composition: seats scene schema surfaces`` () =
    let scene =
        { SchemaVersion = "1"
          Mfd = "SolutionExplorer"
          View = JsonElement()
          Seats = JsonElement()
          Session = JsonElement()
          Instrument = Absent
          Alert = Absent
          Pressure = Absent
          Next = JsonElement()
          Focus = Absent
          Go = Absent
          Warm = Absent
          Pins = [ "c1" ]
          Layouts = [ "code+git" ]
          ThrashNote = ""
          Loci = Absent
          GoVerbs = [] }
    Assert.Equal("SolutionExplorer", scene.Mfd)
    Assert.Equal(2, scene.Pins.Length + scene.Layouts.Length)

// ── CDS Circuit — routing eval (parity with CDP AttentionRoutingUnit) ──

let private input (mfdExplicit: string | null) (goVerb: string | null) seatsMode (defaultMfd: string | null) =
    { MfdExplicit = mfdExplicit
      GoVerb = goVerb
      SeatsMode = seatsMode
      DefaultMfd = defaultMfd }

[<Fact>]
let ``CDS routing: explicit MFD wins, unknown page falls to nav`` () =
    let d = CdsRouting.route (input "sys" null false "mfd")
    Assert.Equal("sys", d.Mfd)

    let unknown = CdsRouting.route (input "bogus" null false "mfd")
    Assert.Equal("nav", unknown.Mfd)

[<Fact>]
let ``CDS routing: seats-mode defaults to nav, else default MFD`` () =
    let seats = CdsRouting.route (input null null true "mfd")
    Assert.Equal("nav", seats.Mfd)

    let plain = CdsRouting.route (input null null false "gates")
    Assert.Equal("gates", plain.Mfd)

    let unknownDefault = CdsRouting.route (input null null false "mfd")
    Assert.Equal("nav", unknownDefault.Mfd)

[<Fact>]
let ``CDS routing: go-verb page routes and forces nav on nav`` () =
    let sys = CdsRouting.route (input null "sys" false "mfd")
    Assert.Equal("sys", sys.Mfd)
    Assert.Equal("sys", sys.GoVerb)

    let nav = CdsRouting.route (input null "nav" false "mfd")
    Assert.Equal("nav", nav.Mfd)
    Assert.Equal("", nav.GoVerb)
    Assert.True nav.DeskDetailNavForced

[<Fact>]
let ``CDS routing: layout verbs null out, page+goVerb promotes`` () =
    let layout = CdsRouting.route (input null "layout" false "mfd")
    Assert.Equal("nav", layout.Mfd)
    Assert.Equal("", layout.GoVerb)

    let promoted = CdsRouting.route (input "chk" null false "mfd")
    Assert.Equal("chk", promoted.Mfd)
    Assert.Equal("chk", promoted.GoVerb)

[<Fact>]
let ``CDS desk detail: focus escalates slim to nav, omit clamps, unknown clamps`` () =
    let focused = CdsRouting.resolveDeskDetail "slim" "buffer:doc-1"
    Assert.Equal("nav", focused.DeskDetail)
    Assert.True focused.WantNav

    let omit = CdsRouting.resolveDeskDetail "omit" ""
    Assert.Equal("slim", omit.DeskDetail)
    Assert.False omit.WantNav

    let compact = CdsRouting.resolveDeskDetail "compact" ""
    Assert.Equal("slim", compact.DeskDetail)

    let full = CdsRouting.resolveDeskDetail "full" ""
    Assert.Equal("full", full.DeskDetail)
    Assert.True full.WantNav

[<Fact>]
let ``LAS: darkCockpit filters Ok, summarize computes master and counts`` () =
    let items =
        [ { Id = "build"; Title = "Build"; Detail = "ok"; Level = Ok; LampShortLabel = "BLD" }
          { Id = "tests"; Title = "Tests"; Detail = "2 failed"; Level = Critical; LampShortLabel = "TST" }
          { Id = "lsp"; Title = "LSP"; Detail = "loading"; Level = Advisory; LampShortLabel = "LSP" } ]

    let snap = LasAlgebra.summarize items
    Assert.Equal(Critical, snap.MasterLevel)
    Assert.Equal(2, snap.ActiveLamps.Length)
    Assert.Equal("tests", snap.ActiveLamps[0].Id)
    Assert.Equal("lsp", snap.ActiveLamps[1].Id)
    Assert.Equal(1, snap.CriticalCount)
    Assert.Equal(0, snap.CautionCount)
    Assert.Equal(1, snap.AdvisoryCount)

    let updated =
        items
        |> LasAlgebra.upsert { Id = "tests"; Title = "Tests"; Detail = "all green"; Level = Ok; LampShortLabel = "TST" }
        |> LasAlgebra.remove "lsp"
        |> LasAlgebra.summarize

    Assert.Equal(Ok, updated.MasterLevel)
    Assert.Empty(updated.ActiveLamps)

[<Fact>]
let ``LAS: unacknowledgedLit excludes Ok and acknowledged entries`` () =
    let entries =
        [ { Item = { Id = "a"; Title = "A"; Detail = ""; Level = Ok; LampShortLabel = "A" }; SourceId = "s"; Acknowledged = false }
          { Item = { Id = "b"; Title = "B"; Detail = ""; Level = Caution; LampShortLabel = "B" }; SourceId = "s"; Acknowledged = true }
          { Item = { Id = "c"; Title = "C"; Detail = ""; Level = Critical; LampShortLabel = "C" }; SourceId = "s"; Acknowledged = false } ]

    let unacked = LasAlgebra.unacknowledgedLit entries
    let single = Assert.Single(unacked)
    Assert.Equal("c", single.Item.Id)

[<Fact>]
let ``DisplayCDS: (P)(F)(M) knows all 3 displays and routes instruments to their surface`` () =
    let parsed = TopologyNotation.parse "(P)(F)(M)"
    Assert.True(parsed.IsSuccess)
    let topology = parsed.Topology.Value

    let surfaces =
        [ { SurfaceId = "pfd-nav"; DisplayRole = AttentionDisplayRole.Pfd; HostId = "host-0"; InstrumentIds = [ "explorer"; "las" ]; ActiveInstrumentId = "explorer" }
          { SurfaceId = "forward-editor"; DisplayRole = AttentionDisplayRole.Forward; HostId = "host-1"; InstrumentIds = [ "editor" ]; ActiveInstrumentId = "editor" }
          { SurfaceId = "mfd-diag"; DisplayRole = AttentionDisplayRole.Mfd; HostId = "host-2"; InstrumentIds = [ "problems"; "tests" ]; ActiveInstrumentId = "problems" } ]

    let catalog =
        [ { InstrumentId = "problems"; Title = "Problems"; DefaultDisplay = AttentionDisplayRole.Mfd; FallbackDisplay = AttentionDisplayRole.Forward; Projection = InstrumentProjectionKind.FaceAndKorry; PreferredSurfaceId = "mfd-diag" }
          { InstrumentId = "explorer"; Title = "Explorer"; DefaultDisplay = AttentionDisplayRole.Pfd; FallbackDisplay = AttentionDisplayRole.Forward; Projection = InstrumentProjectionKind.Face; PreferredSurfaceId = "pfd-nav" } ]

    let inventory = DisplayCds.inventoryFromTopology topology surfaces catalog DisplayRoutingPolicy.Empty
    Assert.True(DisplayCds.hasDisplay inventory AttentionDisplayRole.Pfd)
    Assert.True(DisplayCds.hasDisplay inventory AttentionDisplayRole.Forward)
    Assert.True(DisplayCds.hasDisplay inventory AttentionDisplayRole.Mfd)
    Assert.Equal<string>([ "problems"; "tests" ], DisplayCds.instrumentsOnDisplay inventory AttentionDisplayRole.Mfd)

    let decision = DisplayCds.routeAttention inventory { InstrumentId = "problems"; TargetDisplay = AttentionDisplayRole.Unknown; SurfaceId = null; ShowFace = true }
    Assert.True(decision.Accepted)
    Assert.Equal(AttentionDisplayRole.Mfd, decision.DisplayRole)
    Assert.Equal("mfd-diag", decision.SurfaceId)
    Assert.False(decision.UsedFallbackDisplay)
    Assert.True(decision.BringToFront)

[<Fact>]
let ``DisplayCDS: single topology uses configured DisplayRoutingPolicy and refuses when unconfigured`` () =
    let parsed = TopologyNotation.parse "single"
    Assert.True(parsed.IsSuccess)
    let topology = parsed.Topology.Value

    let surfaces =
        [ { SurfaceId = "single-main"; DisplayRole = AttentionDisplayRole.Forward; HostId = "single"; InstrumentIds = [ "editor"; "problems" ]; ActiveInstrumentId = "editor" } ]

    let catalog =
        [ { InstrumentId = "problems"; Title = "Problems"; DefaultDisplay = AttentionDisplayRole.Mfd; FallbackDisplay = AttentionDisplayRole.Forward; Projection = InstrumentProjectionKind.FaceAndKorry; PreferredSurfaceId = "mfd-diag" } ]

    let unconfigured = DisplayCds.inventoryFromTopology topology surfaces catalog DisplayRoutingPolicy.Empty
    Assert.False((DisplayCds.routeAttention unconfigured { InstrumentId = "problems"; TargetDisplay = AttentionDisplayRole.Unknown; SurfaceId = null; ShowFace = false }).Accepted)

    let policy =
        { FallbackOrder = [ AttentionDisplayRole.Forward ]
          SingleHostRole = AttentionDisplayRole.Forward
          DefaultSurfaceId = "single-main" }

    let inventory = DisplayCds.inventoryFromTopology topology surfaces catalog policy
    Assert.False(DisplayCds.hasDisplay inventory AttentionDisplayRole.Mfd)
    Assert.True(DisplayCds.hasDisplay inventory AttentionDisplayRole.Forward)

    let decision = DisplayCds.routeAttention inventory { InstrumentId = "problems"; TargetDisplay = AttentionDisplayRole.Unknown; SurfaceId = null; ShowFace = false }
    Assert.True(decision.Accepted)
    Assert.Equal(AttentionDisplayRole.Forward, decision.DisplayRole)
    Assert.Equal("single-main", decision.SurfaceId)
    Assert.True(decision.UsedFallbackDisplay)
    Assert.False(decision.BringToFront)