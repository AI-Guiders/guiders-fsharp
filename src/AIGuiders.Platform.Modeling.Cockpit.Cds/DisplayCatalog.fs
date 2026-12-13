namespace AIGuiders.Platform.Modeling.Cockpit.Cds

open System
open AIGuiders.Platform.Modeling.Presentation

/// <summary>How an instrument projects to the human display surface.</summary>
type InstrumentProjectionKind =
    | Face = 0
    | Korry = 1
    | FaceAndKorry = 2

/// <summary>Catalog entry describing a cockpit instrument (tool window, editor, EICAS/LAS strip, briefing).</summary>
[<CLIMutable>]
type InstrumentDescriptor =
    { InstrumentId: string
      Title: string
      DefaultDisplay: AttentionDisplayRole
      FallbackDisplay: AttentionDisplayRole
      Projection: InstrumentProjectionKind
      PreferredSurfaceId: string }

/// <summary>A surface inside a display host composed of one or more instruments.</summary>
[<CLIMutable>]
type DisplaySurface =
    { SurfaceId: string
      DisplayRole: AttentionDisplayRole
      HostId: string
      InstrumentIds: string list
      ActiveInstrumentId: string | null }

/// <summary>An active display currently materialized by the presentation topology.</summary>
[<CLIMutable>]
type AvailableDisplay =
    { HostId: string
      Role: AttentionDisplayRole
      Compose: ZoneComposeKind
      Surfaces: DisplaySurface list }

/// <summary>Declarative routing policy supplied by configuration (no hardcoded role fallbacks).</summary>
[<CLIMutable>]
type DisplayRoutingPolicy =
    { FallbackOrder: AttentionDisplayRole list
      SingleHostRole: AttentionDisplayRole
      DefaultSurfaceId: string }

    static member Empty =
        { FallbackOrder = []
          SingleHostRole = AttentionDisplayRole.Unknown
          DefaultSurfaceId = "" }

/// <summary>Display &amp; surface inventory known to CDS.</summary>
[<CLIMutable>]
type DisplayInventory =
    { Arrangement: TopologyArrangement
      Displays: AvailableDisplay list
      Catalog: InstrumentDescriptor list
      Policy: DisplayRoutingPolicy }

/// <summary>Attention routing request targeting an instrument and/or display role.</summary>
[<CLIMutable>]
type DisplayAttentionRequest =
    { InstrumentId: string | null
      TargetDisplay: AttentionDisplayRole
      SurfaceId: string | null
      ShowFace: bool }

/// <summary>CDS routing outcome naming resolved host, display role, surface, and instrument.</summary>
[<CLIMutable>]
type DisplayAttentionDecision =
    { Accepted: bool
      Reason: string
      RoutingReason: DisplayRoutingReason
      HostId: string
      DisplayRole: AttentionDisplayRole
      SurfaceId: string
      InstrumentId: string
      BringToFront: bool
      UsedFallbackDisplay: bool }

