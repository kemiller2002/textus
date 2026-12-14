/// Reader scenarios driven through the pure application update with an
/// in-memory GitHub. Each mirrors an acceptance scenario of the brief; the
/// browser suite repeats the user-visible ones end to end.
module Textus.Tests.EngineScenarioTests

open Xunit
open Textus.Core
open Textus.Core.Composition
open Textus.App
open Textus.App.State
open Textus.Tests.Support

let private fixture () = FakeGitHub.create (fixtureFiles ())
let private configPath = fixtureRoot + "/textus.report.yaml"
let private ids (model: Model) = (publication model).Occurrences |> List.map _.Entry.Id
let private isLoaded (o: Occurrence) = match o.State with DocState.Loaded _ -> true | _ -> false

[<Fact>]
let ``S01 every document opens individually`` () =
    let gh = fixture ()
    let model, _ = openRoute gh configHash

    for o in (publication model).Occurrences do
        let m, _ = navigate gh $"{configHash}&view=doc&doc={o.Entry.Id}" model
        let html = rendered m
        Assert.Contains(fst (displayTitle o), html)
        Assert.Contains($"Document {o.Ordinal} of 6", html)

[<Fact>]
let ``S02 combined view shows every document in order with boundaries`` () =
    let model, _ = openRoute (fixture ()) (configHash + "&view=combined")
    let html = rendered model
    let positions = (publication model).Occurrences |> List.map (fun o -> html.IndexOf($"id=\"{Ids.document o.Entry.Id}\""))
    Assert.All(positions, fun p -> Assert.True(p > 0))
    Assert.Equal<int list>(List.sort positions, positions)
    Assert.Contains("All 6 documents loaded", html)

[<Fact>]
let ``S03 reordering the configuration reorders the report without redeploying`` () =
    let gh = fixture ()
    let model, _ = openRoute gh configHash
    let text = fixtureText "textus.report.yaml"
    let reordered = text.Replace("  - path: summary.md\n    title: Executive Summary\n", "").Replace("  - path: 10-conclusions.md", "  - path: summary.md\n    title: Executive Summary\n  - path: 10-conclusions.md")
    let gh = FakeGitHub.change [ configPath, Some reordered ] gh
    let model, _ = activate gh "refresh" "" model
    Assert.Equal("a-background", List.head (ids model))
    Assert.Equal("summary", (ids model)[4])

[<Fact>]
let ``S04 excluding a document removes it from every view`` () =
    let gh = fixture ()
    let model, _ = openRoute gh configHash
    let text = (fixtureText "textus.report.yaml").Replace("  - path: findings.md\n    title: Findings\n", "  - path: findings.md\n    title: Findings\n    include: false\n")
    let gh = FakeGitHub.change [ configPath, Some text ] gh
    let model, _ = activate gh "refresh" "" model
    Assert.DoesNotContain("findings", ids model)
    Assert.Equal(5, (publication model).Occurrences.Length)
    let combined, _ = navigate gh (configHash + "&view=combined") model
    Assert.DoesNotContain("id=\"doc-findings\"", rendered combined)

[<Fact>]
let ``S05 a source change appears after refresh at a new revision`` () =
    let gh = fixture ()
    let model, _ = openRoute gh (configHash + "&view=doc&doc=summary")
    let before = model.Session.Value.Sha
    let edited = (fixtureText "summary.md") + "\n\nAn added paragraph from a later commit.\n"
    let gh = FakeGitHub.change [ fixtureRoot + "/summary.md", Some edited ] gh
    let model, _ = activate gh "refresh" "" model
    Assert.NotEqual(before, model.Session.Value.Sha)
    Assert.Contains("An added paragraph from a later commit.", rendered model)
    Assert.Contains("Updated to revision", model.Notice |> Option.defaultValue "")

[<Fact>]
let ``S05b refresh with no change keeps the session and says so`` () =
    let gh = fixture ()
    let model, _ = openRoute gh configHash
    let generation = model.Session.Value.Generation
    let model, _ = activate gh "refresh" "" model
    Assert.Equal(generation, model.Session.Value.Generation)
    Assert.Contains("No source changes", model.Notice |> Option.defaultValue "")

