/// Runtime directory publishing (TXT-068 to TXT-073, TXT-076, TXT-079,
/// TXT-080): a directory of ordinary Markdown is a report, with no
/// configuration file, and it follows the directory as files come and go.
module Textus.Tests.DiscoveryTests

open System.Text
open Xunit
open Textus.Core
open Textus.Core.Provider
open Textus.App
open Textus.App.State
open Textus.Tests.Support

let private listing (paths: string list) : TreeListing =
    { Entries = paths |> List.map (fun p -> ({ Path = p; BlobSha = "0"; Size = 1L }: TreeEntry)); Truncated = false }

let private source: ReportConfig.GitHubSource = { Owner = "o"; Repository = "content"; Ref = "main"; Root = "reports/case" }

// ---------------------------------------------------------------------------
// Pure discovery

[<Fact>]
let ``numbered files are ordered as numbers, not as text`` () =
    let found = Discovery.discover Discovery.Depth.Recursive [ "10-end.md"; "2-middle.md"; "01-start.md"; "2a-aside.md" ]
    Assert.Equal<string list>([ "01-start.md"; "2-middle.md"; "2a-aside.md"; "10-end.md" ], found.Included)

[<Fact>]
let ``a README or index opens its directory, and files and folders interleave by name`` () =
    let found =
        Discovery.discover
            Discovery.Depth.Recursive
            [ "02-findings/b.md"; "zeta.md"; "02-findings/README.md"; "01-summary.md"; "README.md"; "02-findings/a.md"; "10-appendix/index.md"; "03-close.md" ]

    Assert.Equal<string list>(
        [ "README.md"; "01-summary.md"; "02-findings/README.md"; "02-findings/a.md"; "02-findings/b.md"; "03-close.md"; "10-appendix/index.md"; "zeta.md" ],
        found.Included
    )

[<Fact>]
let ``ordering is total and does not depend on the order files were listed in`` () =
    let paths = [ "b.md"; "B.md"; "a/10.md"; "a/9.md"; "A.md"; "a.md"; "a/README.md" ]
    let once = (Discovery.discover Discovery.Depth.Recursive paths).Included
    let again = (Discovery.discover Discovery.Depth.Recursive (List.rev paths)).Included
    Assert.Equal<string list>(once, again)
    Assert.Equal(paths.Length, once.Length)

[<Fact>]
let ``Markdown is recognised whatever the case of its extension, and other files are assets, not chapters`` () =
    let found = Discovery.discover Discovery.Depth.Recursive [ "a.MD"; "b.Markdown"; "c.md"; "figure.png"; "sheet.pdf"; "notes.txt"; "textus.report.yaml" ]
    Assert.Equal<string list>([ "a.MD"; "b.Markdown"; "c.md" ], found.Included)
    Assert.Empty found.Excluded

[<Fact>]
let ``hidden paths, tooling directories and agent or contributor files are left out, with reasons`` () =
    let found =
        Discovery.discover
            Discovery.Depth.Recursive
            [ "report.md"; ".github/PULL_REQUEST_TEMPLATE.md"; ".drafts/idea.md"; "AGENTS.md"; "docs/CLAUDE.md"; "node_modules/pkg/README.md"; "CONTRIBUTING.md"; "agents-of-change.md" ]

    Assert.Equal<string list>([ "agents-of-change.md"; "report.md" ], found.Included)
    Assert.Equal(6, found.Excluded.Length)
    Assert.All(found.Excluded, fun e -> Assert.False(System.String.IsNullOrWhiteSpace e.Reason))
    Assert.Contains(found.Excluded, fun e -> e.Path = "AGENTS.md" && e.Reason.Contains "agent")
    Assert.Contains(found.Excluded, fun e -> e.Path = ".drafts/idea.md" && e.Reason.Contains "hidden")

[<Fact>]
let ``the top-level option leaves subdirectories out and says so`` () =
    let found = Discovery.discover Discovery.Depth.TopLevel [ "a.md"; "sub/b.md" ]
    Assert.Equal<string list>([ "a.md" ], found.Included)
    Assert.Contains("top level", (Assert.Single found.Excluded).Reason)

[<Fact>]
let ``identities come from the full path, so adding or removing a file never renames another`` () =
    let ids paths =
        match fst (Discovery.configure source None "textus" Discovery.Depth.Recursive (listing paths)) with
        | Ok config -> config.Documents |> List.map (fun d -> d.Path, d.Id)
        | Error d -> failwithf "%A" d

    let all = ids [ "site-a/notes.md"; "site-b/notes.md"; "notes.md"; "Überblick – 2024.md" ]
    Assert.Contains(("site-a/notes.md", "site-a-notes"), all)
    Assert.Contains(("site-b/notes.md", "site-b-notes"), all)
    Assert.Contains(("notes.md", "notes"), all)
    Assert.Equal(all.Length, all |> List.map snd |> List.distinct |> List.length)
    let fewer = ids [ "site-b/notes.md"; "notes.md" ]
    Assert.All(fewer, fun pair -> Assert.Contains(pair, all))

