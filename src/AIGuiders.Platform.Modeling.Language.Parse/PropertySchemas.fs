namespace AIGuiders.Platform.Modeling.Language.Parse

open System

/// <summary>Domain-neutral property schema definitions for block parsers.</summary>
module PropertySchemas =

    type PropertyValueType =
        | Scalar
        | String
        | DateRange
        | QualifiedName
        | CommaList
        | RestOfLine
        | ColumnBinding

    type PropertySpec =
        { Name: string
          ValueType: PropertyValueType }

    let spec name valueType : PropertySpec =
        { Name = name
          ValueType = valueType }

    /// <summary>Default end-keyword resolver for multi-word block headers: uses the last segment unless overridden.</summary>
    let resolveEndKind (blockName: string) : string =
        let parts = blockName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        if parts.Length = 0 then blockName
        elif parts.Length > 1 then parts.[parts.Length - 1]
        else blockName
