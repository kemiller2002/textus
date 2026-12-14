/// Full-text search (TXT-019): the pure index and query, and search driven
/// through the application loop while documents are still loading.
module Textus.Tests.SearchTests

open Xunit
open Textus.Core
open Textus.Core.Composition
open Textus.App
open Textus.App.State
open Textus.Tests.Support

let private fixture () = FakeGitHub.create (fixtureFiles ())

let private sample =
    parseDoc
        "notes/sample.md"
        "Opening remark about calibration.\n\n# Survey Notes\n\nThe theodolite was levelled twice.\n\n## Instruments\n\n| Item | Serial |\n|---|---|\n| Theodolite | TH-42 |\n\n```\nlevel --check\n```\n\n## Weather\n\nOvercast; light drizzle after noon.[^w]\n\n[^w]: Station record WX-7 notes drizzle from 12:10.\n"

let private publicationOf (document: Document) =
    let config =
        ReportConfig.adhoc { ReportConfig.GitHubSource.Owner = "o"; Repository = "r"; Ref = "main"; Root = "" } "T" [ document.Identity.Path ] "textus"

    let id = (ReportConfig.included config).Head.Id
    compose config (Map.ofList [ id, DocState.Loaded document ]) None None [], id

let private search (query: string) =
    let publication, id = publicationOf sample
    Search.run publication (Map.ofList [ id, Search.index sample ]) query

let private text (hit: Search.Hit) = hit.Snippet |> List.map _.Text |> String.concat ""
let private marked (hit: Search.Hit) = hit.Snippet |> List.filter _.Match |> List.map _.Text

[<Fact>]
let ``the index covers opening text, headings, tables, code and footnotes`` () =
    let index = Search.index sample
    Assert.Equal<string option list>([ None; Some "survey-notes"; Some "instruments"; Some "weather"; Some "fn:w" ], index.Sections |> List.map _.Anchor)
    Assert.Contains("TH-42", index.Sections[2].Text)
    Assert.Contains("level --check", index.Sections[2].Text)
    Assert.Contains("WX-7", index.Sections[4].Text)

[<Fact>]
let ``body text is found with a highlighted snippet and its section anchor`` () =
    let results = search "DRIZZLE"
    Assert.Equal<string option list>([ Some "weather"; Some "fn:w" ], results.Hits |> List.map _.Anchor)
    Assert.Equal<string list>([ "drizzle" ], marked results.Hits.Head)
    Assert.Contains("Overcast; light drizzle after noon.", text results.Hits.Head)
    Assert.True(Search.isComplete results.Coverage)

[<Fact>]
let ``titles and headings outrank body text`` () =
    let results = search "survey"
    Assert.Equal(Search.Field.Title, results.Hits.Head.Field)
    Assert.Equal(Search.Field.Heading, results.Hits[1].Field)
    let heading = search "instruments"
    Assert.Equal(Some "instruments", heading.Hits.Head.Anchor)

[<Fact>]
let ``every term must occur in the same section and a quoted phrase must match exactly`` () =
    Assert.Equal(1, (search "theodolite levelled").Total)
    Assert.Equal(0, (search "theodolite drizzle").Total)
    Assert.Equal(1, (search "\"light drizzle\"").Total)
    Assert.Equal(0, (search "\"drizzle light\"").Total)

[<Fact>]
let ``an empty or blank query has no terms and no hits`` () =
    Assert.Empty((search "").Hits)
    Assert.Empty((search "   ").Terms)

[<Fact>]
let ``queries and results are bounded`` () =
    let long = String.replicate 500 "a "
    Assert.True((Search.termsOf long).Length <= Search.maxTerms)
    let many = parseDoc "many.md" (List.init 120 (fun i -> $"## Part {i}\n\nrepeated needle here\n") |> String.concat "\n")
    let publication, id = publicationOf many
    let results = Search.run publication (Map.ofList [ id, Search.index many ]) "needle"
    Assert.Equal(120, results.Total)
    Assert.Equal(Search.maxHits, results.Hits.Length)

[<Fact>]
let ``a long section yields a bounded snippet around the match`` () =
    let filler = String.replicate 400 "lorem ipsum "
    let document = parseDoc "long.md" $"# Long\n\n{filler}UNIQUEWORD {filler}\n"
    let publication, id = publicationOf document
    let hit = (Search.run publication (Map.ofList [ id, Search.index document ]) "uniqueword").Hits.Head
    Assert.Equal<string list>([ "UNIQUEWORD" ], marked hit)
    Assert.True((text hit).Length <= Search.snippetLength + 2)
    Assert.StartsWith("…", text hit)
    Assert.EndsWith("…", text hit)

[<Fact>]
let ``malicious text in a match is carried as text only`` () =
    let document = parseDoc "x.md" "# X\n\nbefore <script>alert(1)</script> needle after\n"
    let publication, id = publicationOf document
    let session = Search.run publication (Map.ofList [ id, Search.index document ]) "needle"
    Assert.Contains("<script>", text session.Hits.Head)

[<Fact>]
let ``a document that is not indexed makes coverage partial`` () =
    let publication, _ = publicationOf sample
    let results = Search.run publication Map.empty "drizzle"
    Assert.Empty results.Hits
    Assert.False(Search.isComplete results.Coverage)
    Assert.Equal(0, results.Coverage.Searched)