[<Fact>]
let ``a directory report is titled by its directory, says that it was generated, and holds no credential`` () =
    let outcome, diagnostics = Discovery.configure source None "example-harbor" Discovery.Depth.Recursive (listing [ "a.md"; "AGENTS.md" ])

    match outcome with
    | Ok config ->
        Assert.Equal("case", config.Title)
        Assert.Equal("example-harbor", config.Brand)
        Assert.Contains("No report configuration file was used", config.Description.Value)
        Assert.Contains("The title is the directory name", config.Description.Value)
        Assert.Equal(ReportConfig.RevisionPolicy.Living, config.Refresh.Policy)
        Assert.Contains(diagnostics, fun d -> d.Code = "discovery-excluded" && d.Message.Contains "AGENTS.md")
        // What was derived reads back as an ordinary configuration.
        Assert.Equal(Ok config, fst (ReportConfig.parse (ReportConfig.toYaml config)))
    | Error d -> failwithf "%A" d

[<Fact>]
let ``the repository root is a directory, and a given title replaces the generated one`` () =
    match fst (Discovery.configure { source with Root = "" } (Some "Case 7") "textus" Discovery.Depth.Recursive (listing [ "a.md" ])) with
    | Ok config ->
        Assert.Equal("Case 7", config.Title)
        Assert.DoesNotContain("The title is the directory name", config.Description.Value)
    | Error d -> failwithf "%A" d

    match fst (Discovery.configure { source with Root = "" } None "textus" Discovery.Depth.Recursive (listing [ "a.md" ])) with
    | Ok config -> Assert.Equal("content", config.Title)
    | Error d -> failwithf "%A" d

[<Fact>]
let ``an empty directory and a truncated listing are reported, never passed off as a complete report`` () =
    let empty, _ = Discovery.configure source None "textus" Discovery.Depth.Recursive (listing [ "figure.png"; ".hidden/a.md" ])
    Assert.True(Result.isError empty)
    let _, diagnostics = Discovery.configure source None "textus" Discovery.Depth.Recursive { listing [ "a.md" ] with Truncated = true }
    Assert.Contains(diagnostics, fun d -> d.Code = "discovery-truncated" && d.Severity = Severity.Warning)

// ---------------------------------------------------------------------------
// The whole engine, against a repository that has no configuration for the directory

let private directoryHash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic&brand=example-harbor"

/// The ordinary corpus without its configuration file: a plain directory.
let private plainFiles () = filesUnder ordinaryRoot |> Map.filter (fun path _ -> not (path.EndsWith ".yaml"))
let private github () = FakeGitHub.create (plainFiles ())

let private expectedIds =
    [ "construction-site-a-notes"
      "construction-site-b-notes"
      "history-berlieferung-1887"
      "legacy-old-notes"
      "legal-evidence-summary"
      "long-form-monitoring-report"
      "medical-visit-summary"
      "research-reading-notes-2024"
      "technical-api-reference" ]

[<Fact>]
let ``a directory with no configuration file opens as a complete report`` () =
    let gh = github ()
    let model, effects = openRoute gh directoryHash
    let publication = publication model
    Assert.Equal<string list>(expectedIds, publication.Occurrences |> List.map _.Entry.Id)
    let summary = Validation.summarize publication
    Assert.Equal(9, summary.Loaded)
    Assert.Empty summary.Failed
    let cover = rendered model
    Assert.Contains("ordinary-markdown-synthetic", cover)
    Assert.Contains("No report configuration file was used", cover)
    Assert.Contains("Example Harbor", cover)
    // No configuration file was requested, and nothing was written.
    Assert.DoesNotContain(effects, function Effect.Http (_, r, _) -> r.Url.EndsWith ".yaml" | _ -> false)

// A directory that has a project file (textus.report.yaml) directly in it:
// the file names the documents and their order (TXT-125).

[<Fact>]
let ``a directory with a project file opens in the order the file gives`` () =
    let gh = FakeGitHub.create (filesUnder ordinaryRoot)
    let model, effects = openRoute gh directoryHash
    let publication = publication model

    let expected =
        [ "long-form/monitoring-report.md"
          "construction/site-a/notes.md"
          "construction/site-b/notes.md"
          "research/Reading notes 2024.md"
          "medical/visit-summary.md"
          "technical/API Reference.md"
          "legal/evidence-summary.md"
          "history/Überlieferung – 1887.md"
          "legacy/OLD-NOTES.markdown" ]

    Assert.Equal<string list>(expected, publication.Occurrences |> List.map _.Entry.Path)
    Assert.Equal(9, (Validation.summarize publication).Loaded)
    let cover = rendered model
    Assert.Contains("Damp Investigation, Lot 14", cover)
    Assert.DoesNotContain("No report configuration file was used", cover)
    // The brand in the address still applies.
    Assert.Contains("Example Harbor", cover)
    Assert.Contains(effects, function Effect.Http (_, r, _) -> r.Url.EndsWith "textus.report.yaml" | _ -> false)

