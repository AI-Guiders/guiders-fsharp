namespace AIGuiders.Platform.Modeling.Cockpit.DataBus.Tests

open System
open Xunit
open AIGuiders.Platform.Modeling.Core.Identity
open AIGuiders.Platform.Modeling.Paths
open AIGuiders.Platform.Modeling.Cockpit.DataBus

type DataBusModelTests() =

    [<Fact>]
    member _.``DispatchPolicy default matches C# burst flags``() =
        let policy = DispatchPolicy.defaultPolicy

        Assert.True(DispatchPolicy.isBurst DebugStateChanged policy)
        Assert.True(DispatchPolicy.isBurst GitStateChanged policy)
        Assert.True(DispatchPolicy.isBurst IdeHostStateChanged policy)
        Assert.True(DispatchPolicy.isBurst DebugStatusEvent policy)
        Assert.True(DispatchPolicy.isBurst GitStatusEvent policy)
        Assert.False(DispatchPolicy.isBurst BuildStateChanged policy)
        Assert.False(DispatchPolicy.isBurst BuildStatusEvent policy)
        Assert.False(DispatchPolicy.isBurst TestsStateChanged policy)
        Assert.False(DispatchPolicy.isBurst StartupProjectPathChanged policy)

        Assert.Equal(Burst, DispatchPolicy.mode DebugStateChanged policy)
        Assert.Equal(Reliable, DispatchPolicy.mode BuildStateChanged policy)

    [<Fact>]
    member _.``Typed DataBus domain types construct cleanly without string formatting``() =
        let branch = BranchName.create "main"
        let sha = Sha256.create [| 1uy; 2uy; 3uy |]
        let commitRef : CommitRef = CommitRef.mint sha
        let gitStatus = Dirty(branch, 2, Some commitRef)
        let pid = ProjectId.create (LogicalPath.Create "src/App/App.csproj")
        let startupEvt : StartupProjectEvent = { Project = Some pid }
        let gitEvt : GitStatusEvent = { Status = gitStatus }
        Assert.Equal("main", BranchName.toText branch)
        Assert.Equal(Some pid, startupEvt.Project)
        Assert.Equal(gitStatus, gitEvt.Status)
        Assert.Equal(ChannelId.IdeHealth, ChannelId.parse "ide-health")

    [<Fact>]
    member _.``EventId roundtrips C# type names``() =
        for id in EventId.all do
            let parsed = EventId.tryParse id.TypeName
            Assert.True(parsed.IsSome)
            Assert.Equal(Some id, parsed)

    [<Fact>]
    member _.``IdeHealth projection graph validates``() =
        Assert.True(IdeHealthProjection.validation.IsValid)

    [<Fact>]
    member _.``IdeHealth projection lists all bus events``() =
        let subscribed = Set.ofList IdeHealthProjection.subscribedEvents
        let expected = Set.ofList EventCatalog.ideHealthEvents
        Assert.True(Set.isSubset expected subscribed)
        Assert.True(Set.isSubset subscribed expected)

    [<Fact>]
    member _.``BuildStateFold matches platform Apply semantics``() =
        let prior = BuildStateSnapshot.Empty

        let building =
            BuildStateFold.apply prior
                { IsBuilding = true
                  LastExitCode = Nullable<int>()
                  LastBuildSucceeded = Nullable<bool>() }

        Assert.True(building.IsBuilding)

        let finished =
            BuildStateFold.apply building
                { IsBuilding = false
                  LastExitCode = Nullable<int>(0)
                  LastBuildSucceeded = Nullable<bool>(true) }

        Assert.False(finished.IsBuilding)
        Assert.Equal(0, finished.LastExitCode.Value)
        Assert.True(finished.LastBuildSucceeded.Value)
