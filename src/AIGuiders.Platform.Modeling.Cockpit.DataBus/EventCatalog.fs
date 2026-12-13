namespace AIGuiders.Platform.Modeling.Cockpit.DataBus

open System
open AIGuiders.Platform.Modeling.Core.Identity

/// <summary>Typed Git branch name (never a detached raw string bag).</summary>
[<Struct; StructuralEquality; StructuralComparison>]
type BranchName =
    | NamedBranch of name: string
    | DetachedHead

module BranchName =
    let create (raw: string | null) =
        if String.IsNullOrWhiteSpace raw then DetachedHead else NamedBranch(raw.Trim())

    let toText =
        function
        | NamedBranch name -> name
        | DetachedHead -> "HEAD"

/// <summary>Pure domain Git working-tree health without UI string formatting.</summary>
type GitWorkingTreeStatus =
    | NoRepository
    | Clean of branch: BranchName * head: CommitRef option
    | Dirty of branch: BranchName * changedCount: int * head: CommitRef option

/// <summary>Pure domain build health state.</summary>
type BuildHealthStatus =
    | BuildIdle
    | BuildRunning
    | BuildSucceeded of exitCode: int option
    | BuildFailed of exitCode: int option

/// <summary>Pure domain test execution health state.</summary>
type TestRunStatus =
    | TestsIdle
    | TestsRunning
    | TestsPassed of passed: int * total: int
    | TestsFailed of failed: int * passed: int * total: int
    | TestsImpacted of impactedCount: int

/// <summary>Pure domain debug session health state.</summary>
type DebugHealthStatus =
    | DebugIdle
    | DebugRunning
    | DebugPaused of frameCount: int * variableCount: int

/// <summary>Stable event id for bus catalog and dispatch policy (C# type name parity).</summary>
type EventId =
    | BuildStateChanged
    | TestsStateChanged
    | DebugStateChanged
    | GitStateChanged
    | IdeHostStateChanged
    | StartupProjectPathChanged
    | DeskSurfaceBuilt
    | BuildStatusEvent
    | TestsStatusEvent
    | DebugStatusEvent
    | GitStatusEvent
    | StartupProjectEvent

    member this.TypeName =
        match this with
        | BuildStateChanged -> "BuildStateChanged"
        | TestsStateChanged -> "TestsStateChanged"
        | DebugStateChanged -> "DebugStateChanged"
        | GitStateChanged -> "GitStateChanged"
        | IdeHostStateChanged -> "IdeHostStateChanged"
        | StartupProjectPathChanged -> "StartupProjectPathChanged"
        | DeskSurfaceBuilt -> "DeskSurfaceBuilt"
        | BuildStatusEvent -> "BuildStatusEvent"
        | TestsStatusEvent -> "TestsStatusEvent"
        | DebugStatusEvent -> "DebugStatusEvent"
        | GitStatusEvent -> "GitStatusEvent"
        | StartupProjectEvent -> "StartupProjectEvent"

module EventId =
    let tryParse (name: string) =
        match name with
        | "BuildStateChanged" -> Some BuildStateChanged
        | "TestsStateChanged" -> Some TestsStateChanged
        | "DebugStateChanged" -> Some DebugStateChanged
        | "GitStateChanged" -> Some GitStateChanged
        | "IdeHostStateChanged" -> Some IdeHostStateChanged
        | "StartupProjectPathChanged" -> Some StartupProjectPathChanged
        | "DeskSurfaceBuilt" -> Some DeskSurfaceBuilt
        | "BuildStatusEvent" -> Some BuildStatusEvent
        | "TestsStatusEvent" -> Some TestsStatusEvent
        | "DebugStatusEvent" -> Some DebugStatusEvent
        | "GitStatusEvent" -> Some GitStatusEvent
        | "StartupProjectEvent" -> Some StartupProjectEvent
        | _ -> None

    let all =
        [ BuildStateChanged
          TestsStateChanged
          DebugStateChanged
          GitStateChanged
          IdeHostStateChanged
          StartupProjectPathChanged
          DeskSurfaceBuilt
          BuildStatusEvent
          TestsStatusEvent
          DebugStatusEvent
          GitStatusEvent
          StartupProjectEvent ]

/// <summary>Pure domain DataBus event: build health transition.</summary>
type BuildStatusEvent = { Status: BuildHealthStatus }

/// <summary>Pure domain DataBus event: test run transition.</summary>
type TestsStatusEvent = { Status: TestRunStatus }

/// <summary>Pure domain DataBus event: git repository status + optional CommitRef.</summary>
type GitStatusEvent = { Status: GitWorkingTreeStatus }

/// <summary>Pure domain DataBus event: active startup project identity.</summary>
type StartupProjectEvent = { Project: ProjectId option }

[<CLIMutable>]
type BuildStateChanged =
    { IsBuilding: bool
      LastExitCode: Nullable<int>
      LastBuildSucceeded: Nullable<bool> }

[<CLIMutable>]
type TestsStateChanged = { Summary: string; ImpactedBadge: int }

[<CLIMutable>]
type GitStateChanged = { Line: string; CockpitShort: string }

[<CLIMutable>]
type IdeHostStateChanged =
    { CSharpLspProcessActive: bool
      MarkdownLspProcessActive: bool
      CSharpLspHostPresent: bool
      MarkdownLspHostPresent: bool }

    static member Empty =
        { CSharpLspProcessActive = false
          MarkdownLspProcessActive = false
          CSharpLspHostPresent = false
          MarkdownLspHostPresent = false }

[<CLIMutable>]
type StartupProjectPathChanged = { ProjectPath: string }

[<CLIMutable>]
type DeskSurfaceBuilt =
    { Mode: string
      SeatCount: int
      Go: string
      Utc: DateTimeOffset }

module EventCatalog =
    /// Events wired into IDE Health CCU fold (ADR 0097 quarry).
    let ideHealthEvents =
        [ BuildStateChanged
          TestsStateChanged
          DebugStateChanged
          GitStateChanged
          IdeHostStateChanged
          StartupProjectPathChanged ]