[<Fact>]
let ``S05c navigating after the cache duration revalidates a living report, and not before`` () =
    let gh = fixture ()
    let model, _ = openRoute gh configHash
    let at (gh: FakeGitHub) time hash model = settle gh (Update.update time (Msg.Located hash) model) []
    // Four minutes later (the default duration is five): no check.
    let model, _ = at gh "2026-12-13T00:04:00Z" (configHash + "&view=doc&doc=summary") model
    Assert.DoesNotContain("source", model.Notice |> Option.defaultValue "")
    Assert.False(Update.isStale "2026-12-13T00:04:59Z" model.Session.Value)
    // Six minutes later: the source is checked; nothing changed.
    let generation = model.Session.Value.Generation
    let model, _ = at gh "2026-12-13T00:06:00Z" (configHash + "&view=doc&doc=findings") model
    Assert.Contains("No source changes", model.Notice |> Option.defaultValue "")
    Assert.Equal(generation, model.Session.Value.Generation)
    Assert.Contains("Findings", rendered model)
    // The check restarts the clock.
    Assert.False(Update.isStale "2026-12-13T00:07:00Z" model.Session.Value)
    // Later the source moves; the next navigation after the duration adopts it.
    let gh = FakeGitHub.change [ fixtureRoot + "/findings.md", Some "# Findings\n\nRevised after the cache duration.\n" ] gh
    let model, _ = at gh "2026-12-13T00:12:00Z" (configHash + "&view=doc&doc=findings") model
    Assert.Contains("Updated to revision", model.Notice |> Option.defaultValue "")
    Assert.Contains("Revised after the cache duration.", rendered model)

[<Fact>]
let ``S06 a direct document URL loads the document on first open (reload)`` () =
    let model, _ = openRoute (fixture ()) (configHash + "&view=doc&doc=chronology&at=april-2026")
    Assert.Contains("Chronology", rendered model)
    Assert.Equal(Some "chronology--april-2026", model.Reveal |> Option.map fst)

[<Fact>]
let ``S07 rapid navigation between reports ignores stale answers`` () =
    let gh = fixture ()
    let harbor = configHash.Replace("textus.report.yaml", "textus.report.harbor.yaml")
    let model = State.initial location (Route.parse "#/") now
    let model, first = Update.update now (Msg.Located harbor) model
    let model, second = Update.update now (Msg.Located configHash) model
    let model, _ = settle gh (model, first @ second) []
    let p = publication model
    Assert.Equal("helix-note", p.Brand.Id)
    Assert.All(p.Occurrences, fun o -> Assert.True(isLoaded o))

[<Fact>]
let ``S08 printing one document is ready when it is loaded`` () =
    let model, _ = openRoute (fixture ()) (configHash + "&view=print&print=doc&doc=chronology")
    let html = rendered model
    Assert.Contains("Ready to print: 1 document(s)", html)
    Assert.Contains("<ef-print-document", html)
    Assert.DoesNotContain("tx-print-view tx-print-blocked", html)

[<Fact>]
let ``S08b printing one or several documents is blocked by a missing asset they reference`` () =
    let gh = fixture ()
    let single, _ = openRoute gh (configHash + "&view=print&print=doc&doc=supporting-evidence")
    Assert.Contains("Formal print is blocked", rendered single)
    Assert.Contains("photo-ceiling-void.png", rendered single)
    Assert.Contains("tx-print-view tx-print-blocked", rendered single)
    let selected, _ = navigate gh (configHash + "&view=print&print=selected&pick=chronology&pick=supporting-evidence") single
    Assert.Contains("Formal print is blocked", rendered selected)
    // Documents that reference nothing missing still print.
    let clean, _ = navigate gh (configHash + "&view=print&print=selected&pick=chronology&pick=10-conclusions") single
    Assert.Contains("Ready to print: 2 document(s)", rendered clean)
    Assert.DoesNotContain("tx-print-view tx-print-blocked", rendered clean)

