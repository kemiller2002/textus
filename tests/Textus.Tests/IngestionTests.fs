/// Ordinary Markdown that was not written for Textus (TXT-010, TXT-028,
/// TXT-047): research notes, a medical record, technical documentation,
/// construction notes with identical file names, a legal summary, a
/// historical transcription with a Unicode file name, legacy Markdown and a
/// long-form report. The corpus is complete, so it must also be printable.
module Textus.Tests.IngestionTests

open System.IO
open System.Text
open System.Text.RegularExpressions
open Xunit
open Textus.Core
open Textus.Core.Composition
open Textus.App
open Textus.App.State
open Textus.Tests.Support

let private github () = FakeGitHub.create (filesUnder ordinaryRoot)
let private opened = lazy (openRoute (github ()) ordinaryHash |> fst)

let private expectedIds =
    [ "monitoring-report"
      "construction-site-a-notes"
      "construction-site-b-notes"
      "reading-notes-2024"
      "visit-summary"
      "api-reference"
      "evidence-summary"
      "berlieferung-1887"
      "old-notes" ]

/// The words a reader must still be able to find: every run of five or more
/// letters or digits in the source, outside front matter, link destinations,
/// reference definitions and code-fence markers.
let private sourceWords (source: string) =
    let normalized = source.Replace("\r\n", "\n")

    let body =
        if normalized.StartsWith "---\n" then
            match normalized.IndexOf("\n---\n", 4) with
            | -1 -> normalized
            | close -> normalized.Substring(close + 5)
        else
            normalized

    body.Split '\n'
    |> Array.filter (fun line -> not (Regex.IsMatch(line, @"^\[(?!\^)[^\]]+\]:\s")) && not (line.TrimStart().StartsWith "```"))
    |> Array.map (fun line -> Regex.Replace(line, @"\]\([^)]*\)", "]"))
    |> Array.collect (fun line -> Regex.Matches(line, @"[\p{L}\p{N}]{5,}") |> Seq.map _.Value |> Array.ofSeq)
    |> Array.distinct

[<Fact>]
let ``every document of the ordinary corpus loads and the report is complete`` () =
    let model = opened.Value
    let publication = publication model
    let summary = Validation.summarize publication
    Assert.Equal<string list>(expectedIds, publication.Occurrences |> List.map _.Entry.Id)
    Assert.Equal(9, summary.Loaded)
    Assert.True(summary.Complete)
    Assert.Empty summary.Failed
    Assert.Empty summary.MissingDocuments
    Assert.Empty summary.MissingAssets
    // The legacy notes link to a file that was never in the repository. An
    // ordinary corpus has such links; the reader is told exactly where, and
    // the document itself still loads and prints.
    let broken = Assert.Single summary.BrokenReferences
    Assert.Equal(Some "old-notes", broken.Occurrence)
    Assert.Equal(Some 30, broken.Line)
    Assert.Contains("legacy/missing-file.md", broken.Message)
    Assert.Empty summary.ParseErrors
    Assert.True(summary.PrintReady)

[<Fact>]
let ``same-named files in different folders are distinct documents with their own addresses`` () =
    let gh = github ()
    let model = opened.Value
    let a, _ = navigate gh (ordinaryHash + "&view=doc&doc=construction-site-a-notes") model
    let b, _ = navigate gh (ordinaryHash + "&view=doc&doc=construction-site-b-notes") model
    Assert.Contains("stepped crack", rendered a)
    Assert.DoesNotContain("Corrosion staining", rendered a)
    Assert.Contains("Corrosion staining", rendered b)
    Assert.DoesNotContain("stepped crack", rendered b)

[<Fact>]
let ``no source word is lost in any document`` () =
    let gh = github ()
    let model = opened.Value

    for occurrence in (publication model).Occurrences do
        let page, _ = navigate gh ($"{ordinaryHash}&view=doc&doc={occurrence.Entry.Id}") model
        let html = (rendered page).ToLowerInvariant()
        let source = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(repoRoot, ordinaryRoot, occurrence.Entry.Path)))
        let lost = sourceWords source |> Array.filter (fun word -> not (html.Contains(word.ToLowerInvariant())))
        Assert.True(lost.Length = 0, sprintf "%s lost: %s" occurrence.Entry.Path (String.concat ", " lost))

