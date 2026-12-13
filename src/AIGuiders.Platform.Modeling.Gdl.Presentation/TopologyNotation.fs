namespace AIGuiders.Platform.Modeling.Gdl.Presentation

open System
open System.Globalization

[<RequireQualifiedAccess>]
module TopologyNotation =

    // ── Operator & AST Algebra (inspired by DashSpec Operator/Circumfix) ────────

    type private ZoneJoinOp =
        | SplitOp
        | OneOfOp

    type private ZoneSlot = { Weight: double option; Channel: string }

    type private HostGroup = { Compose: ZoneComposeKind; Slots: ZoneSlot list }

    [<Literal>]
    let private WeightSumTolerance = 1e-6

    let private norm (s: string) = s.Trim().ToLowerInvariant()

    let private startsAt (sep: string) (s: string) (i: int) =
        sep.Length > 0
        && i + sep.Length <= s.Length
        && String.CompareOrdinal(s, i, sep, 0, sep.Length) = 0

    let private inferRole (g: TopologyGrammar) (token: string) =
        let n = norm token
        let isId (id: string) = not (String.IsNullOrWhiteSpace id) && n = norm id

        if isId g.ForwardZoneIdentifier then AttentionDisplayRole.Forward
        elif isId g.PfdZoneIdentifier then AttentionDisplayRole.Pfd
        elif isId g.MfdZoneIdentifier then AttentionDisplayRole.Mfd
        else
            match n with
            | "f" | "forward" | "fwd" | "intercom" | "editor" | "work" -> AttentionDisplayRole.Forward
            | "p" | "pfd" | "sit" | "report" | "plan" -> AttentionDisplayRole.Pfd
            | "m" | "mfd" | "world" | "probe" | "shell" | "git" | "browser" | "mcp" -> AttentionDisplayRole.Mfd
            | "alert" | "ecl" | "eicas" -> AttentionDisplayRole.Eicas
            | _ -> AttentionDisplayRole.Unknown

    let private inferSplitRole g stack =
        if List.exists (fun s -> inferRole g s = AttentionDisplayRole.Forward) stack then
            AttentionDisplayRole.Forward
        else
            inferRole g (List.head stack)

    let private isRoleTokenPrefix (g: TopologyGrammar) (rest: string) =
        let matchesId (id: string) =
            not (String.IsNullOrEmpty id)
            && if id.Length = 1 then
                   rest.Length >= 1 && Char.ToUpperInvariant rest.[0] = Char.ToUpperInvariant id.[0]
               else
                   rest.StartsWith(id, StringComparison.OrdinalIgnoreCase)

        let stdChar =
            rest.Length > 0
            && (rest.Length = 1 || not (Char.IsLetterOrDigit rest.[1]))
            && (match Char.ToLowerInvariant rest.[0] with 'p' | 'f' | 'm' -> true | _ -> false)

        stdChar || matchesId g.PfdZoneIdentifier || matchesId g.ForwardZoneIdentifier || matchesId g.MfdZoneIdentifier

    // ── Lexing Circumfix Groups & Zone Slots ────────────────────────────────────

    let private readWeight (g: TopologyGrammar) (s: string) (i: int) =
        if i >= s.Length || not (Char.IsDigit s.[i] || s.[i] = '.') then
            None, i
        else
            let rec scan j hasDot =
                if j < s.Length && (Char.IsDigit s.[j] || s.[j] = '.') then
                    scan (j + 1) (hasDot || s.[j] = '.')
                else j, hasDot

            let j, hasDot = scan i false
            if j >= s.Length then None, i
            else
                let ok, w = Double.TryParse(s.Substring(i, j - i), NumberStyles.Float, CultureInfo.InvariantCulture)
                if ok && w > 0.0 && not (Double.IsNaN w || Double.IsInfinity w) && (hasDot || isRoleTokenPrefix g (s.Substring j)) then
                    Some w, j
                else
                    None, i

    let private readToken (g: TopologyGrammar) (zoneSep: string) (s: string) (i: int) =
        let atBoundary after =
            after >= s.Length || startsAt zoneSep s after || (zoneSep <> "/" && s.[after] = '/')

        let custom =
            [ g.PfdZoneIdentifier; g.ForwardZoneIdentifier; g.MfdZoneIdentifier ]
            |> List.filter (not << String.IsNullOrWhiteSpace)
            |> List.sortByDescending (fun id -> id.Length)
            |> List.tryPick (fun id ->
                if id.Length = 1 && i < s.Length && Char.ToUpperInvariant s.[i] = Char.ToUpperInvariant id.[0] && atBoundary (i + 1) then
                    Some(s.Substring(i, 1), i + 1)
                elif id.Length > 1 && startsAt id s i && atBoundary (i + id.Length) then
                    Some(id, i + id.Length)
                else None)

        match custom with
        | Some hit -> Some hit
        | None ->
            let rec scan j =
                if j < s.Length && not (startsAt zoneSep s j) && not (zoneSep <> "/" && s.[j] = '/')
                   && (Char.IsLetterOrDigit s.[j] || s.[j] = '_' || s.[j] = '-') then scan (j + 1)
                else j
            let j = scan i
            if j = i then None else Some(s.Substring(i, j - i), j)

    let private validateGroup (slots: ZoneSlot list) (seps: ZoneJoinOp list) : Result<HostGroup, string> =
        let compose =
            match seps with
            | [] -> Ok ZoneComposeKind.Split
            | h :: t when List.forall ((=) h) t ->
                Ok(match h with SplitOp -> ZoneComposeKind.Split | OneOfOp -> ZoneComposeKind.OneOf)
            | _ -> Error "Mixed '+' and '/' in one group."

        compose
        |> Result.bind (fun kind ->
            let ws = slots |> List.map (fun s -> s.Weight)
            match kind, ws with
            | ZoneComposeKind.OneOf, _ when List.length slots < 2 -> Error "OneOf needs at least two channels."
            | ZoneComposeKind.OneOf, _ when List.exists Option.isSome ws -> Error "OneOf ('/') cannot have weights."
            | ZoneComposeKind.Split, [ Some _ ] -> Error "Single channel in a group cannot have a weight."
            | ZoneComposeKind.Split, _ when List.exists Option.isSome ws && not (List.forall Option.isSome ws) ->
                Error "Cannot mix weighted and unweighted channels in one group."
            | ZoneComposeKind.Split, _ when List.forall Option.isSome ws ->
                let sum = ws |> List.sumBy (Option.defaultValue 0.0)
                if abs (sum - 1.0) <= WeightSumTolerance then Ok { Compose = kind; Slots = slots }
                else Error $"Channel weights in a group must sum to 1.0, got {sum.ToString(CultureInfo.InvariantCulture)}."
            | _ -> Ok { Compose = kind; Slots = slots })

    let private parseGroup (g: TopologyGrammar) (inner: string) : Result<HostGroup, string> =
        if inner.Length = 0 then Error "Empty () group."
        else
            let zoneSep = if String.IsNullOrEmpty g.ZoneSeparator then "+" else g.ZoneSeparator
            let rec step i slots seps =
                let w, afterW = readWeight g inner i
                match readToken g zoneSep inner afterW with
                | None -> Error $"Bad channel token near position {afterW}."
                | Some(tok, next) ->
                    let slots' = { Weight = w; Channel = norm tok } :: slots
                    if next >= inner.Length then validateGroup (List.rev slots') (List.rev seps)
                    elif startsAt zoneSep inner next then
                        let afterSep = next + zoneSep.Length
                        if afterSep >= inner.Length then Error $"Bad channel token near position {afterSep}."
                        else step afterSep slots' (SplitOp :: seps)
                    elif zoneSep <> "/" && inner.[next] = '/' then
                        let afterSep = next + 1
                        if afterSep >= inner.Length then Error $"Bad channel token near position {afterSep}."
                        else step afterSep slots' (OneOfOp :: seps)
                    else Error $"Expected '/' or '{zoneSep}' after '{tok}'."
            step 0 [] []

    let private parseGroups (g: TopologyGrammar) (text: string) : Result<HostGroup list, string> =
        let rec skipSep i =
            if i >= text.Length then i
            elif startsAt g.ScreenSeparator text i then skipSep (i + g.ScreenSeparator.Length)
            elif Char.IsWhiteSpace text.[i] then skipSep (i + 1)
            else i

        let rec findClose j =
            if j >= text.Length then Error $"Missing '{g.ScreenClose}' in topology wire."
            elif text.[j] = g.ScreenClose then Ok j
            else findClose (j + 1)

        let rec loop i acc =
            let i' = skipSep i
            if i' >= text.Length then Ok(List.rev acc)
            elif text.[i'] <> g.ScreenOpen then Error $"Expected '{g.ScreenOpen}' at position {i'}."
            else
                findClose (i' + 1)
                |> Result.bind (fun closeIdx ->
                    let inner = text.Substring(i' + 1, closeIdx - i' - 1) |> Seq.filter (not << Char.IsWhiteSpace) |> Seq.toArray |> String
                    parseGroup g inner |> Result.bind (fun grp -> loop (closeIdx + 1) (grp :: acc)))

        loop 0 []

    // ── Host Assignment Algebra ─────────────────────────────────────────────────

    let private makeHost g index overrideRole (grp: HostGroup) =
        let channels = grp.Slots |> List.map (fun s -> s.Channel)
        let role =
            match overrideRole with
            | Some r -> r
            | None when grp.Compose = ZoneComposeKind.OneOf -> AttentionDisplayRole.PmOneOf
            | None -> inferSplitRole g channels
        { HostIndex = index; HostId = $"host-{index}"; Role = role; Compose = grp.Compose; ChannelStack = channels; ActiveChannel = List.head channels }

    let private assignHosts (g: TopologyGrammar) (groups: HostGroup list) =
        let assignThree () =
            let init = set [ AttentionDisplayRole.Pfd; AttentionDisplayRole.Forward; AttentionDisplayRole.Mfd ]
            groups
            |> List.fold (fun st grp ->
                st |> Result.bind (fun (rem, hosts) ->
                    let channels = grp.Slots |> List.map (fun s -> s.Channel)
                    let pref = if grp.Compose = ZoneComposeKind.Split then inferSplitRole g channels else inferRole g (List.head channels)
                    let role =
                        [ pref; AttentionDisplayRole.Forward; AttentionDisplayRole.Pfd; AttentionDisplayRole.Mfd ]
                        |> List.find (fun r -> Set.contains r rem)
                    let scanRole =
                        if grp.Compose = ZoneComposeKind.OneOf && List.length grp.Slots > 1 && role <> AttentionDisplayRole.Forward then
                            AttentionDisplayRole.PmOneOf
                        else role
                    Ok(Set.remove role rem, makeHost g (List.length hosts) (Some scanRole) grp :: hosts)))
                (Ok(init, []))
            |> Result.map (fun (_, rev) -> TopologyArrangement.MultiHost, List.rev rev)

        match groups with
        | [ grp ] when grp.Compose = ZoneComposeKind.OneOf -> Ok(TopologyArrangement.SingleHostOneOf, [ makeHost g 0 None grp ])
        | [ grp ] -> Ok(TopologyArrangement.SingleSurfaceCompositional, [ makeHost g 0 None grp ])
        | [ a; b ] -> Ok(TopologyArrangement.MultiHost, [ makeHost g 0 None a; makeHost g 1 None b ])
        | [ _; _; _ ] -> assignThree ()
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

    let parseWithGrammar (grammar: TopologyGrammar) (wire: string) : TopologyParseResult =
        if String.IsNullOrWhiteSpace wire then TopologyParseResult.Fail "Topology wire is empty."
        else
            let source = wire.Trim()
            if source.Equals("single", StringComparison.OrdinalIgnoreCase) then
                TopologyParseResult.Ok { Arrangement = TopologyArrangement.SingleSurfaceCompositional; Hosts = []; SourceWire = source }
            else
                parseGroups grammar source
                |> Result.bind (function [] -> Error "Topology wire has no host groups." | gs -> assignHosts grammar gs)
                |> function
                    | Error message -> TopologyParseResult.Fail message
                    | Ok(arrangement, rawHosts) ->
                        let hosts = rawHosts |> List.mapi (fun i h -> { h with HostIndex = i; HostId = buildHostId h.Role i rawHosts })
                        TopologyParseResult.Ok { Arrangement = arrangement; Hosts = hosts; SourceWire = source }

    let parse (wire: string) : TopologyParseResult =
        parseWithGrammar TopologyGrammar.Default wire