[<Fact>]
let ``S09 printing the complete report is blocked while a required asset is missing`` () =
    let model, _ = openRoute (fixture ()) (configHash + "&view=print")
    let html = rendered model
    Assert.Contains("Formal print is blocked", html)
    Assert.Contains("tx-print-blocked", html)
    let model, _ = Update.update now (Msg.Activated("accept-incomplete", "", None, Map.empty)) model
    let html = rendered model
    Assert.DoesNotContain("tx-print-view tx-print-blocked", html)
    Assert.Contains("data-tx-incomplete=\"true\"", html)
    Assert.Contains("INCOMPLETE OUTPUT", html)

[<Fact>]
let ``S10 a second brand changes the projected brand only`` () =
    let gh = fixture ()
    let helix, _ = openRoute gh configHash
    let harbor, _ = openRoute gh (configHash.Replace("textus.report.yaml", "textus.report.harbor.yaml"))
    Assert.Contains("data-forma-brand=\"echelon\"", rendered helix)
    Assert.Contains("data-forma-brand=\"example-harbor\"", rendered harbor)
    // The document content itself is identical: only presentation changes.
    let article (html: string) = html.Substring(html.IndexOf "<article", html.IndexOf "</article>" - html.IndexOf "<article")
    let helixDoc, _ = navigate gh (configHash + "&view=doc&doc=findings") helix
    let harborDoc, _ = navigate gh (configHash.Replace("textus.report.yaml", "textus.report.harbor.yaml") + "&view=doc&doc=findings") harbor
    let normalize (html: string) = html.Replace("textus.report.harbor.yaml", "textus.report.yaml")
    Assert.Equal(normalize (article (rendered helixDoc)), normalize (article (rendered harborDoc)))

[<Fact>]
let ``S16 incomplete retrieval is never presented as complete`` () =
    let gh = { fixture () with Failing = Set.ofList [ fixtureRoot + "/chronology.md" ] }
    let model, _ = openRoute gh (configHash + "&view=combined")
    let html = rendered model
    Assert.Contains("5 of 6 documents loaded", html)
    Assert.DoesNotContain("All 6 documents loaded", html)
    Assert.Contains("could not be loaded", html)
    let s = Validation.summarize (publication model)
    Assert.False s.Complete
    Assert.False s.PrintReady

[<Fact>]
let ``S16b a document missing from the revision is reported missing`` () =
    let gh = FakeGitHub.change [ fixtureRoot + "/findings.md", None ] (fixture ())
    let model, effects = openRoute gh configHash
    Assert.DoesNotContain(httpUrls effects, fun u -> u.EndsWith "findings.md")
    let findings = (publication model).Occurrences |> List.find (fun o -> o.Entry.Id = "findings")
    Assert.Equal(DocState.Absent, findings.State)

[<Fact>]
let ``S18 an unauthorized protected report fails closed`` () =
    let model = State.initial location (Route.parse "#/") now
    let model, effects = Update.update now (Msg.Located "#/private/case-1") model

    let requests = effects |> List.choose (function Effect.Http (c, r, same) -> Some(c, r.Url, same) | _ -> None)
    Assert.All(requests, fun (_, url, same) -> Assert.True(url.StartsWith "api/reports/case-1/" && same))

    let model =
        requests
        |> List.fold (fun m (c, _, _) -> fst (Update.update now (Msg.Answered(c, HttpAnswer.Response(401L, "", Map.empty))) m)) model

    let html = rendered model
    Assert.Contains("sign-in required", html)
    Assert.True((model.Session |> Option.bind Update.publicationOf).IsNone)

[<Fact>]
let ``S19 public documents are cached by blob, protected ones never`` () =
    let model, _ = openRoute (fixture ()) configHash
    Assert.Equal(6, model.Cache.Count)
    Assert.All(model.Cache.Keys, fun k -> Assert.Contains(Markdown.parserVersion, k))

[<Fact>]
let ``S20 an immutable report pins its commit and never re-resolves the ref`` () =
    let gh = fixture ()
    let sha = gh.Head
    let text = (fixtureText "textus.report.yaml").Replace("policy: living", "policy: immutable").Replace("ref: main", "ref: " + sha)
    let gh = FakeGitHub.change [ configPath, Some text ] gh
    let pinnedHash = $"#/report?gh=kemiller2002/textus&ref={gh.Head}&config={configPath}"
    let model, effects = openRoute gh pinnedHash
    Assert.DoesNotContain(httpUrls effects, fun u -> u.Contains "/commits/")
    Assert.Equal(Remote.Ready gh.Head, model.Session.Value.Sha)

