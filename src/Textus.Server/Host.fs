/// ASP.NET Core wiring for the protected deployment: the API under /api and,
/// optionally, the same reader shell as GitHub Pages so API calls are
/// same-origin. Configuration comes from the environment; secrets come from
/// files the host mounts. Anything missing leaves the API denying everything.
module Textus.Server.Host

open System
open System.IO
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.FileProviders
open Fides
open Textus.Server.Api

type Settings =
    { PolicyFile: string option
      AppKeyFile: string option
      ShellDirectory: string option }

module Settings =
    let private variable name =
        Environment.GetEnvironmentVariable name |> Option.ofObj |> Option.filter (String.IsNullOrWhiteSpace >> not)

    let fromEnvironment () =
        { PolicyFile = variable "TEXTUS_POLICY_FILE"
          AppKeyFile = variable "TEXTUS_GITHUB_APP_KEY_FILE"
          ShellDirectory = variable "TEXTUS_SHELL_DIR" }

/// The policy and ports, or the reasons the server must deny everything.
/// Reasons never include file contents.
let configure (settings: Settings) (log: string -> unit) =
    let readFile label (path: string option) =
        match path with
        | Some p when File.Exists p -> Ok(File.ReadAllText p)
        | Some _ -> Error [ $"{label} file not found" ]
        | None -> Error [ $"{label} file not configured" ]

    let policy = readFile "policy" settings.PolicyFile |> Result.bind Policy.parse
    let key = readFile "GitHub App key" settings.AppKeyFile |> Result.map Secret.create<SecretKind.AppPrivateKey>

    match policy, key with
    | Ok policy, Ok key -> Ok(policy, GitHubPorts.create policy key log)
    | _ ->
        let problemsOf =
            function
            | Error problems -> problems
            | Ok _ -> []

        Error(problemsOf policy @ problemsOf key)

/// Ports used when configuration failed: nothing is reachable.
let closedPorts (log: string -> unit) : Ports =
    { Identify = fun _ -> async.Return(Error ProviderRefusal.Unavailable)
      Grant = fun _ -> async.Return(Error "not configured")
      Read = fun _ _ -> async.Return(Unavailable "not configured")
      Log = log }

let private write (context: HttpContext) (response: ApiResponse) =
    task {
        context.Response.StatusCode <- response.Status
        context.Response.ContentType <- response.ContentType
        response.Headers |> List.iter (fun (name, value) -> context.Response.Headers[name] <- Microsoft.Extensions.Primitives.StringValues value)
        do! context.Response.Body.WriteAsync(response.Body, 0, response.Body.Length)
    }

let private apiRequest (context: HttpContext) (path: string) =
    { Path = path
      Query =
        context.Request.Query
        |> Seq.map (fun pair -> pair.Key, string pair.Value)
        |> Map.ofSeq
      Authorization =
        match string context.Request.Headers["Authorization"] with
        | "" -> None
        | header -> Some header
      Correlation = context.TraceIdentifier }

/// Builds the application. `policy` is `None` when configuration failed.
let build (args: string array) (settings: Settings) (policy: Policy.Policy option) (ports: Ports) =
    let builder = WebApplication.CreateBuilder(args)
    Microsoft.Extensions.Logging.LoggingBuilderExtensions.ClearProviders(builder.Logging) |> ignore
    let app = builder.Build()

    // Shell and API alike are never indexed or framed.
    app.Use(fun (context: HttpContext) (next: RequestDelegate) ->
        context.Response.Headers["X-Robots-Tag"] <- "noindex, nofollow, noarchive"
        context.Response.Headers["X-Frame-Options"] <- "DENY"
        context.Response.Headers["Referrer-Policy"] <- "no-referrer"
        next.Invoke context)
    |> ignore

    app.MapGet("/robots.txt", Func<string>(fun () -> "User-agent: *\nDisallow: /\n")) |> ignore

    app.MapGet(
        "/api/{**path}",
        RequestDelegate(fun context ->
            task {
                let path = string context.Request.RouteValues["path"]
                let! response = handle policy ports (apiRequest context path) |> Async.StartAsTask
                do! write context response
            })
    )
    |> ignore

    match settings.ShellDirectory with
    | Some directory when Directory.Exists directory ->
        let files = new PhysicalFileProvider(Path.GetFullPath directory)
        app.UseDefaultFiles(DefaultFilesOptions(FileProvider = files)) |> ignore
        app.UseStaticFiles(StaticFileOptions(FileProvider = files)) |> ignore
    | _ -> ()

    app
