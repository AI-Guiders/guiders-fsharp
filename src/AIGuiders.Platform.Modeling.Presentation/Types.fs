namespace AIGuiders.Platform.Modeling.Presentation

open System
open System.Collections.Generic
open System.Reflection
open System.Text.Json

/// <summary>Inductive operator algebra (DashSpec spirit): atoms, composites, and circumfix delimiters.</summary>
[<RequireQualifiedAccess>]
type PresentationOperator =
    | Atom of string
    | Composite of left: PresentationOperator * right: PresentationOperator
    | Circumfix of openOp: char * closeOp: char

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
      Zones: string list
      ActiveZone: string }

/// <summary>One attention zone placed onto a display host, with optional split weight (0..1).</summary>
[<CLIMutable>]
type PresentationZoneSlot =
    { Zone: AttentionDisplayRole
      Weight: double option
      Token: string }

/// <summary>Parsed display group before host-index assignment: composition kind + placed zones.</summary>
[<CLIMutable>]
type PresentationDisplayGroup =
    { Compose: ZoneComposeKind
      Slots: PresentationZoneSlot list }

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

    member this.ScreenDelim =
        PresentationOperator.Circumfix(this.ScreenOpen, this.ScreenClose)

    member this.SplitOp =
        PresentationOperator.Atom(
            if String.IsNullOrEmpty this.ZoneSeparator then TopologyGrammar.Default.ZoneSeparator
            else this.ZoneSeparator)

    member this.OneOfOp =
        PresentationOperator.Atom "/"

    static member val Default : TopologyGrammar =
        let asm = Assembly.GetExecutingAssembly()
        use stream = asm.GetManifestResourceStream("presentation-grammar.json")
        if isNull stream then
            invalidOp "Embedded resource 'presentation-grammar.json' not found."
        use doc = JsonDocument.Parse(stream)
        let root = doc.RootElement
        let req (name: string) =
            match root.TryGetProperty name with
            | true, el when el.ValueKind = JsonValueKind.String ->
                let s = el.GetString()
                if String.IsNullOrEmpty s then invalidOp $"Embedded grammar property '{name}' is empty."
                else s
            | _ -> invalidOp $"Embedded grammar property '{name}' is missing."

        let brackets = (req "brackets").Trim()
        if brackets.Length <> 2 then
            invalidOp "Embedded grammar 'brackets' must have length 2."

        { ScreenOpen = brackets.[0]
          ScreenClose = brackets.[1]
          ScreenSeparator = req "between_screens"
          ZoneSeparator = req "between_zones"
          PfdZoneIdentifier = req "pfd"
          ForwardZoneIdentifier = req "forward"
          MfdZoneIdentifier = req "mfd" }

    static member FromSettings
        (brackets: string | null,
         betweenScreens: string | null,
         betweenZones: string | null,
         pfdZoneIdentifier: string | null,
         forwardZoneIdentifier: string | null,
         mfdZoneIdentifier: string | null) =
        let def = TopologyGrammar.Default

        let openCh, closeCh =
            match brackets with
            | null | "" -> def.ScreenOpen, def.ScreenClose
            | s -> let t = s.Trim() in if t.Length = 2 then t.[0], t.[1] else def.ScreenOpen, def.ScreenClose

        let normId v defVal =
            if String.IsNullOrWhiteSpace v then defVal else v.Trim()

        let pfd, fwd, mfd =
            let p = normId pfdZoneIdentifier def.PfdZoneIdentifier
            let f = normId forwardZoneIdentifier def.ForwardZoneIdentifier
            let m = normId mfdZoneIdentifier def.MfdZoneIdentifier
            let s = HashSet<string>(StringComparer.OrdinalIgnoreCase)
            if s.Add p && s.Add f && s.Add m then p, f, m
            else def.PfdZoneIdentifier, def.ForwardZoneIdentifier, def.MfdZoneIdentifier

        { ScreenOpen = openCh
          ScreenClose = closeCh
          ScreenSeparator = if String.IsNullOrEmpty betweenScreens then def.ScreenSeparator else betweenScreens
          ZoneSeparator = if String.IsNullOrEmpty betweenZones then def.ZoneSeparator else betweenZones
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