[<Fact>]
let ``the index follows the loaded documents and drops stale entries`` () =
    let publication, id = publicationOf sample
    let documents = publication.Occurrences |> List.map (fun o -> o.Entry.Id, o.State) |> Map.ofList
    let first = Search.synchronize documents Map.empty
    Assert.True(first.ContainsKey id)
    Assert.Same(first, Search.synchronize documents first)
    let changed = { sample with Identity = { sample.Identity with Revision = Revision.Commit(String.replicate 40 "b") } }
    let second = Search.synchronize (Map.ofList [ id, DocState.Loaded changed ]) first
    Assert.Equal(changed.Identity, second[id].Identity)
    Assert.Empty(Search.synchronize (Map.ofList [ id, DocState.Pending ]) first)

// ---------------------------------------------------------------------------
// Through the application loop

[<Fact>]
let ``search finds a term in a document the reader never opened`` () =
    let model, _ = openRoute (fixture ()) (configHash + "&view=search&q=tide%20marks")
    let html = rendered model
    Assert.Contains("data-tx-search-coverage=\"complete\"", html)
    Assert.Contains("<mark>tide</mark>", html)
    Assert.Contains("view=doc&amp;doc=findings&amp;at=observations", html)
    Assert.Contains("All 6 documents were searched.", html)

[<Fact>]
let ``excluded documents are never searched`` () =
    let model, _ = openRoute (fixture ()) (configHash + "&view=search&q=excluded")
    let html = rendered model
    Assert.Contains("No matches", html)
    Assert.DoesNotContain("Draft notes", html)

[<Fact>]
let ``results are labelled partial until every document is searched`` () =
    let gh = { fixture () with Failing = Set.ofList [ fixtureRoot + "/findings.md" ] }
    let model, _ = openRoute gh (configHash + "&view=search&q=gasket")
    let html = rendered model
    Assert.Contains("data-tx-search-coverage=\"partial\"", html)
    Assert.Contains("Partial results.", html)
    Assert.Contains("5 of 6 documents searched", html)
    Assert.Contains("1 could not be loaded", html)
    Assert.DoesNotContain("All 6 documents were searched.", html)

[<Fact>]
let ``partial results appear before every document has loaded`` () =
    let gh = fixture ()
    let model = State.initial location (Route.parse "#/") now
    let model, effects = Update.update now (Msg.Located(configHash + "&view=search&q=gasket")) model

    // Answer requests one at a time until the first document is indexed.
    let rec step (model: Model) (pending: Effect list) =
        let indexed = model.Session |> Option.map (fun s -> s.Index.Count) |> Option.defaultValue 0

        match indexed, pending |> List.tryPick (function Effect.Http (c, r, _) -> Some(c, r.Url) | _ -> None) with
        | n, _ when n > 0 -> model
        | _, None -> model
        | _, Some (correlation, url) ->
            let rest = pending |> List.filter (function Effect.Http (c, _, _) -> c <> correlation | _ -> true)
            let model, more = Update.update now (Msg.Answered(correlation, FakeGitHub.respond gh url)) model
            step model (rest @ more)

    let model = step model effects
    let session = model.Session.Value
    Assert.InRange(session.Index.Count, 1, 5)
    Assert.Contains("data-tx-search-coverage=\"partial\"", rendered model)
    Assert.Contains("<progress", rendered model)

[<Fact>]
let ``a source change invalidates the index`` () =
    let gh = fixture ()
    let model, _ = openRoute gh (configHash + "&view=search&q=zyzzyva")
    Assert.Contains("No matches", rendered model)
    let gh = FakeGitHub.change [ fixtureRoot + "/findings.md", Some "# Findings\n\nA zyzzyva was observed.\n" ] gh
    let model, _ = activate gh "refresh" "" model
    let html = rendered model
    Assert.Contains("<mark>zyzzyva</mark>", html)
    let old, _ = navigate gh (configHash + "&view=search&q=tide%20marks") model
    Assert.Contains("No matches", rendered old)

[<Fact>]
let ``submitting the search form navigates to a shareable search address`` () =
    let gh = fixture ()
    let model, _ = openRoute gh configHash
    let _, effects = Update.update now (Msg.Activated("search-submit", "", None, Map.ofList [ "q", "  valve  " ])) model
    Assert.Contains(effects, fun e -> match e with Effect.Navigate (false, url) -> url.Contains "view=search&q=valve" | _ -> false)

[<Fact>]
let ``the index is per session and discarded with it`` () =
    let gh = fixture ()
    let model, _ = openRoute gh configHash
    Assert.Equal(6, model.Session.Value.Index.Count)
    let harbor, _ = navigate gh (configHash.Replace("textus.report.yaml", "textus.report.harbor.yaml")) model
    Assert.NotEqual(model.Session.Value.Generation, harbor.Session.Value.Generation)
    Assert.All(harbor.Session.Value.Index.Values, fun entry -> Assert.Contains(harbor.Session.Value.Documents |> Map.toList, fun (_, state) -> match state with DocState.Loaded d -> d.Identity = entry.Identity | _ -> false))
