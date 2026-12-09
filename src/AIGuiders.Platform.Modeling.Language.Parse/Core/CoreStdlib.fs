namespace AIGuiders.Platform.Modeling.Language.Parse.Core

open System
open System.IO
open System.Reflection
open AIGuiders.Platform.Modeling.Paths
open AIGuiders.Platform.Modeling.Language.Parse.Lexing

/// <summary>Embedded core stdlib resources (<c>stdlib/**/*.lang</c>) shipped with <c>AIGuiders.Platform.Modeling.Language.Parse</c>.</summary>
module CoreStdlib =

    let private assembly = Assembly.GetExecutingAssembly()

    let listResourcePaths () : string list =
        assembly.GetManifestResourceNames()
        |> Array.filter (fun n -> n.StartsWith("stdlib/", StringComparison.OrdinalIgnoreCase))
        |> Array.sort
        |> Array.toList

    let tryReadResource (logicalPath: string) : string option =
        if String.IsNullOrWhiteSpace logicalPath then
            None
        else
            let normalized = (LogicalPath.Create logicalPath).Value.TrimStart('/')
            use stream = assembly.GetManifestResourceStream(normalized)
            if isNull stream then
                None
            else
                use reader = new StreamReader(stream)
                Some(reader.ReadToEnd())

    let allResources () : (string * string) list =
        listResourcePaths ()
        |> List.choose (fun path ->
            tryReadResource path |> Option.map (fun text -> path, text))

    let defaultRuleManifest : Lazy<RuleManifest> =
        lazy
            (match tryReadResource "stdlib/rules/rules.lang" with
             | Some text -> RuleManifest.ofPipeTable text
             | None -> RuleManifest.empty)

    let defaultRuleTexts : Lazy<RuleTexts> =
        lazy
            (let mutable texts = RuleTexts.empty
             match tryReadResource "stdlib/texts/rules.en.lang" with
             | Some en -> texts <- texts |> RuleTexts.withLanguage "en-US" en
             | None -> ()
             match tryReadResource "stdlib/texts/rules.ru.lang" with
             | Some ru -> texts <- texts |> RuleTexts.withLanguage "ru-RU" ru
             | None -> ()
             texts)

    let defaultCoreUnits : Lazy<UnitManifest> =
        lazy
            (match tryReadResource "stdlib/units/core_units.lang" with
             | Some text -> UnitManifest.ofPipeTable text
             | None -> UnitManifest.empty)

    let defaultOperatorsTable : Lazy<string> =
        lazy (tryReadResource "stdlib/subgrammars/operators.lang" |> Option.defaultValue "")

    let timeTypesSource : Lazy<string option> =
        lazy (tryReadResource "stdlib/types/time.lang")
