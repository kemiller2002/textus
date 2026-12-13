/// Bounded YAML reading into a plain value tree. Uses YamlDotNet's
/// representation model only (no reflection, no type activation), so
/// untrusted YAML can never instantiate objects.
module Textus.Core.Yaml

open System.IO
open YamlDotNet.RepresentationModel

let maxBytes = 64 * 1024
let maxNodes = 5000
let maxDepth = 32

let rec private convert (budget: int ref) depth (node: YamlNode) : Result<YamlValue, string> =
    budget.Value <- budget.Value - 1

    if budget.Value < 0 then
        Error "YAML has too many nodes"
    elif depth > maxDepth then
        Error "YAML is nested too deeply"
    else
        match node with
        | :? YamlScalarNode as scalar ->
            match scalar.Value, scalar.Style with
            | null, _ -> Ok YamlValue.Null
            | ("~" | "null" | ""), YamlDotNet.Core.ScalarStyle.Plain -> Ok YamlValue.Null
            | value, _ -> Ok(YamlValue.Scalar value)
        | :? YamlSequenceNode as sequence ->
            sequence.Children
            |> Seq.fold
                (fun acc child ->
                    match acc with
                    | Error e -> Error e
                    | Ok items -> convert budget (depth + 1) child |> Result.map (fun v -> v :: items))
                (Ok [])
            |> Result.map (List.rev >> YamlValue.Sequence)
        | :? YamlMappingNode as mapping ->
            mapping.Children
            |> Seq.fold
                (fun acc (KeyValue (key, value)) ->
                    match acc, key with
                    | Error e, _ -> Error e
                    | Ok fields, (:? YamlScalarNode as k) when not (isNull k.Value) ->
                        convert budget (depth + 1) value |> Result.map (fun v -> (k.Value, v) :: fields)
                    | Ok _, _ -> Error "YAML mapping keys must be plain text")
                (Ok [])
            |> Result.map (List.rev >> YamlValue.Mapping)
        | _ -> Error "unsupported YAML node"

/// Parses one YAML document. Empty input is Null.
let parse (text: string) : Result<YamlValue, string> =
    if text.Length > maxBytes then
        Error $"YAML exceeds {maxBytes} bytes"
    else
        try
            let stream = YamlStream()
            stream.Load(new StringReader(text))

            match List.ofSeq stream.Documents with
            | [] -> Ok YamlValue.Null
            | [ document ] -> convert (ref maxNodes) 0 document.RootNode
            | _ -> Error "expected a single YAML document"
        with ex ->
            Error $"invalid YAML: {ex.Message}"

let field name (fields: (string * YamlValue) list) =
    fields |> List.tryFind (fst >> (=) name) |> Option.map snd

let scalar =
    function
    | YamlValue.Scalar s -> Some s
    | _ -> None
