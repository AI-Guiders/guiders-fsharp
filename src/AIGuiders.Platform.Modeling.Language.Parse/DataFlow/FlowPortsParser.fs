namespace AIGuiders.Platform.Modeling.Language.Parse.DataFlow

open System
open AIGuiders.Platform.Modeling.Language.Parse.Core
open AIGuiders.Platform.Modeling.Language.Parse.Syntax

/// <c>ports</c> … <c>end ports</c> — <c>input stream|scalar Name: Type</c>, <c>output stream Name: Type</c>.
module FlowPortsParser =

    [<RequireQualifiedAccess>]
    type PortShape =
        | Stream
        | Scalar

    type ParsedPortDecl =
        { Name: string
          ValueType: string
          Shape: PortShape }

    type ParsedParamDecl =
        { Name: string
          ValueType: string
          Default: string option
          ColumnBinding: string option }

    type ParsedPorts =
        { Inputs: ParsedPortDecl[]
          Outputs: ParsedPortDecl[]
          Params: ParsedParamDecl[]
          DefaultInput: string option
          DefaultOutput: string option }

    let toPortType (decl: ParsedPortDecl) =
        match decl.Shape with
        | PortShape.Stream -> PortType.Stream decl.ValueType
        | PortShape.Scalar -> PortType.Scalar decl.ValueType

    let private validateDefaultPort (role: string) (name: string) (decls: ParsedPortDecl[]) (spanOffset: int option) =
        if String.IsNullOrWhiteSpace name then
            raise (LanguageParseException($"default {role} requires a port name.", ?sourceOffset = spanOffset))

        if not (decls |> Array.exists (fun d -> String.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))) then
            raise (LanguageParseException($"default {role} '{name}' is not declared in this ports block.", ?sourceOffset = spanOffset))

    let projectPortsFromAst (members: SurfaceAstNode[]) : ParsedPorts =
        let inputs = ResizeArray<ParsedPortDecl>()
        let outputs = ResizeArray<ParsedPortDecl>()
        let paramsDecls = ResizeArray<ParsedParamDecl>()
        let mutable defaultInput = None
        let mutable defaultInputOffset = None
        let mutable defaultOutput = None
        let mutable defaultOutputOffset = None

        for memberNode in members do
            match memberNode with
            | SurfaceAstNode.PortDeclaration decl ->
                let shape =
                    match decl.PortShape with
                    | Some PortShapeSyntax.Scalar -> PortShape.Scalar
                    | _ -> PortShape.Stream

                match decl.Role with
                | PortDeclRole.PortInput ->
                    inputs.Add { Name = decl.PortName; ValueType = decl.ValueType |> Option.defaultValue ""; Shape = shape }
                | PortDeclRole.PortOutput ->
                    if shape = PortShape.Scalar then
                        raise (LanguageParseException("output ports must be stream (row batch).", decl.Span.Start))
                    outputs.Add { Name = decl.PortName; ValueType = decl.ValueType |> Option.defaultValue ""; Shape = shape }
                | PortDeclRole.PortParam ->
                    paramsDecls.Add
                        { Name = decl.PortName
                          ValueType = decl.ValueType |> Option.defaultValue ""
                          Default = decl.DefaultValue
                          ColumnBinding = decl.ColumnBinding }
            | SurfaceAstNode.ClauseDeclaration clause ->
                match clause.Kind with
                | ClauseKind.DefaultPortClause(direction, portName) ->
                    match direction with
                    | PortDirection.Input ->
                        defaultInput <- Some portName
                        defaultInputOffset <- Some clause.Span.Start
                    | PortDirection.Output ->
                        defaultOutput <- Some portName
                        defaultOutputOffset <- Some clause.Span.Start
                | _ ->
                    let lineText = clause.Tokens |> Array.map (fun t -> t.Text) |> String.concat " "
                    raise (LanguageUnexpectedStatementException($"Unexpected clause '{lineText}' in ports block.", clause.Span.Start))
            | SurfaceAstNode.BlankLine _
            | SurfaceAstNode.EndBlock _ -> ()
            | node when SurfaceAst.isTrivia node -> ()
            | other ->
                let lineText = SurfaceAst.tokens other |> Array.map (fun t -> t.Text) |> String.concat " "
                raise (LanguageUnexpectedStatementException($"Unexpected statement '{lineText}' in ports block.", (SurfaceAst.span other).Start))

        let inputsArr = inputs.ToArray()
        let outputsArr = outputs.ToArray()

        defaultInput |> Option.iter (fun name -> validateDefaultPort "input" name inputsArr defaultInputOffset)
        defaultOutput |> Option.iter (fun name -> validateDefaultPort "output" name outputsArr defaultOutputOffset)

        { Inputs = inputsArr
          Outputs = outputsArr
          Params = paramsDecls.ToArray()
          DefaultInput = defaultInput
          DefaultOutput = defaultOutput }

    let tryProjectPortsFromAst (members: SurfaceAstNode[]) : ParsedPorts option =
        try
            Some(projectPortsFromAst members)
        with :? LanguageParseException -> None
