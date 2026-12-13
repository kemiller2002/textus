module Textus.Tests.ConfigTests

open Xunit
open Textus.Core
open Textus.Core.ReportConfig
open Textus.Tests.Support

let private ok text =
    match fst (ReportConfig.parse text) with
    | Ok c -> c
    | Error d -> failwithf "configuration rejected: %A" d

[<Fact>]
let ``the fixture configuration is valid and ordered`` () =
    let config = ok (fixtureText "textus.report.yaml")
    Assert.Equal("hx-syn-0001", config.Id)
    Assert.Equal<string list>([ "summary"; "a-background"; "chronology"; "findings"; "supporting-evidence"; "10-conclusions" ], included config |> List.map _.Id)
    Assert.Equal("helix-note", config.Brand)

[<Fact>]
let ``excluded documents are not included`` () =
    let config = ok (fixtureText "textus.report.yaml")
    Assert.DoesNotContain(included config, fun e -> e.Path = "appendix-draft-notes.md")

[<Fact>]
let ``unsupported version is rejected`` () =
    Assert.True(Result.isError (fst (ReportConfig.parse "version: 2\nreport:\n  title: x\ndocuments: []\n")))

[<Fact>]
let ``immutable policy requires a commit SHA`` () =
    let text = (fixtureText "textus.report.yaml").Replace("policy: living", "policy: immutable")
    Assert.True(Result.isError (fst (ReportConfig.parse text)))
    let pinned = text.Replace("ref: main", "ref: " + String.replicate 40 "a")
    Assert.True(Result.isOk (fst (ReportConfig.parse pinned)))

[<Fact>]
let ``unknown keys warn instead of failing`` () =
    let result, diagnostics = ReportConfig.parse ((fixtureText "textus.report.yaml") + "\nsurprise: true\n")
    Assert.True(Result.isOk result)
    Assert.Contains(diagnostics, fun d -> d.Severity = Severity.Warning)

[<Fact>]
let ``visibility defaults to private`` () =
    let config = ok "version: 1\nreport:\n  title: T\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a.md\n"
    Assert.Equal(Visibility.Private, config.Visibility)

[<Fact>]
let ``unknown brand falls back to neutral with an error`` () =
    let brand, diagnostics = Brand.resolve "no-such-brand"
    Assert.Equal("textus", brand.Id)
    Assert.Contains(diagnostics, fun d -> d.Severity = Severity.Error)
