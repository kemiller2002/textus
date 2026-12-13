module Textus.Server.Program

open System

/// One JSON line per event on standard output. Callers pass only event
/// metadata: never document text, paths, tokens or keys.
let private log (line: string) = Console.Out.WriteLine line

[<EntryPoint>]
let main args =
    let settings = Host.Settings.fromEnvironment ()

    let policy, ports =
        match Host.configure settings log with
        | Ok(policy, ports) ->
            log $"""{{"event":"started","publications":{policy.Publications.Count}}}"""
            Some policy, ports
        | Error problems ->
            problems |> List.iter (fun p -> log $"""{{"event":"configuration_refused","problem":{Text.Json.JsonSerializer.Serialize p}}}""")
            None, Host.closedPorts log

    (Host.build args settings policy ports).Run()
    0
