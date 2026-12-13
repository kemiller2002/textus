module Textus.Tests.CompositionTests

open Xunit
open Textus.Core
open Textus.Core.Composition
open Textus.Tests.Support

let private loadedModel () = fst (openRoute (FakeGitHub.create (fixtureFiles ())) configHash)

[<Fact>]
let ``all six selected documents load in configured order`` () =
    let p = publication (loadedModel ())
    Assert.Equal(6, p.Occurrences.Length)
    Assert.All(p.Occurrences, fun o -> Assert.True(match o.State with DocState.Loaded _ -> true | _ -> false))
    Assert.Equal("summary", p.Occurrences.Head.Entry.Id)
    Assert.Equal<int list>([ 1..6 ], p.Occurrences |> List.map _.Ordinal)

[<Fact>]
let ``cross-document links resolve to report documents`` () =
    let p = publication (loadedModel ())
    let target = Paths.resolve fixtureRoot (fixtureRoot + "/summary.md") "chronology.md#april-2026"
    Assert.Equal(LinkResolution.Document("chronology", Some "april-2026"), resolveLink p "summary" target)

[<Fact>]
let ``a missing heading anchor is unresolved, not silently accepted`` () =
    let p = publication (loadedModel ())
    Assert.True(match resolveLink p "findings" (Target.Fragment "drainage") with LinkResolution.Unresolved _ -> true | _ -> false)

[<Fact>]
let ``validation reports what the fixture is missing and blocks formal print`` () =
    let s = Validation.summarize (publication (loadedModel ()))
    Assert.Equal(6, s.Loaded)
    Assert.True s.Complete
    Assert.NotEmpty s.BrokenReferences
    Assert.NotEmpty s.Unsupported
    Assert.NotEmpty s.MissingAssets // photograph P-02 is referenced inline and missing
    Assert.False s.PrintReady

[<Fact>]
let ``combined view namespaces every id uniquely`` () =
    let gh = FakeGitHub.create (fixtureFiles ())
    let model, _ = openRoute gh (configHash + "&view=combined")
    let html = rendered model
    let ids = System.Text.RegularExpressions.Regex.Matches(html, " id=\"([^\"]+)\"") |> Seq.map (fun m -> m.Groups[1].Value) |> List.ofSeq
    Assert.NotEmpty ids
    Assert.Equal(ids.Length, (List.distinct ids).Length)
    for o in (publication model).Occurrences do
        Assert.Contains($"id=\"{Ids.document o.Entry.Id}\"", html)

[<Fact>]
let ``snapshot manifest records revisions, blobs and versions`` () =
    let p = publication (loadedModel ())
    let json = Snapshot.manifest Textus.App.State.versions now p (Validation.summarize p)
    Assert.Contains("textus.snapshot/v1", json)
    Assert.Contains("markdig-1.6.0", json)
    Assert.Contains("\"notImmutable\"", json)
