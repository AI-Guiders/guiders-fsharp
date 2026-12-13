namespace AIGuiders.Platform.Modeling.Cockpit.Channels

open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Cockpit.DataBus

/// <summary>Pure domain scope decision: solution-wide vs project-scoped (ADR 0095).</summary>
type IdeHealthScopeDecision =
    | SolutionScope
    | ProjectScope of project: ProjectId

module IdeHealth =

    /// Decision algebra: project scope iff startup project is set AND a project signal exists.
    let decideScope (startupProject: ProjectId option) (isBuilding: bool) (hasTestSignal: bool) : IdeHealthScopeDecision =
        match startupProject with
        | Some pid when isBuilding || hasTestSignal -> ProjectScope pid
        | _ -> SolutionScope

    /// Pure domain debug health classifier (display strings live strictly in Execution).
    let classifyDebug (hasActiveSession: bool) (isExecutionStopped: bool) (stackFrameCount: int) (variableCount: int) : DebugHealthStatus =
        if not hasActiveSession then DebugIdle
        elif not isExecutionStopped then DebugRunning
        else DebugPaused(stackFrameCount, variableCount)

    /// Pure domain build health classifier from fold snapshot.
    let classifyBuild (snapshot: BuildStateSnapshot) : BuildHealthStatus =
        if snapshot.IsBuilding then
            BuildRunning
        elif snapshot.LastBuildSucceeded.HasValue then
            let exitOpt = if snapshot.LastExitCode.HasValue then Some snapshot.LastExitCode.Value else None
            if snapshot.LastBuildSucceeded.Value then BuildSucceeded exitOpt else BuildFailed exitOpt
        else
            BuildIdle