module DisplayCds =

    let private sameId (a: string | null) (b: string | null) =
        match a, b with
        | null, null -> true
        | null, _
        | _, null -> false
        | x, y -> String.Equals(x.Trim(), y.Trim(), StringComparison.OrdinalIgnoreCase)

    let private effectiveHosts (topology: PresentationTopology) (policy: DisplayRoutingPolicy) : LogicalDisplayHost list =
        if not (List.isEmpty topology.Hosts) then
            topology.Hosts
        elif policy.SingleHostRole <> AttentionDisplayRole.Unknown then
            [ { HostIndex = 0
                HostId = "single"
                Role = policy.SingleHostRole
                Compose = ZoneComposeKind.Split
                Zones = []
                ActiveZone = "" } ]
        else
            []

    /// Builds a DisplayInventory from the active PresentationTopology, surfaces, catalog, and routing policy.
    let inventoryFromTopology
        (topology: PresentationTopology)
        (surfaces: DisplaySurface list)
        (catalog: InstrumentDescriptor list)
        (policy: DisplayRoutingPolicy)
        : DisplayInventory =
        let hosts = effectiveHosts topology policy

        let displays =
            hosts
            |> List.map (fun h ->
                let hostSurfaces =
                    if List.length hosts = 1 then
                        surfaces
                    else
                        surfaces
                        |> List.filter (fun s ->
                            s.DisplayRole = h.Role || sameId s.HostId h.HostId)

                { HostId = h.HostId
                  Role = h.Role
                  Compose = h.Compose
                  Surfaces = hostSurfaces })

        { Arrangement = topology.Arrangement
          Displays = displays
          Catalog = catalog
          Policy = policy }

    /// Whether a display with the given AttentionDisplayRole is currently available.
    let hasDisplay (inventory: DisplayInventory) (role: AttentionDisplayRole) =
        inventory.Displays |> List.exists (fun d -> d.Role = role)

    /// Distinct roles currently materialized in the display inventory.
    let availableRoles (inventory: DisplayInventory) : AttentionDisplayRole list =
        inventory.Displays |> List.map (fun d -> d.Role) |> List.distinct

    /// All instrument ids hosted across the surfaces of the given display role.
    let instrumentsOnDisplay (inventory: DisplayInventory) (role: AttentionDisplayRole) : string list =
        inventory.Displays
        |> List.filter (fun d -> d.Role = role)
        |> List.collect (fun d -> d.Surfaces)
        |> List.collect (fun s -> s.InstrumentIds)
        |> List.distinct

    let private tryFindInstrument (catalog: InstrumentDescriptor list) (instrumentId: string | null) =
        match instrumentId with
        | null -> None
        | id when String.IsNullOrWhiteSpace id -> None
        | id ->
            catalog
            |> List.tryFind (fun item -> sameId item.InstrumentId id)

    let private pickDisplay
        (displays: AvailableDisplay list)
        (preferred: AttentionDisplayRole)
        (fallback: AttentionDisplayRole)
        (policyFallbackOrder: AttentionDisplayRole list)
        : (AvailableDisplay * bool) option =
        let candidates =
            [ yield preferred
              yield fallback
              yield! policyFallbackOrder ]
            |> List.filter (fun r -> r <> AttentionDisplayRole.Unknown)
            |> List.distinct

        candidates
        |> List.tryPick (fun role ->
            displays
            |> List.tryFind (fun d -> d.Role = role)
            |> Option.map (fun d ->
                let usedFallback = preferred <> AttentionDisplayRole.Unknown && d.Role <> preferred
                (d, usedFallback)))

    let private pickSurface
        (display: AvailableDisplay)
        (requestedSurfaceId: string | null)
        (preferredSurfaceId: string | null)
        (instrumentId: string)
        (defaultSurfaceId: string)
        : string =
        let byRequested =
            if String.IsNullOrWhiteSpace requestedSurfaceId then
                None
            else
                display.Surfaces
                |> List.tryFind (fun s -> sameId s.SurfaceId requestedSurfaceId)

        let byPreferred =
            if String.IsNullOrWhiteSpace preferredSurfaceId then
                None
            else
                display.Surfaces
                |> List.tryFind (fun s -> sameId s.SurfaceId preferredSurfaceId)

        let byInstrument =
            if String.IsNullOrWhiteSpace instrumentId then
                None
            else
                display.Surfaces
                |> List.tryFind (fun s -> s.InstrumentIds |> List.exists (fun i -> sameId i instrumentId))

        byRequested
        |> Option.orElse byPreferred
        |> Option.orElse byInstrument
        |> Option.orElse (List.tryHead display.Surfaces)
        |> Option.map (fun s -> s.SurfaceId)
        |> Option.defaultValue defaultSurfaceId

    /// Pure CDS routing: resolves an instrument/display request against active displays using configured policy only.
    let routeAttention
        (inventory: DisplayInventory)
        (request: DisplayAttentionRequest)
        : DisplayAttentionDecision =
        let instrumentText =
            match request.InstrumentId with
            | null -> ""
            | s -> s.Trim()

        let descriptorOpt = tryFindInstrument inventory.Catalog request.InstrumentId

        let preferredRole =
            match descriptorOpt with
            | Some d when request.TargetDisplay = AttentionDisplayRole.Unknown -> d.DefaultDisplay
            | _ -> request.TargetDisplay

        let fallbackRole =
            match descriptorOpt with
            | Some d -> d.FallbackDisplay
            | None -> AttentionDisplayRole.Unknown

        let preferredSurface =
            match descriptorOpt with
            | Some d -> d.PreferredSurfaceId
            | None -> ""

        match pickDisplay inventory.Displays preferredRole fallbackRole inventory.Policy.FallbackOrder with
        | None ->
            { Accepted = false
              Reason = "no_matching_display"
              RoutingReason = NoMatchingDisplay
              HostId = ""
              DisplayRole = AttentionDisplayRole.Unknown
              SurfaceId = ""
              InstrumentId = instrumentText
              BringToFront = request.ShowFace
              UsedFallbackDisplay = false }
        | Some(display, usedFallback) ->
            let surfaceId =
                pickSurface display request.SurfaceId preferredSurface instrumentText inventory.Policy.DefaultSurfaceId

            { Accepted = true
              Reason = if usedFallback then "routed_fallback_display" else "routed_display"
              RoutingReason = if usedFallback then RoutedFallbackDisplay else RoutedDisplay
              HostId = display.HostId
              DisplayRole = display.Role
              SurfaceId = surfaceId
              InstrumentId = instrumentText
              BringToFront = request.ShowFace
              UsedFallbackDisplay = usedFallback }