[<Fact>]
let ``the combined view holds every document once, in order, with unique ids`` () =
    let model, _ = navigate (github ()) (ordinaryHash + "&view=combined") opened.Value
    let html = rendered model
    let positions = expectedIds |> List.map (fun id -> html.IndexOf($"id=\"{Ids.document id}\""))
    Assert.All(positions, fun p -> Assert.True(p > 0))
    Assert.Equal<int list>(List.sort positions, positions)
    let ids = Regex.Matches(html, " id=\"([^\"]+)\"") |> Seq.map (fun m -> m.Groups[1].Value) |> List.ofSeq
    let duplicates = ids |> List.countBy id |> List.filter (fun (_, n) -> n > 1) |> List.map fst
    Assert.True(duplicates.IsEmpty, sprintf "duplicate ids: %A" duplicates)

[<Fact>]
let ``cross-document links with spaces, parent folders and anchors resolve inside the report`` () =
    let publication = publication opened.Value
    let resolve from href = resolveLink publication from (Paths.resolve ordinaryRoot (ordinaryRoot + "/" + (tryOccurrence publication from).Value.Entry.Path) href)
    Assert.Equal(LinkResolution.Document("api-reference", Some "get-v1readings"), resolve "construction-site-b-notes" "../../technical/API%20Reference.md#get-v1readings")
    Assert.Equal(LinkResolution.Document("construction-site-a-notes", Some "observations"), resolve "reading-notes-2024" "../construction/site-a/notes.md#observations")
    Assert.Equal(LinkResolution.Document("construction-site-b-notes", Some "observations"), resolve "construction-site-a-notes" "../site-b/notes.md#observations")
    Assert.Equal(LinkResolution.Asset(ordinaryRoot + "/attachments/lab-results.pdf", AssetState.Present), resolve "visit-summary" "../attachments/lab-results.pdf")
    Assert.Equal(LinkResolution.Asset(ordinaryRoot + "/figures/crack gauge.png", AssetState.Present), resolve "construction-site-a-notes" "../../figures/crack%20gauge.png")

[<Fact>]
let ``unsupported syntax stays visible and is reported`` () =
    let gh = github ()
    let api, _ = navigate gh (ordinaryHash + "&view=doc&doc=api-reference") opened.Value
    let html = rendered api
    Assert.Contains("graph LR", html)
    Assert.Contains("Inline HTML from the wiki export", html)
    Assert.Contains("&lt;details&gt;", html)
    Assert.DoesNotContain("<details>", html.Substring(html.IndexOf "<main"))
    let legacy, _ = navigate gh (ordinaryHash + "&view=doc&doc=old-notes") opened.Value
    Assert.Contains("a comment that should not vanish silently", rendered legacy)
    Assert.NotEmpty (Validation.summarize (publication opened.Value)).Unsupported

[<Fact>]
let ``the complete report prints in full with nothing blocked`` () =
    let model, _ = navigate (github ()) (ordinaryHash + "&view=print&print=all") opened.Value
    let html = rendered model
    Assert.Contains("Ready to print: 9 document(s), all content loaded.", html)
    Assert.DoesNotContain("tx-print-view tx-print-blocked", html)
    Assert.DoesNotContain("INCOMPLETE OUTPUT", html)
    let positions = expectedIds |> List.map (fun id -> html.IndexOf($"data-tx-occurrence=\"{id}\""))
    Assert.All(positions, fun p -> Assert.True(p > 0))
    Assert.Equal<int list>(List.sort positions, positions)

[<Fact>]
let ``search covers the whole ordinary corpus`` () =
    let model, _ = navigate (github ()) (ordinaryHash + "&view=search&q=RH-07") opened.Value
    let html = rendered model
    Assert.Contains("All 9 documents were searched.", html)
    Assert.Contains("doc=api-reference", html)
    Assert.Contains("doc=construction-site-b-notes", html)
