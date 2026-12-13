/// The real ASP.NET host over HTTP, started without configuration: it must
/// come up and deny everything.
module Textus.Server.Tests.HostTests

open System
open System.Net.Http
open Xunit
open Textus.Server

[<Fact>]
let ``missing configuration is refused with reasons and no secrets`` () =
    match Host.configure { PolicyFile = None; AppKeyFile = None; ShellDirectory = None } ignore with
    | Ok _ -> failwith "configuration unexpectedly accepted"
    | Error problems ->
        Assert.Contains("policy file not configured", problems)
        Assert.Contains("GitHub App key file not configured", problems)

[<Fact>]
let ``an unconfigured server is up, unindexed and denies the API`` () =
    let settings: Host.Settings = { PolicyFile = None; AppKeyFile = None; ShellDirectory = None }
    let app = Host.build [| "--urls"; "http://127.0.0.1:0" |] settings None (Host.closedPorts ignore)
    app.StartAsync().Wait()

    try
        let address =
            app.Urls |> Seq.head

        use client = new HttpClient(BaseAddress = Uri address)
        use request = new HttpRequestMessage(HttpMethod.Get, "/api/reports/case-1/manifest")
        request.Headers.Add("Authorization", "Bearer ghu_anything")
        use response = client.Send request
        Assert.Equal(503, int response.StatusCode)
        Assert.Equal("no-store, private", response.Headers.CacheControl.ToString())
        Assert.Contains("noindex", String.Join(",", response.Headers.GetValues "X-Robots-Tag"))

        let robots = client.GetStringAsync("/robots.txt").Result
        Assert.Contains("Disallow: /", robots)
    finally
        app.StopAsync().Wait()