[<Fact>]
let ``a Markdown file the project file does not list is left out and named in report status`` () =
    let files = filesUnder ordinaryRoot |> Map.add (ordinaryRoot + "/drafts/not-listed.md") (Encoding.UTF8.GetBytes "# Not listed\n\nUNLISTED-BODY-TEXT\n")
    let gh = FakeGitHub.create files
    let model, _ = openRoute gh directoryHash
    Assert.Equal(9, (publication model).Occurrences.Length)
    let combined, _ = navigate gh (directoryHash + "&view=combined") model
    Assert.DoesNotContain("UNLISTED-BODY-TEXT", rendered combined)
    let status, _ = navigate gh (directoryHash + "&view=status") model
    Assert.Contains("drafts/not-listed.md", rendered status)
    Assert.Contains("it is not listed in textus.report.yaml", rendered status)

[<Fact>]
let ``a project file cannot move the report away from the address that was opened`` () =
    let text =
        (Encoding.UTF8.GetString (filesUnder ordinaryRoot).[ordinaryRoot + "/textus.report.yaml"])
            .Replace("owner: kemiller2002", "owner: someone-else")
            .Replace("root: examples/ordinary-markdown-synthetic", "root: elsewhere")

    let opened = Route.Source.GitHubDirectory("kemiller2002", "textus", "main", ordinaryRoot, "textus", Some "Title from the address", true)

    match Update.pinToDirectory opened (ReportConfig.parse text) with
    | Ok config, _ ->
        Assert.Equal(ReportConfig.SourceConfig.GitHub { Owner = "kemiller2002"; Repository = "textus"; Ref = "main"; Root = ordinaryRoot }, config.Source)
        Assert.Equal("Title from the address", config.Title)
        // No brand was given in the address, so the file's brand stands.
        Assert.Equal("example-harbor", config.Brand)
    | Error diagnostics, _ -> failwithf "the project file did not parse: %A" diagnostics

// Print is the report alone unless the project file asks for source details (TXT-128).

[<Fact>]
let ``print leaves out source files, the source register, the revision and versions by default`` () =
    let gh = FakeGitHub.create (filesUnder ordinaryRoot)
    let model, _ = openRoute gh directoryHash
    let printed, _ = navigate gh (directoryHash + "&view=print&print=all") model
    let html = rendered printed
    Assert.Contains("ef-print-document", html)
    Assert.Contains("Damp Investigation, Lot 14", html)

    for absent in [ "Source register"; "Source revision"; "tx-source-line"; "tx-print-versions"; "Source: long-form/monitoring-report.md"; "Document 1 of 9"; "tx-print-kicker" ] do
        Assert.DoesNotContain(absent, html)

[<Fact>]
let ``print carries the source details when the project file asks for them`` () =
    let project = ordinaryRoot + "/textus.report.yaml"
    let files = filesUnder ordinaryRoot
    let text = (Encoding.UTF8.GetString files.[project]).Replace("print:\n", "print:\n  preserveSourceReferences: true\n")
    Assert.Contains("preserveSourceReferences: true", text)
    let gh = FakeGitHub.create (files.Add(project, Encoding.UTF8.GetBytes text))
    let model, _ = openRoute gh directoryHash
    let printed, _ = navigate gh (directoryHash + "&view=print&print=all") model
    let html = rendered printed

    for present in [ "Source register"; "Source revision"; "Source: long-form/monitoring-report.md"; "tx-print-versions" ] do
        Assert.Contains(present, html)

    // The document counter is a screen aid and is never printed.
    Assert.DoesNotContain("Document 1 of 9", html)

// White-label output (TXT-129): a report shows its own logo and footer line,
// and the application's name is not part of the report.

/// The example directory with its project file rewritten.
let private withProject (rewrite: string -> string) =
    let project = ordinaryRoot + "/textus.report.yaml"
    let files = filesUnder ordinaryRoot
    FakeGitHub.create (files.Add(project, Encoding.UTF8.GetBytes(rewrite (Encoding.UTF8.GetString files.[project]))))

let private neutralHash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic&brand=textus"

let private printed (gh: FakeGitHub) (hash: string) =
    let model, _ = openRoute gh hash
    let print, _ = navigate gh (hash + "&view=print&print=all") model
    rendered print

/// The printed document alone, without the application's own toolbar.
let private printedDocument (html: string) =
    let start = html.IndexOf "<ef-print-document"
    Assert.True(start >= 0, "no printed document was rendered")
    html.Substring(start, html.IndexOf("</ef-print-document>") - start)

[<Fact>]
let ``a report with no brand prints without the application's name`` () =
    let gh = withProject (fun text -> text.Replace("  brand: example-harbor\n", ""))
    let document = printedDocument (printed gh neutralHash)
    Assert.Contains("Damp Investigation, Lot 14", document)
    Assert.DoesNotContain("Textus", document)
    Assert.DoesNotContain("ef-print-footer", document)
    // Who the report is from is what its project file says.
    Assert.Contains("Example Surveying Co-operative (fictional)", document)

    // The same holds for the report on screen: the name stays in the application header only.
    let model, _ = openRoute gh neutralHash
    let cover = rendered model
    Assert.DoesNotContain("Presented by Textus", cover)
    Assert.DoesNotContain("Published with Textus", cover)
    Assert.DoesNotContain("tx-cover__kicker\">Textus", cover)

