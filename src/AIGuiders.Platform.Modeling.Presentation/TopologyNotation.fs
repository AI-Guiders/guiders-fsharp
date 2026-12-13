namespace AIGuiders.Platform.Modeling.Presentation

open System
open System.Globalization

[<RequireQualifiedAccess>]
module TopologyNotation =

    // ── Algebra: Circumfix (), Split +, OneOf / ─────────────────────────────────

    type private ZoneSlot = { Weight: double option; Channel: string }
    type private GroupExpr = { Compose: ZoneComposeKind; Slots: ZoneSlot list }

    [<Literal>]
    let private WeightTol = 1e-6

    let private norm (s: string) = s.Trim().ToLowerInvariant()

    let private inferRole (g: TopologyGrammar) (tok: string) =
        let n = norm tok
        if not (String.IsNullOrWhiteSpace g.ForwardZoneIdentifier) && n = norm g.ForwardZoneIdentifier then AttentionDisplayRole.Forward
        elif not (String.IsNullOrWhiteSpace g.PfdZoneIdentifier) && n = norm g.PfdZoneIdentifier then AttentionDisplayRole.Pfd
        elif not (String.IsNullOrWhiteSpace g.MfdZoneIdentifier) && n = norm g.MfdZoneIdentifier then AttentionDisplayRole.Mfd
        else
            match n with
            | "f" | "forward" | "fwd" | "intercom" | "editor" | "work" -> AttentionDisplayRole.Forward
            | "p" | "pfd" | "sit" | "report" | "plan" -> AttentionDisplayRole.Pfd
            | "m" | "mfd" | "world" | "probe" | "shell" | "git" | "browser" | "mcp" -> AttentionDisplayRole.Mfd
            | "alert" | "ecl" | "eicas" -> AttentionDisplayRole.Eicas
            | _ -> AttentionDisplayRole.Unknown

    let private inferSplitRole g stack =
        if List.exists (fun s -> inferRole g s = AttentionDisplayRole.Forward) stack then AttentionDisplayRole.Forward
        else inferRole g (List.head stack)

    let private isKnownToken (g: TopologyGrammar) (tok: string) =
        inferRole g tok <> AttentionDisplayRole.Unknown

    let private (|SlotToken|_|) (g: TopologyGrammar) (raw: string) : Result<ZoneSlot, string> option =
        if String.IsNullOrEmpty raw then None
        else
            let numLen = raw |> Seq.takeWhile (fun c -> Char.IsDigit c || c = '.') |> Seq.length
            let hasDot = raw.[0 .. numLen - 1].Contains('.')
            let head, tail = raw.Substring(0, numLen), raw.Substring(numLen)
            let isValidChannel (s: string) =
                s.Length > 0 && (s |> Seq.forall (fun c -> Char.IsLetterOrDigit c || c = '_' || c = '-'))
            if numLen > 0 && tail.Length > 0 && isValidChannel tail then
                let ok, w = Double.TryParse(head, NumberStyles.Float, CultureInfo.InvariantCulture)
                if ok && w > 0.0 && not (Double.IsNaN w || Double.IsInfinity w) && (hasDot || isKnownToken g tail) then
                    Some(Ok { Weight = Some w; Channel = norm tail })
                elif not hasDot && isValidChannel raw then
                    Some(Ok { Weight = None; Channel = norm raw })
                else None
            elif isValidChannel raw then
                Some(Ok { Weight = None; Channel = norm raw })
            else None

    let private opText = function
        | PresentationOperator.Atom s -> s
        | _ -> ""

    // Operation 2 & 3: + (Split) and / (OneOf) inside a screen group
    let private evalGroup (g: TopologyGrammar) (inner: string) : Result<GroupExpr, string> =
        if inner.Length = 0 then Error "Empty () group."
        else
            let zoneSep = opText g.SplitOp
            let oneOfSep = opText g.OneOfOp
            let hasSplit = inner.Contains(zoneSep, StringComparison.Ordinal)
            let hasOneOf = zoneSep <> oneOfSep && inner.Contains(oneOfSep, StringComparison.Ordinal)
            if hasSplit && hasOneOf then Error "Mixed '+' and '/' in one group."
            else
                let compose, sep = if hasOneOf then ZoneComposeKind.OneOf, oneOfSep else ZoneComposeKind.Split, zoneSep
                let parts = inner.Split([| sep |], StringSplitOptions.None) |> Array.toList
                parts
                |> List.fold (fun acc part ->
                    acc |> Result.bind (fun xs ->
                        match part with
                        | SlotToken g res -> res |> Result.map (fun s -> s :: xs)
                        | _ -> Error $"Bad channel token near '{part}'.")) (Ok [])
                |> Result.map List.rev
                |> Result.bind (fun slots ->
                    let ws = slots |> List.map (fun s -> s.Weight)
                    match compose, ws with
                    | ZoneComposeKind.OneOf, _ when slots.Length < 2 -> Error "OneOf needs at least two channels."
                    | ZoneComposeKind.OneOf, _ when List.exists Option.isSome ws -> Error "OneOf ('/') cannot have weights."
                    | ZoneComposeKind.Split, [ Some _ ] -> Error "Single channel in a group cannot have a weight."
                    | ZoneComposeKind.Split, _ when List.exists Option.isSome ws && not (List.forall Option.isSome ws) ->
                        Error "Cannot mix weighted and unweighted channels in one group."
                    | ZoneComposeKind.Split, _ when List.forall Option.isSome ws ->
                        let sum = List.sumBy (Option.defaultValue 0.0) ws
                        if abs (sum - 1.0) <= WeightTol then Ok { Compose = compose; Slots = slots }
                        else Error $"Channel weights in a group must sum to 1.0, got {sum.ToString(CultureInfo.InvariantCulture)}."
                    | _ -> Ok { Compose = compose; Slots = slots })

    // Operation 1: () (Circumfix) splits wire into screen groups
    let private evalScreens (g: TopologyGrammar) (text: string) : Result<GroupExpr list, string> =
        let openCh, closeCh =
            match g.ScreenDelim with
            | PresentationOperator.Circumfix(o, c) -> o, c
            | _ -> TopologyGrammar.Default.ScreenOpen, TopologyGrammar.Default.ScreenClose

        let rec skipSep i =
            if i >= text.Length then i
            elif not (String.IsNullOrEmpty g.ScreenSeparator) && i + g.ScreenSeparator.Length <= text.Length
                 && String.CompareOrdinal(text, i, g.ScreenSeparator, 0, g.ScreenSeparator.Length) = 0 then
                skipSep (i + g.ScreenSeparator.Length)
            elif Char.IsWhiteSpace text.[i] then skipSep (i + 1)
            else i

        let rec step i acc =
            let i' = skipSep i
            if i' >= text.Length then Ok(List.rev acc)
            elif text.[i'] <> openCh then Error $"Expected '{openCh}' at position {i'}."
            else
                match text.IndexOf(closeCh, i' + 1) with
                | -1 -> Error $"Missing '{closeCh}' in topology wire."
                | closeIdx ->
                    let inner = text.Substring(i' + 1, closeIdx - i' - 1) |> String.filter (not << Char.IsWhiteSpace)
                    evalGroup g inner |> Result.bind (fun grp -> step (closeIdx + 1) (grp :: acc))

        step 0 []

    // ── Host Assignment ─────────────────────────────────────────────────────────

    let private makeHost g index overrideRole (grp: GroupExpr) =
        let zones = grp.Slots |> List.map (fun s -> s.Channel)
        let role =
            overrideRole
            |> Option.defaultWith (fun () ->
                if grp.Compose = ZoneComposeKind.OneOf then AttentionDisplayRole.PmOneOf
                else inferSplitRole g zones)
        { HostIndex = index; HostId = $"host-{index}"; Role = role; Compose = grp.Compose; Zones = zones; ActiveZone = List.head zones }

    let private assignHosts g = function
        | [ grp ] when grp.Compose = ZoneComposeKind.OneOf -> Ok(TopologyArrangement.SingleHostOneOf, [ makeHost g 0 None grp ])
        | [ grp ] -> Ok(TopologyArrangement.SingleSurfaceCompositional, [ makeHost g 0 None grp ])
        | [ a; b ] -> Ok(TopologyArrangement.MultiHost, [ makeHost g 0 None a; makeHost g 1 None b ])
        | [ _; _; _ ] as three ->
            let init = set [ AttentionDisplayRole.Pfd; AttentionDisplayRole.Forward; AttentionDisplayRole.Mfd ]
            three
            |> List.fold (fun st grp ->
                st |> Result.bind (fun (rem, hosts) ->
                    let channels = grp.Slots |> List.map (fun s -> s.Channel)
                    let pref = if grp.Compose = ZoneComposeKind.Split then inferSplitRole g channels else inferRole g (List.head channels)
                    let role = [ pref; AttentionDisplayRole.Forward; AttentionDisplayRole.Pfd; AttentionDisplayRole.Mfd ] |> List.find (fun r -> Set.contains r rem)
                    let scanRole = if grp.Compose = ZoneComposeKind.OneOf && grp.Slots.Length > 1 && role <> AttentionDisplayRole.Forward then AttentionDisplayRole.PmOneOf else role
                    Ok(Set.remove role rem, makeHost g (List.length hosts) (Some scanRole) grp :: hosts))) (Ok(init, []))
            |> Result.map (fun (_, rev) -> TopologyArrangement.MultiHost, List.rev rev)
        | _ -> Error "Topology wire supports 1–3 host groups or 'single'."

    let private buildHostId role index all =
        let baseId =
            match role with
            | AttentionDisplayRole.Forward -> "forward"
            | AttentionDisplayRole.Pfd -> "pfd"
            | AttentionDisplayRole.Mfd -> "mfd"
            | AttentionDisplayRole.PmOneOf -> "pm-oneof"
            | AttentionDisplayRole.Eicas -> "eicas"
            | _ -> $"host-{index}"
        if List.filter (fun h -> h.Role = role) all |> List.length <= 1 then baseId else $"{baseId}-{index}"

    // ── Public Entry Points ─────────────────────────────────────────────────────

    let parseDisplayGroupsWithGrammar (grammar: TopologyGrammar) (wire: string) : Result<PresentationDisplayGroup list, string> =
        if String.IsNullOrWhiteSpace wire then Error "Topology wire is empty."
        else
            let source = wire.Trim()
            if source.Equals("single", StringComparison.OrdinalIgnoreCase) then Ok []
            else
                evalScreens grammar source
                |> Result.map (List.map (fun grp ->
                    { Compose = grp.Compose
                      Slots =
                        grp.Slots
                        |> List.map (fun s ->
                            { Zone = inferRole grammar s.Channel
                              Weight = s.Weight
                              Token = s.Channel }) }))

    let parseDisplayGroups (wire: string) : Result<PresentationDisplayGroup list, string> =
        parseDisplayGroupsWithGrammar TopologyGrammar.Default wire

    let parseWithGrammar (grammar: TopologyGrammar) (wire: string) : TopologyParseResult =
        if String.IsNullOrWhiteSpace wire then TopologyParseResult.Fail "Topology wire is empty."
        else
            let source = wire.Trim()
            if source.Equals("single", StringComparison.OrdinalIgnoreCase) then
                TopologyParseResult.Ok { Arrangement = TopologyArrangement.SingleSurfaceCompositional; Hosts = []; SourceWire = source }
            else
                evalScreens grammar source
                |> Result.bind (function [] -> Error "Topology wire has no host groups." | gs -> assignHosts grammar gs)
                |> function
                    | Error message -> TopologyParseResult.Fail message
                    | Ok(arrangement, rawHosts) ->
                        let hosts = rawHosts |> List.mapi (fun i h -> { h with HostIndex = i; HostId = buildHostId h.Role i rawHosts })
                        TopologyParseResult.Ok { Arrangement = arrangement; Hosts = hosts; SourceWire = source }

    let parse (wire: string) : TopologyParseResult =
        parseWithGrammar TopologyGrammar.Default wire
