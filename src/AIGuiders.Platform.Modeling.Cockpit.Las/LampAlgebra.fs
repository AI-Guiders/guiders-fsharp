namespace AIGuiders.Platform.Modeling.Cockpit.Las

open System

module AnnunciatorLamp =
    /// Lamp row algebra: level ordering Ok < Advisory < Caution < Critical (EICAS strip priority).
    let severityRank (level: AnnunciatorLampLevel) =
        match level with
        | Ok -> 0
        | Advisory -> 1
        | Caution -> 2
        | Critical -> 3

    /// Highest severity across a strip (drives master lamp).
    let maxLevel (items: AnnunciatorLampItem seq) =
        if Seq.isEmpty items then
            Ok
        else
            items
            |> Seq.map (fun i -> i.Level)
            |> Seq.maxBy severityRank

module LasAlgebra =
    /// Dark Cockpit rule: only non-Ok lamps stay illuminated.
    let isLit (item: AnnunciatorLampItem) = item.Level <> Ok

    /// Returns only illuminated (non-Ok) lamps.
    let darkCockpit (items: AnnunciatorLampItem list) =
        items |> List.filter isLit

    /// Orders lamps from highest severity to lowest, preserving relative order within the same level.
    let bySeverityDesc (items: AnnunciatorLampItem list) =
        items |> List.sortByDescending (fun i -> AnnunciatorLamp.severityRank i.Level)

    /// Replaces an existing lamp with the same Id (ordinal ignore-case) or appends a new one.
    let upsert (item: AnnunciatorLampItem) (items: AnnunciatorLampItem list) =
        let exists =
            items
            |> List.exists (fun x -> String.Equals(x.Id, item.Id, StringComparison.OrdinalIgnoreCase))

        if exists then
            items
            |> List.map (fun x ->
                if String.Equals(x.Id, item.Id, StringComparison.OrdinalIgnoreCase) then
                    item
                else
                    x)
        else
            items @ [ item ]

    /// Removes a lamp by Id (ordinal ignore-case).
    let remove (id: string) (items: AnnunciatorLampItem list) =
        items
        |> List.filter (fun x -> not (String.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)))

    /// Produces a complete LAS strip snapshot with master lamp, active Dark Cockpit cells, and severity counts.
    let summarize (items: AnnunciatorLampItem list) : LasStripSnapshot =
        let active = items |> darkCockpit |> bySeverityDesc

        let countLevel target =
            active |> List.filter (fun i -> i.Level = target) |> List.length

        { MasterLevel = AnnunciatorLamp.maxLevel items
          ActiveLamps = active
          AllLamps = items
          CriticalCount = countLevel Critical
          CautionCount = countLevel Caution
          AdvisoryCount = countLevel Advisory }

    /// Returns lit entries that have not yet been acknowledged.
    let unacknowledgedLit (entries: LasLampEntry list) =
        entries |> List.filter (fun e -> isLit e.Item && not e.Acknowledged)