[<Fact>]
let ``a project file gives the printed cover its own logo and footer line`` () =
    let gh =
        withProject (fun text ->
            text
                .Replace("  brand: example-harbor\n", "  brand: example-harbor\n  logo: figures/site-plan.png\n")
                .Replace("print:\n", "print:\n  footer: Prepared for the client. Confidential.\n"))

    let html = printed gh directoryHash
    let document = printedDocument html
    Assert.Contains("tx-print-cover__logo", document)
    Assert.Contains("/examples/ordinary-markdown-synthetic/figures/site-plan.png", document)
    Assert.Contains("raw.githubusercontent.com/kemiller2002/textus/", document)
    // The footer line is handed over for the foot of the pages after the
    // cover; the cover itself does not carry it unless asked (TXT-130).
    Assert.Contains("data-tx-print-footer=\"Prepared for the client. Confidential.\"", html)
    Assert.DoesNotContain("Prepared for the client. Confidential.", document)
    Assert.DoesNotContain("ef-print-footer", document)
    // The report's own logo takes the place of the brand's name and footer.
    Assert.DoesNotContain("Example Harbor", document)
    Assert.DoesNotContain("Textus", document)

[<Fact>]
let ``the footer line is on the cover only when the project file asks`` () =
    let asked =
        withProject (fun text -> text.Replace("print:\n", "print:\n  footer: Prepared for the client.\n  footerOnCover: true\n"))

    let document = printedDocument (printed asked neutralHash)
    Assert.Contains("ef-print-footer", document)
    Assert.Contains("Prepared for the client.", document)

    // A named brand's own footer line follows the same rule.
    let branded = printed (withProject id) directoryHash
    Assert.DoesNotContain("ef-print-footer", printedDocument branded)
    Assert.Contains("data-tx-print-footer=", branded)

    // A report with no footer line hands none over.
    let plain = printed (withProject (fun text -> text.Replace("  brand: example-harbor\n", ""))) neutralHash
    Assert.DoesNotContain("data-tx-print-footer", plain)

[<Fact>]
let ``a logo path that leaves the repository gives no logo`` () =
    let gh = withProject (fun text -> text.Replace("  brand: example-harbor\n", "  logo: ../../../outside.png\n"))
    let document = printedDocument (printed gh neutralHash)
    Assert.DoesNotContain("tx-print-cover__logo", document)
    Assert.DoesNotContain("outside.png", document)

// A project file may name a styling file of the report's own (TXT-127).

/// The example directory with `theme:` added to its project file, and the
/// given files added to the repository.
let private styled (theme: string) (extra: (string * string) list) =
    let project = ordinaryRoot + "/textus.report.yaml"
    let files = filesUnder ordinaryRoot
    let text = (Encoding.UTF8.GetString files.[project]).Replace("  brand: example-harbor\n", $"  brand: example-harbor\n  theme: {theme}\n")
    Assert.Contains($"theme: {theme}", text)

    extra
    |> List.fold (fun (acc: Map<string, byte[]>) (path, body: string) -> acc.Add(path, Encoding.UTF8.GetBytes body)) (files.Add(project, Encoding.UTF8.GetBytes text))
    |> FakeGitHub.create

let private ownStyling = ":root { --forma-layout-measure: 30rem; --forma-color-text-heading: #004400; }\n@media print { :root { --ef-print-page-size: A4; } }\n"

[<Fact>]
let ``a project file names the report's own styling file and it is applied`` () =
    let key = ordinaryRoot + "/branding/variables.css"
    let gh = styled "branding/variables.css" [ key, ownStyling ]
    let model, effects = openRoute gh directoryHash

    match model.Theme with
    | Some { Applied = Some applied; Status = ThemeStatus.Current } -> Assert.Equal(3, applied.Declarations.Length)
    | other -> failwithf "the report's own styling was not applied: %A" other

    Assert.Equal(Some key, model.Theme |> Option.map _.Key)
    Assert.Contains($"data-tx-theme-key=\"{key}\"", rendered model)
    // It was read from the report's repository, not the approved theme source.
    Assert.Contains(effects, function Effect.Http (_, r, _) -> r.Url.EndsWith "/branding/variables.css" && r.Url.Contains "/kemiller2002/textus/" | _ -> false)
    Assert.DoesNotContain(effects, function Effect.Http (_, r, _) -> r.Url.Contains "/themes/" | _ -> false)
    let status, _ = navigate gh (directoryHash + "&view=status") model
    Assert.Contains($"Styling file: {key}", rendered status)

[<Fact>]
let ``the styling file may sit above the report directory`` () =
    let gh = styled "../shared/brand.css" [ "examples/shared/brand.css", ownStyling ]
    let model, _ = openRoute gh directoryHash
    Assert.Equal(Some "examples/shared/brand.css", model.Theme |> Option.map _.Key)
    Assert.True(model.Theme |> Option.bind _.Applied |> Option.isSome)

[<Fact>]
let ``a styling file that is not only variable definitions is refused whole`` () =
    let key = ordinaryRoot + "/branding/variables.css"
    let gh = styled "branding/variables.css" [ key, ":root { --forma-layout-measure: 30rem; }\nbody { display: none }\n@import url(https://example.invalid/x.css);\n" ]
    let model, _ = openRoute gh directoryHash

    match model.Theme with
    | Some { Applied = None; Status = ThemeStatus.Invalid problems } -> Assert.Contains(problems, fun d -> d.Code = "theme-structure")
    | other -> failwithf "the styling file should have been refused: %A" other

    Assert.DoesNotContain("data-tx-theme=", rendered model)
    // The report itself is unaffected.
    Assert.Equal(9, (Validation.summarize (publication model)).Loaded)
    let status, _ = navigate gh (directoryHash + "&view=status") model
    Assert.Contains("data-tx-styling-status=\"invalid\"", rendered status)

