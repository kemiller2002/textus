/// The protected API, called directly (not through the reader), for every
/// protected operation: deny by default, separate authorization per resource
/// kind, no content read before authorization, nothing cacheable or indexable.
module Textus.Server.Tests.ApiTests

open System.Text.Json
open Xunit
open Textus.Server
open Textus.Server.Api
open Textus.Server.Tests.Support

let private routes =
    [ "reports/case-1/manifest"
      "reports/case-1/documents/summary.md"
      "reports/case-1/assets/assets/photo-ceiling-stain.png" ]

let private status (r: ApiResponse) = r.Status

[<Fact>]
let ``every protected route without a token is 401 and reads nothing`` () =
    let w = world ()

    routes
    |> List.iter (fun path ->
        let response = run w (request None path)
        Assert.Equal(401, response.Status)
        Assert.Equal(Some "Bearer", header "WWW-Authenticate" response))

    Assert.Empty(w.Reads)

[<Fact>]
let ``malformed authorization headers are 401`` () =
    let w = world ()

    [ Some "Basic YWxpY2U6cGFzcw=="; Some "Bearer "; Some "Bearer ghu alice"; Some "ghu_alice" ]
    |> List.iter (fun header ->
        let response = run w { request None routes[1] with Authorization = header }
        Assert.Equal(401, response.Status))

    Assert.Empty(w.Reads)

[<Fact>]
let ``an unknown or revoked token is 401 on every route`` () =
    let w = world ()
    routes |> List.iter (fun path -> Assert.Equal(401, status (run w (request (Some "ghu_revoked") path))))
    Assert.Empty(w.Reads)

[<Fact>]
let ``a signed-in stranger is 403 on every route and reads nothing`` () =
    let w = world ()
    routes |> List.iter (fun path -> Assert.Equal(403, status (run w (request (Some "ghu_carol") path))))
    Assert.Empty(w.Reads)
    Assert.All(w.Logs, fun line -> Assert.DoesNotContain("summary.md", line))

[<Fact>]
let ``asset access is authorized separately from documents`` () =
    let w = world ()
    Assert.Equal(200, status (run w (request (Some "ghu_bob") routes[1])))
    Assert.Equal(403, status (run w (request (Some "ghu_bob") routes[2])))
    Assert.Equal(200, status (run w (request (Some "ghu_alice") routes[2])))

[<Fact>]
let ``an unknown publication is 403, the same as a forbidden one`` () =
    let w = world ()
    Assert.Equal(403, status (run w (request (Some "ghu_alice") "reports/nope/manifest")))
    Assert.Equal(403, status (run w (request (Some "ghu_alice") "reports/case-2/manifest")))

[<Fact>]
let ``with no policy loaded everything is 503, even for a valid reader`` () =
    let w = world ()

    routes
    |> List.iter (fun path ->
        let response = handle None (ports w) (request (Some "ghu_alice") path) |> Async.RunSynchronously
        Assert.Equal(503, response.Status))

    Assert.Empty(w.Reads)

[<Fact>]
let ``identity provider outage fails closed with 503`` () =
    let w = world ()
    w.IdentityUp <- false
    Assert.Equal(503, status (run w (request (Some "ghu_alice") routes[1])))
    Assert.Empty(w.Reads)

[<Fact>]
let ``installation token failure fails closed with 503`` () =
    let w = world ()
    w.GrantUp <- false
    Assert.Equal(503, status (run w (request (Some "ghu_alice") routes[1])))
    Assert.Empty(w.Reads)

[<Fact>]
let ``an authorized reader gets the document at the resolved revision`` () =
    let w = world ()
    let response = run w (request (Some "ghu_alice") routes[1])
    Assert.Equal(200, response.Status)
    Assert.Contains("Executive Summary", bodyText response)
    Assert.Equal(Some head, header "X-Textus-Revision" response)

[<Fact>]
let ``the manifest lists only what the publication exposes`` () =
    let w = world ()
    let response = run w (request (Some "ghu_bob") routes[0])
    Assert.Equal(200, response.Status)
    use doc = JsonDocument.Parse(bodyText response)
    let root = doc.RootElement
    Assert.Equal(head, root.GetProperty("sha").GetString())
    Assert.Contains("Water Damage Review", root.GetProperty("configuration").GetString())

    let paths =
        root.GetProperty("listing").GetProperty("tree").EnumerateArray()
        |> Seq.map (fun e -> e.GetProperty("path").GetString())
        |> Set.ofSeq

    Assert.Contains("summary.md", paths)
    Assert.Contains("assets/photo-ceiling-stain.png", paths)
    Assert.DoesNotContain("internal-notes.md", paths)
    Assert.DoesNotContain("appendix-draft-notes.md", paths)
    Assert.DoesNotContain("deploy.yaml", paths)
    Assert.DoesNotContain("textus.report.harbor.yaml", paths)
    // SR-001: unrelated files of a served type are neither listed nor served.
    Assert.Contains("assets/floor-plan.png", paths)
    Assert.DoesNotContain("payroll-ledger.csv", paths)
    Assert.DoesNotContain("scans/other-case-scan.png", paths)
    Assert.DoesNotContain("assets-archive/old.pdf", paths)

