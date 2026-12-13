namespace AIGuiders.Platform.Modeling.Gdl.Presentation

type AttentionDisplayRole =
    | Unknown = 0
    | Pfd = 1
    | Forward = 2
    | Mfd = 3
    | PmOneOf = 4
    | Eicas = 5
    | Briefing = 6
    | Hud = 7

type ZoneComposeKind =
    | Split = 0
    | OneOf = 1

type TopologyArrangement =
    | SingleSurfaceCompositional = 0
    | SingleHostOneOf = 1
    | MultiHost = 2

type LogicalDisplayHost =
    { HostIndex: int
      HostId: string
      Role: AttentionDisplayRole
      Compose: ZoneComposeKind
      ChannelStack: string list
      ActiveChannel: string }

type PresentationTopology =
    { Arrangement: TopologyArrangement
      Hosts: LogicalDisplayHost list
      SourceWire: string }

    member this.HostCount = List.length this.Hosts

[<CLIMutable>]
type TopologyGrammar =
    { ScreenOpen: char
      ScreenClose: char
      ScreenSeparator: string
      ZoneSeparator: string
      PfdZoneIdentifier: string
      ForwardZoneIdentifier: string
      MfdZoneIdentifier: string }

    static member Default =
        { ScreenOpen = '('
          ScreenClose = ')'
          ScreenSeparator = " "
          ZoneSeparator = "+"
          PfdZoneIdentifier = "P"
          ForwardZoneIdentifier = "F"
          MfdZoneIdentifier = "M" }

    static member FromSettings
        (brackets: string | null,
         betweenScreens: string | null,
         betweenZones: string | null,
         pfdZoneIdentifier: string | null,
         forwardZoneIdentifier: string | null,
         mfdZoneIdentifier: string | null) =
        let markers =
            if System.String.IsNullOrEmpty brackets then "()"
            else
                let t = brackets.Trim()
                if t.Length = 2 then t else "()"

        let sep = if System.String.IsNullOrEmpty betweenScreens then " " else betweenScreens
        let zone = if System.String.IsNullOrEmpty betweenZones then "+" else betweenZones

        let normId (v: string | null) (defVal: string) =
            if System.String.IsNullOrWhiteSpace v then defVal
            else
                let t = v.Trim()
                if t.Length > 0 then t else defVal

        let def = TopologyGrammar.Default
        let mutable pfd = normId pfdZoneIdentifier def.PfdZoneIdentifier
        let mutable fwd = normId forwardZoneIdentifier def.ForwardZoneIdentifier
        let mutable mfd = normId mfdZoneIdentifier def.MfdZoneIdentifier

        let unique =
            let s = System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
            s.Add pfd && s.Add fwd && s.Add mfd

        if not unique then
            pfd <- def.PfdZoneIdentifier
            fwd <- def.ForwardZoneIdentifier
            mfd <- def.MfdZoneIdentifier

        { ScreenOpen = markers.[0]
          ScreenClose = markers.[1]
          ScreenSeparator = sep
          ZoneSeparator = zone
          PfdZoneIdentifier = pfd
          ForwardZoneIdentifier = fwd
          MfdZoneIdentifier = mfd }

type TopologyParseResult =
    { Topology: PresentationTopology option
      Error: string option }

    member this.IsSuccess = Option.isSome this.Topology && Option.isNone this.Error

    static member Ok(topology: PresentationTopology) =
        { Topology = Some topology; Error = None }

    static member Fail(message: string) =
        { Topology = None; Error = Some message }