[<Fact>]
let ``a styling path that leaves the repository is refused without a request`` () =
    let gh = styled "../../../outside.css" []
    let model, effects = openRoute gh directoryHash

    match model.Theme with
    | Some { Applied = None; Status = ThemeStatus.Invalid problems } -> Assert.Contains(problems, fun d -> d.Code = "theme-path")
    | other -> failwithf "the styling path should have been refused: %A" other

    Assert.DoesNotContain(effects, function Effect.Http (_, r, _) -> r.Url.EndsWith ".css" | _ -> false)

[<Fact>]
let ``a styling file that is missing leaves the built-in styling and says so`` () =
    let gh = styled "branding/variables.css" []
    let model, _ = openRoute gh directoryHash

    match model.Theme with
    | Some { Applied = None; Status = ThemeStatus.Unavailable _ } -> ()
    | other -> failwithf "a missing styling file should be reported as unavailable: %A" other

    Assert.Equal(9, (Validation.summarize (publication model)).Loaded)

[<Fact>]
let ``an approved theme named in the address is used instead of the project's styling file`` () =
    let key = ordinaryRoot + "/branding/variables.css"
    let themes = filesUnder "themes" |> Map.toList |> List.map (fun (path, bytes) -> path, Encoding.UTF8.GetString bytes)
    let gh = styled "branding/variables.css" ((key, ownStyling) :: themes)
    let model, effects = openRoute gh (directoryHash + "%40clinic-warm")
    Assert.Equal(Some "clinic-warm", model.Theme |> Option.map _.Key)
    Assert.DoesNotContain(effects, function Effect.Http (_, r, _) -> r.Url.EndsWith "/branding/variables.css" | _ -> false)

[<Fact>]
let ``a project file deeper in the directory is not picked up`` () =
    let files =
        filesUnder ordinaryRoot
        |> Map.toList
        |> List.map (fun (path, bytes) -> (if path.EndsWith ".yaml" then ordinaryRoot + "/legal/textus.report.yaml" else path), bytes)
        |> Map.ofList

    let model, effects = openRoute (FakeGitHub.create files) directoryHash
    Assert.Contains("No report configuration file was used", rendered model)
    Assert.DoesNotContain(effects, function Effect.Http (_, r, _) -> r.Url.EndsWith ".yaml" | _ -> false)

[<Fact>]
let ``every discovered document opens alone, together, and prints`` () =
    let gh = github ()
    let model, _ = openRoute gh directoryHash
    let one, _ = navigate gh (directoryHash + "&view=doc&doc=construction-site-b-notes") model
    Assert.Contains("Corrosion staining", rendered one)
    Assert.DoesNotContain("stepped crack", rendered one)
    let combined, _ = navigate gh (directoryHash + "&view=combined") model
    Assert.Contains("stepped crack", rendered combined)
    Assert.Contains("Corrosion staining", rendered combined)
    let print, _ = navigate gh (directoryHash + "&view=print&print=all") model
    Assert.Contains("Ready to print: 9 document(s), all content loaded.", rendered print)
    let search, _ = navigate gh (directoryHash + "&view=search&q=RH-07") model
    Assert.Contains("All 9 documents were searched", rendered search)

[<Fact>]
let ``files added to or removed from the directory join or leave the report on refresh, at one revision`` () =
    let gh = github ()
    let model, _ = openRoute gh directoryHash
    let before = model.Session.Value.Sha

    let gh =
        gh
        |> FakeGitHub.change
            [ ordinaryRoot + "/construction/site-c/notes.md", Some "# Site C\n\nA chapter added after the report was first opened.\n"
              ordinaryRoot + "/legacy/OLD-NOTES.markdown", None ]

    let model, _ = activate gh "refresh" "" model
    Assert.NotEqual(before, model.Session.Value.Sha)
    let ids = (publication model).Occurrences |> List.map _.Entry.Id
    Assert.Contains("construction-site-c-notes", ids)
    Assert.DoesNotContain("legacy-old-notes", ids)
    // Unchanged documents keep their identities and addresses.
    Assert.Contains("construction-site-b-notes", ids)
    let added, _ = navigate gh (directoryHash + "&view=doc&doc=construction-site-c-notes") model
    Assert.Contains("A chapter added after the report was first opened.", rendered added)
    Assert.Contains("Ready to print: 9 document(s)", rendered (fst (navigate gh (directoryHash + "&view=print&print=all") model)))

[<Fact>]
let ``with no branch named, the repository's default branch is used`` () =
    let gh = { github () with Ref = "trunk" }
    let model, _ = openRoute gh "#/report?gh=kemiller2002/textus&dir=examples/ordinary-markdown-synthetic&brand=textus"
    Assert.Equal(9, (publication model).Occurrences.Length)
    Assert.DoesNotContain("ref=", Route.toHash model.Route)

