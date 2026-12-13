namespace AIGuiders.Platform.Modeling.Cockpit.DataBus

/// <summary>Strongly typed Cockpit output channel identity.</summary>
type ChannelId =
    | IdeHealth
    | EnvironmentReadiness
    | Eicas
    | CustomChannel of name: string

module ChannelId =
    let ideHealth = IdeHealth
    let environmentReadiness = EnvironmentReadiness
    let eicas = Eicas

    let value =
        function
        | IdeHealth -> "ide-health"
        | EnvironmentReadiness -> "environment-readiness"
        | Eicas -> "eicas"
        | CustomChannel name -> name

    let parse (raw: string) =
        match raw.Trim().ToLowerInvariant() with
        | "ide-health" -> IdeHealth
        | "environment-readiness" -> EnvironmentReadiness
        | "eicas" -> Eicas
        | _ -> CustomChannel raw