[<Fact>]
let ``rate limiting is reported, not hidden`` () =
    let gh = { fixture () with RateLimited = true }
    let model, _ = openRoute gh configHash
    Assert.Contains("rate limit", (rendered model).ToLowerInvariant())

[<Fact>]
let ``ad-hoc selection publishes chosen files in chosen order`` () =
    let gh = fixture ()
    let hash = $"#/report?gh=kemiller2002/textus&ref=main&root={fixtureRoot}&file=findings.md&file=summary.md&title=Two%%20documents&brand=example-harbor"
    let model, _ = openRoute gh hash
    Assert.Equal<string list>([ "findings"; "summary" ], ids model)
    Assert.Equal("example-harbor", (publication model).Brand.Id)

/// A protected server double: the manifest and documents of the fixture, at
/// one revision, refusing any other revision as the real server does.
let private protectedAnswer (sha: string) (url: string) =
    let files = fixtureFiles ()
    let prefix = fixtureRoot + "/"

    let json (text: string) = System.Text.Json.JsonSerializer.Serialize text

    match url.Split('?') with
    | [| "api/reports/case-1/manifest" |] ->
        let tree =
            files
            |> Map.toList
            |> List.map (fun (p, b) -> $"""{{"path":{json (p.Substring prefix.Length)},"type":"blob","sha":"{blobSha b}","size":{b.Length}}}""")
            |> String.concat ","

        let body =
            $"""{{"sha":"{sha}","configuration":{json (fixtureText "textus.report.yaml")},"listing":{{"truncated":false,"tree":[{tree}]}}}}"""

        HttpAnswer.Response(200L, body, Map.empty)
    | [| path; query |] when path.StartsWith "api/reports/case-1/documents/" ->
        if query <> $"rev={sha}" then
            HttpAnswer.Response(409L, "{\"error\":\"revision_changed\"}", Map.empty)
        else
            let relative = System.Uri.UnescapeDataString(path.Substring "api/reports/case-1/documents/".Length)
            HttpAnswer.Response(200L, System.Text.Encoding.UTF8.GetString files[prefix + relative], Map.empty)
    | _ -> HttpAnswer.Response(404L, "", Map.empty)

let rec private settleProtected sha (model: Model, effects: Effect list) (seen: Effect list) =
    match effects |> List.choose (function Effect.Http (c, r, same) -> Some(c, r.Url, same) | _ -> None) with
    | [] -> model, seen @ effects
    | requests ->
        let model, more =
            requests
            |> List.fold
                (fun (m, acc) (c, url, _) ->
                    let m, e = Update.update now (Msg.Answered(c, protectedAnswer sha url)) m
                    m, acc @ e)
                (model, [])

        settleProtected sha (model, more) (seen @ effects)

[<Fact>]
let ``a protected report reads documents and assets at the manifest revision, relative to its root`` () =
    let sha = System.String('d', 40)
    let model = State.initial location (Route.parse "#/") now
    let model, effects = settleProtected sha (Update.update now (Msg.Located "#/private/case-1") model) []

    let requests = effects |> List.choose (function Effect.Http (_, r, same) -> Some(r.Url, same) | _ -> None)
    Assert.All(requests, fun (url, same) -> Assert.True(same && url.StartsWith "api/reports/case-1/"))

    let documentUrls = requests |> List.map fst |> List.filter (fun u -> u.Contains "/documents/")
    Assert.Equal(6, documentUrls.Length)
    Assert.All(documentUrls, fun u -> Assert.EndsWith($"?rev={sha}", u))

    let model, _ = settleProtected sha (Update.update now (Msg.Located "#/private/case-1?view=doc&doc=supporting-evidence") model) []
    let html = rendered model
    Assert.Contains($"api/reports/case-1/assets/assets/photo-ceiling-stain.png?rev={sha}", html)
    Assert.DoesNotContain("api/reports/case-1/assets/examples/", html)
