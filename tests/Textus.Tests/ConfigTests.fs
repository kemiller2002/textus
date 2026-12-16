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
let ``report.theme is a relative path to a css file and nothing else`` () =
    let parse (theme: string) = ReportConfig.parse $"version: 1\nreport:\n  title: x\n  theme: \"{theme}\"\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a.md\n"

    for accepted in [ "branding/variables.css"; "../shared/brand.css"; "house style.css" ] do
        match parse accepted with
        | Ok config, diagnostics ->
            Assert.Equal(Some accepted, config.Theme)
            Assert.DoesNotContain(diagnostics, fun d -> d.Code = "config-theme")
        | Error diagnostics, _ -> failwithf "'%s' should be accepted: %A" accepted diagnostics

    for refused in [ "https://example.invalid/x.css"; "//example.invalid/x.css?y"; "branding/variables.scss"; "x.css#frag"; "//example.invalid/x.css"; "/branding/variables.css"; "C:\\\\brand.css"; "javascript:alert(1).css" ] do
        match parse refused with
        | Ok config, diagnostics ->
            Assert.True config.Theme.IsNone
            Assert.Contains(diagnostics, fun d -> d.Code = "config-theme")
        | Error diagnostics, _ -> failwithf "'%s' should be ignored with a warning, not fail the file: %A" refused diagnostics

    // A project file's styling reference survives being written out again.
    match parse "branding/variables.css" with
    | Ok config, _ -> Assert.Contains("theme: ", ReportConfig.toYaml config)
    | Error diagnostics, _ -> failwithf "%A" diagnostics

[<Fact>]
let ``report.logo is a relative path to a raster image, and print.footer is a short line`` () =
    let parse (logo: string) (footer: string) =
        ReportConfig.parse $"version: 1\nreport:\n  title: x\n  logo: \"{logo}\"\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a.md\nprint:\n  footer: \"{footer}\"\n"

    for accepted in [ "branding/logo.png"; "../shared/Logo.JPG"; "client logo.webp" ] do
        match parse accepted "Confidential" with
        | Ok config, diagnostics ->
            Assert.Equal(Some accepted, config.Logo)
            Assert.Equal(Some "Confidential", config.Print.Footer)
            Assert.False config.Print.FooterOnCover
            Assert.DoesNotContain(diagnostics, fun d -> d.Code = "config-logo" || d.Code = "config-print-footer")
            Assert.Contains("logo: ", ReportConfig.toYaml config)
            Assert.Contains("footer: ", ReportConfig.toYaml config)
        | Error diagnostics, _ -> failwithf "'%s' should be accepted: %A" accepted diagnostics

    // SVG can carry script, so it is not accepted as a logo; nor is anything outside the repository.
    for refused in [ "branding/logo.svg"; "https://example.invalid/logo.png"; "//example.invalid/logo.png"; "/branding/logo.png"; "logo.png?x=1"; "data:image/png;base64,AAAA.png" ] do
        match parse refused "Confidential" with
        | Ok config, diagnostics ->
            Assert.True config.Logo.IsNone
            Assert.Contains(diagnostics, fun d -> d.Code = "config-logo")
        | Error diagnostics, _ -> failwithf "'%s' should be ignored with a warning: %A" refused diagnostics

    match parse "branding/logo.png" (String.replicate 201 "x") with
    | Ok config, diagnostics ->
        Assert.True config.Print.Footer.IsNone
        Assert.Contains(diagnostics, fun d -> d.Code = "config-print-footer")
    | Error diagnostics, _ -> failwithf "%A" diagnostics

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

[<Fact>]
let ``documents sharing a file name get stable path-qualified ids`` () =
    let head = "version: 1\nreport:\n  title: T\n  visibility: public\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n"
    let forward = ok (head + "  - path: site-a/notes.md\n  - path: site-b/notes.md\n  - path: summary.md\n")
    let reversed = ok (head + "  - path: summary.md\n  - path: site-b/notes.md\n  - path: site-a/notes.md\n")
    Assert.Equal<string list>([ "site-a-notes"; "site-b-notes"; "summary" ], forward.Documents |> List.map _.Id)
    // Reordering the list does not change any document's identifier (TXT-050, TXT-053).
    Assert.Equal<string list>([ "summary"; "site-b-notes"; "site-a-notes" ], reversed.Documents |> List.map _.Id)

[<Fact>]
let ``an explicit id is kept when file names collide`` () =
    let config =
        ok "version: 1\nreport:\n  title: T\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a/notes.md\n    id: first\n  - path: b/notes.md\n"

    Assert.Equal<string list>([ "first"; "notes" ], config.Documents |> List.map _.Id)

[<Fact>]
let ``interactive selection of same-named files gives distinct stable ids`` () =
    let source = { Owner = "o"; Repository = "r"; Ref = "main"; Root = "" }
    let config = adhoc source "T" [ "2024/Report.md"; "2025/Report.md"; "Ünïcode notes/Report.md" ] "textus"
    Assert.Equal<string list>([ "2024-report"; "2025-report"; "n-code-notes-report" ], config.Documents |> List.map _.Id)
    Assert.Equal(3, config.Documents |> List.map _.Id |> List.distinct |> List.length)

