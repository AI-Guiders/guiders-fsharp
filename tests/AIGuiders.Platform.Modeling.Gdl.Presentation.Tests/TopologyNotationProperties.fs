namespace AIGuiders.Platform.Modeling.Gdl.Presentation.Tests

open FsCheck
open FsCheck.FSharp
open FsCheck.Xunit
open AIGuiders.Platform.Modeling.Presentation

/// <summary>
/// TopologyNotation.parse as executable laws (GUIDERS-FSHARP-ADR-0010).
/// The parser had no property coverage before this file — these are additions, not migrations.
/// Grammar (from source): 'single'; one OneOf group; two groups (two single-channel splits,
/// or exactly one OneOf); three groups with Pfd/Forward/Mfd role assignment.
/// </summary>
module TopologyNotationProperties =

    // --- generators ---

    let genChannel : Gen<string> =
        gen {
            let! first = Gen.elements [ 'a' .. 'z' ]
            let! rest = Gen.listOf (Gen.elements ([ 'a' .. 'z' ] @ [ '0' .. '9' ] @ [ '_'; '-' ]))
            return System.String(Array.ofList (first :: rest))
        }

    let genSplitGroup : Gen<string> =
        gen {
            let! n = Gen.choose (1, 3)
            let! chans = Gen.listOfLength n genChannel
            return "(" + System.String.Join("+", chans) + ")"
        }

    let genOneOfGroup : Gen<string> =
        gen {
            let! n = Gen.choose (2, 4)
            let! chans = Gen.listOfLength n genChannel
            return "(" + System.String.Join("/", chans) + ")"
        }

    let genValidGroup : Gen<string> =
        Gen.frequency [ (1, genSplitGroup); (1, genOneOfGroup) ]

    /// Valid wires with their expected shape (arrangement, host count).
    let genValidWire : Gen<string * TopologyArrangement * int> =
        gen {
            let! pick = Gen.choose (1, 7)
            match pick with
            | 1 -> return "single", TopologyArrangement.SingleSurfaceCompositional, 0
            | 2 ->
                let! g = genSplitGroup
                return g, TopologyArrangement.SingleSurfaceCompositional, 1
            | 3 ->
                let! g = genOneOfGroup
                return g, TopologyArrangement.SingleHostOneOf, 1
            | 4 ->
                let! a = genSplitGroup
                let! b = genSplitGroup
                return a + b, TopologyArrangement.MultiHost, 2
            | 5 ->
                let! a = genOneOfGroup
                let! b = genSplitGroup
                return a + b, TopologyArrangement.MultiHost, 2
            | 6 ->
                let! a = genSplitGroup
                let! b = genOneOfGroup
                return a + b, TopologyArrangement.MultiHost, 2
            | _ ->
                let! g1 = genValidGroup
                let! g2 = genValidGroup
                let! g3 = genValidGroup
                return g1 + g2 + g3, TopologyArrangement.MultiHost, 3
        }

    let topologyShape (t: PresentationTopology) =
        t.Arrangement,
        t.Hosts
        |> List.map (fun h -> h.Role, h.Compose, h.ChannelStack, h.ActiveChannel)

    // --- laws ---

    /// Valid wires parse Ok with the expected arrangement and host count.
    [<Property>]
    let ``TOPO valid: shape matches the grammar arm`` () =
        Prop.forAll (Arb.fromGen genValidWire) (fun (wire, arrangement, hostCount) ->
            let r = TopologyNotation.parse wire
            r.IsSuccess
            && (match r.Topology with
                | Some t ->
                    t.Arrangement = arrangement
                    && t.HostCount = hostCount
                    && t.SourceWire = wire
                | None -> false))

    /// Structural invariants of every parsed host list.
    [<Property>]
    let ``TOPO hosts: indices 0..n-1, active = head stack, OneOf needs 2+ channels`` () =
        Prop.forAll (Arb.fromGen genValidWire) (fun (wire, _, _) ->
            match (TopologyNotation.parse wire).Topology with
            | None -> true
            | Some t ->
                let indicesOk = t.Hosts |> List.mapi (fun i h -> i, h) |> List.forall (fun (i, h) -> h.HostIndex = i)
                let activeOk = t.Hosts |> List.forall (fun h -> h.ActiveChannel = List.head h.ChannelStack)
                let oneOfOk = t.Hosts |> List.forall (fun h -> h.Compose <> ZoneComposeKind.OneOf || List.length h.ChannelStack >= 2)
                let idOk = t.Hosts |> List.forall (fun h -> h.HostId.Length > 0)
                indicesOk && activeOk && oneOfOk && idOk)

    /// Case and surrounding whitespace do not change the parsed topology (source wire does change — excluded).
    [<Property>]
    let ``TOPO invariance: case and surrounding whitespace preserve the topology`` () =
        Prop.forAll (Arb.fromGen genValidWire) (fun (wire, _, _) ->
            let base' = (TopologyNotation.parse wire).Topology |> Option.map topologyShape
            let upper = (TopologyNotation.parse (wire.ToUpper())).Topology |> Option.map topologyShape
            let padded = (TopologyNotation.parse ("  " + wire + " ")).Topology |> Option.map topologyShape
            base' = upper && base' = padded)

    /// Mixing '+' and '/' inside one group is rejected.
    [<Property>]
    let ``TOPO mixed: '+' with '/' in one group fails`` () =
        Prop.forAll (Arb.fromGen (Gen.three genChannel)) (fun (a, b, c) ->
            let r = TopologyNotation.parse $"({a}/{b}+{c})"
            (not r.IsSuccess) && r.Error.Value.Contains("Mixed"))

    /// A single Split group parses as SingleSurfaceCompositional with one host.
    [<Property>]
    let ``TOPO single-split: one split group parses as SingleSurfaceCompositional`` () =
        Prop.forAll (Arb.fromGen genSplitGroup) (fun wire ->
            let r = TopologyNotation.parse wire
            r.IsSuccess
            && (match r.Topology with
                | Some t ->
                    t.Arrangement = TopologyArrangement.SingleSurfaceCompositional
                    && t.HostCount = 1
                    && t.Hosts.[0].Compose = ZoneComposeKind.Split
                | None -> false))

    /// CascadeIDE full presentation grammar parity (data-driven).
    [<Xunit.Theory>]
    [<Xunit.InlineData("(F)", TopologyArrangement.SingleSurfaceCompositional, 1, AttentionDisplayRole.Forward, "f")>]
    [<Xunit.InlineData("(P+F+M)", TopologyArrangement.SingleSurfaceCompositional, 1, AttentionDisplayRole.Forward, "p,f,m")>]
    [<Xunit.InlineData("(0.2P + 0.3F + 0.5M)", TopologyArrangement.SingleSurfaceCompositional, 1, AttentionDisplayRole.Forward, "p,f,m")>]
    [<Xunit.InlineData("(P+M)(F)", TopologyArrangement.MultiHost, 2, AttentionDisplayRole.Pfd, "p,m")>]
    [<Xunit.InlineData("(P+F)(M)", TopologyArrangement.MultiHost, 2, AttentionDisplayRole.Forward, "p,f")>]
    let ``TOPO full grammar: valid wires`` (wire: string, arrangement: TopologyArrangement, hostCount: int, firstRole: AttentionDisplayRole, firstChannelsCsv: string) =
        let r = TopologyNotation.parse wire
        Xunit.Assert.True(r.IsSuccess, r.Error |> Option.defaultValue "")
        Xunit.Assert.Equal(arrangement, r.Topology.Value.Arrangement)
        Xunit.Assert.Equal(hostCount, r.Topology.Value.HostCount)
        Xunit.Assert.Equal(firstRole, r.Topology.Value.Hosts.[0].Role)
        Xunit.Assert.Equal<string list>(firstChannelsCsv.Split(',') |> Array.toList, r.Topology.Value.Hosts.[0].ChannelStack)

    [<Xunit.Theory>]
    [<Xunit.InlineData("(0.5P+0.5F+0.5M)")>]
    [<Xunit.InlineData("(0.25P+F+M)")>]
    [<Xunit.InlineData("(1M)")>]
    [<Xunit.InlineData("(0.3P/0.7M)(F)")>]
    let ``TOPO full grammar: invalid weights fail`` (wire: string) =
        Xunit.Assert.False((TopologyNotation.parse wire).IsSuccess)

    [<Xunit.Theory>]
    [<Xunit.InlineData("[]", "|", ";", "Pfd", "Lob", "Mfd", "[Pfd;Lob]|[Mfd]", 2, AttentionDisplayRole.Forward, AttentionDisplayRole.Mfd)>]
    [<Xunit.InlineData("()", " ", "|", "PFD", "Forward", "MFD", "(PFD|Forward|MFD)", 1, AttentionDisplayRole.Forward, AttentionDisplayRole.Forward)>]
    let ``TOPO full grammar: custom tokens`` (brackets, betweenScreens, betweenZones, pfd, fwd, mfd, wire, hostCount, firstRole, lastRole) =
        let g = TopologyGrammar.FromSettings(brackets, betweenScreens, betweenZones, pfd, fwd, mfd)
        let r = TopologyNotation.parseWithGrammar g wire
        Xunit.Assert.True(r.IsSuccess, r.Error |> Option.defaultValue "")
        Xunit.Assert.Equal(hostCount, r.Topology.Value.HostCount)
        Xunit.Assert.Equal(firstRole, r.Topology.Value.Hosts.[0].Role)
        Xunit.Assert.Equal(lastRole, r.Topology.Value.Hosts.[hostCount - 1].Role)

    /// Totality: parse never throws on arbitrary junk; Ok implies 0–3 hosts; blank fails.
    [<Property>]
    let ``TOPO totality: any wire yields Ok or Fail, Ok has 0-3 hosts, blank fails`` () =
        Prop.forAll (Arb.fromGen (Gen.listOf (Gen.elements [ '('; ')'; '+'; '/'; 'a'; 'b'; '1'; '_'; '-'; ' ' ]))) (fun chars ->
            let wire = System.String(Array.ofList chars)
            let r = TopologyNotation.parse wire
            if System.String.IsNullOrWhiteSpace wire then
                (not r.IsSuccess) && r.Error.Value.Contains("empty")
            else
                match r.Topology with
                | Some t -> t.HostCount >= 0 && t.HostCount <= 3
                | None -> true)