[<Fact>]
let ``a branch name containing a slash is found by trying the next path segment`` () =
    let gh = { github () with Ref = "release/2026" }
    // As pasted from GitHub: .../tree/release/2026/examples/ordinary-markdown-synthetic
    let model, effects = openRoute gh "#/report?gh=kemiller2002/textus&ref=release&dir=2026/examples/ordinary-markdown-synthetic&brand=textus"
    let corrected = effects |> List.pick (function Effect.Navigate (true, url) -> Some(url.Substring(url.IndexOf '#')) | _ -> None)
    Assert.Contains("ref=release%2F2026", corrected)
    let model, _ = navigate gh corrected model
    Assert.Equal(9, (publication model).Occurrences.Length)

[<Fact>]
let ``a directory that does not exist, or holds no Markdown, says so plainly`` () =
    let gh = github ()
    let missing, _ = openRoute gh "#/report?gh=kemiller2002/textus&ref=main&dir=examples/no-such-directory&brand=textus"
    Assert.Contains("There is nothing to publish here", rendered missing)
    let figures, _ = openRoute gh "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic/figures&brand=textus"
    Assert.Contains("There is nothing to publish here", rendered figures)
    Assert.Contains("No Markdown documents were found", rendered figures)

[<Fact>]
let ``pasting a directory address opens the whole directory, and a file address opens that file`` () =
    let gh = github ()
    let home = State.initial location (Route.parse "#/") now
    let submit address = Update.update now (Msg.Activated("home-submit", "", None, Map.ofList [ "repo", address; "brand", "example-harbor" ])) home |> snd
    let target effects = effects |> List.pick (function Effect.Navigate (_, url) -> Some(Route.parse (url.Substring(url.IndexOf '#'))) | _ -> None)

    match target (submit "https://github.com/kemiller2002/textus/tree/main/examples/ordinary-markdown-synthetic") with
    | Route.Route.Report (Route.Source.GitHubDirectory ("kemiller2002", "textus", "main", "examples/ordinary-markdown-synthetic", "example-harbor", None, true), Route.View.Cover) -> ()
    | other -> failwithf "unexpected route %A" other

    match target (submit "https://github.com/kemiller2002/textus") with
    | Route.Route.Report (Route.Source.GitHubDirectory (_, _, "HEAD", "", _, None, true), _) -> ()
    | other -> failwithf "unexpected route %A" other

    match target (submit "https://github.com/kemiller2002/textus/blob/main/examples/ordinary-markdown-synthetic/medical/visit-summary.md") with
    | Route.Route.Report (Route.Source.GitHubSelection (_, _, "main", "examples/ordinary-markdown-synthetic/medical", [ "visit-summary.md" ], _, _), _) -> ()
    | other -> failwithf "unexpected route %A" other

    ignore gh

[<Fact>]
let ``a living directory report offers a fixed snapshot of the revision shown, which then never follows the branch`` () =
    let gh = github ()
    let living, _ = openRoute gh directoryHash
    Assert.Contains("Get latest", rendered living)
    let sha = living.Session.Value.Sha |> Remote.toOption |> Option.get
    let status, _ = navigate gh (directoryHash + "&view=status") living
    Assert.Contains("Open this revision as a fixed snapshot", rendered status)
    Assert.Contains($"ref={sha}", rendered status)

    let snapshotHash = directoryHash.Replace("ref=main", $"ref={sha}")
    let snapshot, _ = openRoute gh snapshotHash
    Assert.Contains("pinned commit", rendered snapshot)
    Assert.DoesNotContain("Get latest", rendered snapshot)
    Assert.DoesNotContain("Open this revision as a fixed snapshot", rendered (fst (navigate gh (snapshotHash + "&view=status") snapshot)))

    // The source moves on: the snapshot keeps its documents and their order.
    let moved = gh |> FakeGitHub.change [ ordinaryRoot + "/aaa-new-first.md", Some "# New first\n"; ordinaryRoot + "/legacy/OLD-NOTES.markdown", None ]
    let later, _ = openRoute moved snapshotHash
    Assert.Equal<string list>(expectedIds, (publication later).Occurrences |> List.map _.Entry.Id)
    let latest, _ = openRoute moved directoryHash
    Assert.Equal("aaa-new-first", (publication latest).Occurrences.Head.Entry.Id)

// Files outside the opened directory, in the same repository (TXT-126).

[<Fact>]
let ``an image two directories above the opened directory is shown`` () =
    let gh = FakeGitHub.create (filesUnder ordinaryRoot)
    let hash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic/construction/site-a&brand=textus&view=combined"
    let model, _ = openRoute gh hash
    let html = rendered model
    // notes.md points at ../../figures/crack%20gauge.png, outside the opened directory.
    Assert.Contains("examples/ordinary-markdown-synthetic/figures/crack%20gauge.png", html)
    Assert.Contains("<img", html)
    Assert.DoesNotContain("outside the report source root", html)
    Assert.DoesNotContain("Image missing at this revision", html)

// An authoritative report index (TXT-132) and authored page types (TXT-133).

