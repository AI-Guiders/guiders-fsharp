namespace AIGuiders.Platform.Modeling.Cockpit.Cds

open System.Collections.Generic
open System.Text.Json

/// <summary>Strongly typed MFD page identity (ADR 0036/0097).</summary>
[<Struct; StructuralEquality; StructuralComparison>]
type MfdPage =
    | Nav
    | Sys
    | Chk
    | Ecl
    | Qrh
    | Gates

module MfdPage =
    let parse (raw: string | null) =
        if System.String.IsNullOrWhiteSpace raw then Nav
        else
            match raw.Trim().ToLowerInvariant() with
            | "sys" -> Sys
            | "chk" -> Chk
            | "ecl" -> Ecl
            | "qrh" -> Qrh
            | "gates" -> Gates
            | _ -> Nav

    let toWire =
        function
        | Nav -> "nav"
        | Sys -> "sys"
        | Chk -> "chk"
        | Ecl -> "ecl"
        | Qrh -> "qrh"
        | Gates -> "gates"

/// <summary>Strongly typed desk detail verbosity level.</summary>
[<Struct; StructuralEquality; StructuralComparison>]
type DeskDetailLevel =
    | Slim
    | NavDetail
    | Full

/// <summary>Typed instrument identity in CDS.</summary>
[<Struct; StructuralEquality; StructuralComparison>]
type InstrumentId = InstrumentId of value: string

/// <summary>Typed display surface identity in CDS.</summary>
[<Struct; StructuralEquality; StructuralComparison>]
type SurfaceId = SurfaceId of value: string

/// <summary>Typed display host identity in CDS.</summary>
[<Struct; StructuralEquality; StructuralComparison>]
type HostId = HostId of value: string

/// <summary>Pure domain reason for display attention routing.</summary>
[<Struct; StructuralEquality; StructuralComparison>]
type DisplayRoutingReason =
    | RoutedDisplay
    | RoutedFallbackDisplay
    | NoMatchingDisplay

/// <summary>CDS input: normalize MFD/go attention before channel dispatch (ADR 0036/0097).
/// Nullability mirrors C# `string?` inputs.</summary>
[<CLIMutable>]
type AttentionRoutingInput =
    { MfdExplicit: string | null
      GoVerb: string | null
      SeatsMode: bool
      DefaultMfd: string | null }

/// <summary>CDS decision after attention routing.</summary>
[<CLIMutable>]
type AttentionRoutingDecision =
    { Mfd: string
      GoVerb: string
      DeskDetailNavForced: bool }

/// <summary>CDS decision: desk_detail / nav_detail resolution (ADR 0097).</summary>
[<CLIMutable>]
type DeskDetailDecision =
    { DeskDetail: string
      WantNav: bool }

/// <summary>CDS go-verb catalog entry: organ tool + default args (ADR 0036).</summary>
[<CLIMutable>]
type DeskGoMapEntry =
    { Tool: string
      Defaults: IReadOnlyDictionary<string, JsonElement> }