[<Fact>]
let ``the same path listed twice is still reported as an accidental duplicate`` () =
    let _, diagnostics = ReportConfig.parse "version: 1\nreport:\n  title: T\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a.md\n  - path: a.md\n"
    Assert.Contains(diagnostics, fun d -> d.Code = "config-duplicate-document")

[<Fact>]
let ``asset roots are read, normalized and validated`` () =
    let config = ok (fixtureText "textus.report.yaml")
    Assert.Equal<string list>([ "assets"; "exhibits" ], config.AssetRoots)
    let escaping, diagnostics = ReportConfig.parse ((fixtureText "textus.report.yaml").Replace("  - exhibits\n", "  - ../outside\n"))
    Assert.True(Result.isError escaping)
    Assert.Contains(diagnostics, fun d -> d.Code = "config-path")

// ---------------------------------------------------------------------------
// Keeping a report: the configuration written out reads back unchanged.

[<Theory>]
[<InlineData("examples/helix-note-synthetic/textus.report.yaml")>]
[<InlineData("examples/helix-note-synthetic/textus.report.harbor.yaml")>]
[<InlineData("examples/ordinary-markdown-synthetic/textus.report.yaml")>]
let ``a configuration written as YAML reads back to the same report`` (path: string) =
    let original = ok (System.IO.File.ReadAllText(System.IO.Path.Combine(repoRoot, path)))
    let written = toYaml original
    let reread, diagnostics = ReportConfig.parse written
    Assert.Empty diagnostics
    Assert.Equal(Ok original, reread)

[<Fact>]
let ``a report assembled interactively survives being written and read, whatever its titles contain`` () =
    let source = { Owner = "o"; Repository = "r"; Ref = "main"; Root = "" }
    let title = "Lot 14: \"damp\" #1 - yes: no\\maybe\tend"
    let original = adhoc source title [ "a/notes.md"; "b/notes.md"; "Überlieferung – 1887.md"; "true.md"; "2024.md" ] "example-harbor"
    let written = toYaml original
    Assert.DoesNotContain("token", written.ToLowerInvariant())
    let reread, diagnostics = ReportConfig.parse written
    Assert.Empty diagnostics
    Assert.Equal(Ok original, reread)

[<Fact>]
let ``excluded and optional entries keep their flags when written`` () =
    let original =
        ok "version: 1\nreport:\n  title: T\n  visibility: private\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a.md\n  - path: b.md\n    include: false\n  - path: c.md\n    required: false\nassets:\n  - path: x.png\n    required: false\nprint:\n  incomplete: allow-labelled\n  pageSize: a4\n"
    Assert.Equal(Ok original, fst (ReportConfig.parse (toYaml original)))

[<Fact>]
let ``print.columns is one unless the project file asks for two`` () =
    let yaml columns = "version: 1\nreport:\n  title: x\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a.md\nprint:\n" + columns

    match ReportConfig.parse (yaml ""), ReportConfig.parse (yaml "  columns: 2\n"), ReportConfig.parse (yaml "  columns: 3\n") with
    | (Ok one, _), (Ok two, diagnostics), (_, three) ->
        Assert.Equal(1, one.Print.Columns)
        Assert.Equal(2, two.Print.Columns)
        Assert.DoesNotContain(diagnostics, fun d -> d.Code.StartsWith "config-unknown")
        Assert.Contains("columns: 2", ReportConfig.toYaml two)
        Assert.DoesNotContain("columns:", ReportConfig.toYaml one)
        Assert.Contains(three, fun d -> d.Code = "config-choice")
    | other -> failwithf "%A" other

[<Fact>]
let ``print.footerOnCover is off unless the project file asks`` () =
    let yaml = "version: 1\nreport:\n  title: x\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\ndocuments:\n  - path: a.md\nprint:\n  footer: Confidential\n  footerOnCover: true\n"

    match ReportConfig.parse yaml with
    | Ok config, diagnostics ->
        Assert.True config.Print.FooterOnCover
        Assert.DoesNotContain(diagnostics, fun d -> d.Code.StartsWith "config-unknown")
        Assert.Contains("footerOnCover: true", ReportConfig.toYaml config)
    | Error diagnostics, _ -> failwithf "%A" diagnostics

[<Fact>]
let ``index takes the place of the documents list`` () =
    let yaml (index: string) = $"version: 1\nreport:\n  title: x\nsource:\n  provider: github\n  owner: o\n  repository: r\n  ref: main\nindex: \"{index}\"\n"

    match ReportConfig.parse (yaml "INDEX.md") with
    | Ok config, diagnostics ->
        Assert.Equal(Some "INDEX.md", config.Index)
        Assert.Empty config.Documents
        Assert.DoesNotContain(diagnostics, fun d -> d.Code = "config-documents" || d.Code = "config-index")
    | Error diagnostics, _ -> failwithf "%A" diagnostics

    for refused in [ "https://example.invalid/INDEX.md"; "/INDEX.md"; "index.txt" ] do
        match ReportConfig.parse (yaml refused) with
        | Error diagnostics, _ -> Assert.Contains(diagnostics, fun d -> d.Code = "config-documents")
        | Ok _, _ -> failwithf "'%s' should not be accepted as an index" refused