let private indexedRoot = "examples/indexed-report-synthetic"
let private indexedHash = "#/report?gh=kemiller2002/textus&ref=main&index=examples/indexed-report-synthetic/INDEX.md"
let private indexedOrder = [ "z-cover.md"; "10-section-a.md"; "2-summary.md"; "section-b.md"; "1-findings.md"; "exhibits/b-1.md"; "exhibits/register.md" ]

let private pathsOf (model: Model) =
    (publication model).Occurrences |> List.map (fun o -> o.Entry.Path)

[<Fact>]
let ``an index decides which documents a report has, and their order`` () =
    let gh = FakeGitHub.create (filesUnder indexedRoot)
    let model, _ = openRoute gh indexedHash
    // The order is the index's, not the order of the names; the index and
    // the unlinked draft are not documents of the report.
    Assert.Equal<string list>(indexedOrder, pathsOf model)
    Assert.Equal("Harbour Wall Inspection", (publication model).Config.Title)

    let combined, _ = navigate gh (indexedHash + "&view=combined") model
    let html = rendered combined
    Assert.DoesNotContain("RETIRED-DRAFT-MARKER", html)
    Assert.DoesNotContain("This index is the report", html)
    Assert.True(html.IndexOf "What was inspected" < html.IndexOf "An open joint runs", "documents are not in index order")

    let print, _ = navigate gh (indexedHash + "&view=print&print=all") model
    Assert.DoesNotContain("RETIRED-DRAFT-MARKER", rendered print)

[<Fact>]
let ``an index is validated: duplicates, its own link, paths outside its directory and unsafe links`` () =
    let text =
        "# Case file\n\n- [B](b.md)\n- [A](sub/a.md)\n- [B again](b.md#part)\n- [Self](INDEX.md)\n- [Elsewhere](../other/c.md)\n- [Photo](photo.png)\n- [Site](https://example.invalid/)\n- [Bad](javascript:alert(1))\n- [Above](../../../../x.md)\n"

    match Composition.reportFromIndex "o" "r" "main" "reports/case/INDEX.md" text with
    | Ok config, diagnostics ->
        Assert.Equal<string list>([ "b.md"; "sub/a.md" ], config.Documents |> List.map (fun d -> d.Path))
        Assert.Equal("Case file", config.Title)

        match config.Source with
        | ReportConfig.SourceConfig.GitHub g -> Assert.Equal("reports/case", g.Root)
        | _ -> failwith "an index report is read from GitHub"

        let codes = diagnostics |> List.map (fun d -> d.Code)
        Assert.Contains("index-read", codes)
        Assert.Contains("index-duplicate", codes)
        Assert.Contains("index-out-of-scope", codes)
        Assert.Contains("index-unsafe-path", codes)
    | Error diagnostics, _ -> failwithf "%A" diagnostics

    match Composition.reportFromIndex "o" "r" "main" "INDEX.md" "# Nothing\n\nNo links here.\n" with
    | Error _, diagnostics -> Assert.Contains(diagnostics, fun d -> d.Code = "index-empty")
    | Ok _, _ -> failwith "an index with no documents is not a report"

[<Fact>]
let ``a document an index links but the repository lacks is shown as missing, and a new commit changes the report`` () =
    let index = indexedRoot + "/INDEX.md"
    let files = filesUnder indexedRoot
    let text = Encoding.UTF8.GetString files.[index]
    let gh = FakeGitHub.create (files.Add(index, Encoding.UTF8.GetBytes(text.Replace("5. [Findings](1-findings.md)", "5. [Findings](1-findings.md)\n7. [Lost](lost.md)"))))
    let model, _ = openRoute gh (indexedHash + "&view=combined")
    Assert.Equal<string list>(indexedOrder.[0..4] @ [ "lost.md" ] @ indexedOrder.[5..], pathsOf model)
    let lost = (publication model).Occurrences |> List.find (fun o -> o.Entry.Path = "lost.md")

    match lost.State with
    | Composition.DocState.Absent -> ()
    | other -> failwithf "a linked file that does not exist should be absent, not %A" other

    // The index changes at a new commit: the report follows it exactly.
    let gh = gh |> FakeGitHub.change [ index, Some "# Harbour Wall Inspection\n\n1. [Findings](1-findings.md)\n2. [Summary](2-summary.md)\n" ]
    let model, _ = activate gh "refresh" "" model
    Assert.Equal<string list>([ "1-findings.md"; "2-summary.md" ], pathsOf model)