[<Fact>]
let ``unrelated files under the report root are not served as assets`` () =
    let w = world ()

    [ "reports/case-1/assets/payroll-ledger.csv"
      "reports/case-1/assets/scans/other-case-scan.png"
      "reports/case-1/assets/assets-archive/old.pdf"
      "reports/case-1/assets/assets/..%2Fpayroll-ledger.csv"
      "reports/case-1/assets/assets/%2E%2E/scans/other-case-scan.png"
      "reports/case-1/assets/assets%2F..%2F..%2F..%2FREADME.md"
      "reports/case-1/assets/%252e%252e/payroll-ledger.csv" ]
    |> List.iter (fun path ->
        let response = run w (request (Some "ghu_alice") path)
        Assert.Equal(404, response.Status)
        Assert.DoesNotContain("SECRET-UNRELATED", bodyText response))

    Assert.DoesNotContain(w.Reads, fun r ->
        match r with
        | FileAt(_, _, _, p) -> p.Contains "payroll" || p.Contains "scans/" || p.Contains "assets-archive" || p.EndsWith "README.md"
        | _ -> false)

[<Fact>]
let ``unlisted files, traversal and configuration files are not served`` () =
    let w = world ()

    [ "reports/case-1/documents/internal-notes.md"
      "reports/case-1/documents/appendix-draft-notes.md"
      "reports/case-1/documents/..%2F..%2F..%2FREADME.md"
      "reports/case-1/documents/../../README.md"
      "reports/case-1/assets/deploy.yaml"
      "reports/case-1/assets/textus.report.yaml"
      "reports/case-1/assets/summary.md" ]
    |> List.iter (fun path ->
        let response = run w (request (Some "ghu_alice") path)
        Assert.Equal(404, response.Status)
        Assert.DoesNotContain("SECRET-UNLISTED-CONTENT", bodyText response))

    Assert.DoesNotContain(w.Reads, fun r ->
        match r with
        | FileAt(_, _, _, p) -> p.EndsWith "internal-notes.md" || p.EndsWith "deploy.yaml" || p.EndsWith "README.md"
        | _ -> false)

[<Fact>]
let ``a request for a superseded revision is told the revision changed`` () =
    let w = world ()
    let stale = { request (Some "ghu_alice") routes[1] with Query = Map.ofList [ "rev", older ] }
    Assert.Equal(409, status (run w stale))
    let current = { request (Some "ghu_alice") routes[1] with Query = Map.ofList [ "rev", head ] }
    Assert.Equal(200, status (run w current))

[<Fact>]
let ``an immutable publication reads its pinned commit and never resolves a ref`` () =
    let w = world ()
    let response = run w (request (Some "ghu_carol") "reports/case-2/documents/summary.md")
    Assert.Equal(200, response.Status)
    Assert.Equal(Some older, header "X-Textus-Revision" response)
    Assert.DoesNotContain(w.Reads, fun r -> match r with HeadOf _ -> true | _ -> false)
    Assert.All(w.Reads, fun r -> match r with FileAt(_, _, sha, _) -> Assert.Equal(older, sha) | _ -> ())

[<Fact>]
let ``every response is private, uncacheable and unindexed`` () =
    let w = world ()

    [ request (Some "ghu_alice") routes[0]
      request (Some "ghu_alice") routes[1]
      request (Some "ghu_alice") routes[2]
      request None routes[1]
      request (Some "ghu_carol") routes[1] ]
    |> List.iter (fun req ->
        let response = run w req
        Assert.Equal(Some "no-store, private", header "Cache-Control" response)
        Assert.Equal(Some "noindex, nofollow, noarchive", header "X-Robots-Tag" response)
        Assert.Equal(Some "nosniff", header "X-Content-Type-Options" response))

[<Fact>]
let ``assets are served with their type and a sandbox, documents as plain text`` () =
    let w = world ()
    let image = run w (request (Some "ghu_alice") routes[2])
    Assert.Equal("image/png", image.ContentType)
    Assert.Equal(Some "default-src 'none'; sandbox", header "Content-Security-Policy" image)
    let pdf = run w (request (Some "ghu_alice") "reports/case-1/assets/exhibits/exhibit-a-maintenance-log.pdf")
    Assert.Equal("application/pdf", pdf.ContentType)
    Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Body, 0, 4))
    let document = run w (request (Some "ghu_alice") routes[1])
    Assert.Equal("text/plain; charset=utf-8", document.ContentType)

[<Fact>]
let ``logs never carry tokens or document text`` () =
    let w = world ()
    routes |> List.iter (fun path -> run w (request (Some "ghu_carol") path) |> ignore)
    routes |> List.iter (fun path -> run w (request (Some "ghu_alice") path) |> ignore)
    Assert.All(w.Logs, fun line ->
        Assert.DoesNotContain("ghu_", line)
        Assert.DoesNotContain("ghs_", line)
        Assert.DoesNotContain("Executive Summary", line))

[<Fact>]
let ``unknown API routes are 404 before any authentication work`` () =
    let w = world ()
    [ "reports/case-1"; "reports/case-1/search"; "reports/case-1/documents/"; "admin" ]
    |> List.iter (fun path -> Assert.Equal(404, status (run w (request (Some "ghu_alice") path))))
    Assert.Empty(w.Reads)