[<Fact>]
let ``authored page types give a cover, section dividers and a narrative without its repeated title`` () =
    let gh = FakeGitHub.create (filesUnder indexedRoot)
    let model, _ = openRoute gh indexedHash
    let print, _ = navigate gh (indexedHash + "&view=print&print=all") model
    let document = printedDocument (rendered print)

    // The authored cover takes the place of the generated one: one cover, not two.
    Assert.Contains("tx-print-authored-cover", document)
    Assert.DoesNotContain("tx-print-cover__meta", document)
    Assert.Equal(1, RegularExpressions.Regex.Matches(document, "<ef-print-title-page").Count)
    // Section dividers, with the brand line only where the page asks for it.
    Assert.Equal(2, RegularExpressions.Regex.Matches(document, "data-tx-page-type=\"section_divider\"").Count)
    Assert.Contains("Section A", document)
    Assert.Equal(1, RegularExpressions.Regex.Matches(document, "class=\"tx-divider-brand\"").Count)
    // The contents of a sectioned report lists its sections.
    let toc = document.Substring(document.IndexOf "<ef-print-toc", document.IndexOf "</ef-print-toc>" - document.IndexOf "<ef-print-toc")
    Assert.Equal(2, RegularExpressions.Regex.Matches(toc, "<li").Count)
    // The narrative after a divider does not repeat its title as a heading, and front matter is never printed.
    Assert.Equal(1, RegularExpressions.Regex.Matches(document, ">Summary</h").Count)
    Assert.Equal(1, RegularExpressions.Regex.Matches(document, ">Findings</h").Count)
    Assert.DoesNotContain("page_type", document)
    Assert.DoesNotContain("show_title", document)
    // Every document of the report is printed once.
    Assert.Equal(6, RegularExpressions.Regex.Matches(document, "<ef-print-section").Count)
    // The other page types are carried to the stylesheet, which lays them out (TXT-135).
    Assert.Contains("data-tx-page-type=\"photographic_exhibit\"", document)
    Assert.Contains("data-tx-page-type=\"exhibit_register\"", document)
    // Only the page that asks for two columns is laid out in two.
    Assert.Equal(1, RegularExpressions.Regex.Matches(document, "data-tx-columns=\"2\"").Count)

[<Fact>]
let ``print.columns sets two columns on narrative pages only, and a page can ask for one`` () =
    let edit (name: string) (change: string -> string) (files: Map<string, byte[]>) =
        let path = indexedRoot + "/" + name
        files |> Map.add path (files.[path] |> Encoding.UTF8.GetString |> change |> Encoding.UTF8.GetBytes)
    let files =
        filesUnder indexedRoot
        |> edit "textus.report.yaml" (fun text -> text.Replace("print:\n", "print:\n  columns: 2\n"))
        |> edit "1-findings.md" (fun text -> text.Replace("columns: 2", "columns: 1"))
    let gh = FakeGitHub.create files
    let hash = "#/report?gh=kemiller2002/textus&ref=main&dir=" + indexedRoot
    let model, _ = openRoute gh hash
    let print, _ = navigate gh (hash + "&view=print&print=all") model
    let document = printedDocument (rendered print)
    // Summary is the one narrative page left on the report's setting; the cover,
    // dividers, exhibit and register pages are never set in columns.
    Assert.Equal(1, RegularExpressions.Regex.Matches(document, "data-tx-columns=\"2\"").Count)

[<Fact>]
let ``page metadata that is not valid is reported, and ordinary Markdown is unchanged`` () =
    let invalid = parseDoc "x.md" "---\npage_type: poster\nshow_title: maybe\ncolumns: 3\n---\n# X\n"
    Assert.Equal(3, invalid.Diagnostics |> List.filter (fun d -> d.Code = "page-metadata-invalid") |> List.length)
    let ordinary = parseDoc "y.md" "# Y\n\nText.\n"
    Assert.DoesNotContain(ordinary.Diagnostics, fun d -> d.Code = "page-metadata-invalid")
    Assert.Equal("narrative", (Markdown.pagePresentation ordinary).PageType)

[<Fact>]
let ``a project file may name the index, keeping its own title and footer line`` () =
    let gh = FakeGitHub.create (filesUnder indexedRoot)
    let hash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/indexed-report-synthetic"
    let model, _ = openRoute gh hash
    Assert.Equal<string list>(indexedOrder, pathsOf model)
    Assert.Equal("Harbour Wall Inspection", (publication model).Config.Title)

    let html = printed gh hash
    Assert.Contains("data-tx-print-footer=\"Example Fieldworks (fictional)", html)
    Assert.DoesNotContain("RETIRED-DRAFT-MARKER", html)
    Assert.Contains("tx-print-authored-cover", html)

[<Fact>]
let ``an index in a subdirectory names documents from the report directory, and a missing index is an error`` () =
    let project = indexedRoot + "/textus.report.yaml"
    let files = filesUnder indexedRoot
    let text = Encoding.UTF8.GetString files.[project]

    let moved =
        files
            .Add(project, Encoding.UTF8.GetBytes(text.Replace("index: INDEX.md", "index: exhibits/LIST.md")))
            .Add(indexedRoot + "/exhibits/LIST.md", Encoding.UTF8.GetBytes "# List\n\n- [Exhibit](b-1.md)\n- [Outside](../1-findings.md)\n")

    let hash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/indexed-report-synthetic"
    let model, _ = openRoute (FakeGitHub.create moved) hash
    Assert.Equal<string list>([ "exhibits/b-1.md" ], pathsOf model)

    let lost = files.Add(project, Encoding.UTF8.GetBytes(text.Replace("index: INDEX.md", "index: NOWHERE.md")))
    let model, _ = openRoute (FakeGitHub.create lost) hash

    match model.Session |> Option.map (fun s -> s.Config) with
    | Some (Remote.Ready (Error problems, _)) -> Assert.Contains(problems, fun d -> d.Code = "index-unavailable")
    | other -> failwithf "a project file whose index cannot be read has no report: %A" other
