/// Runtime theme sources (TXT-103, TXT-109 to TXT-113): a theme is a file
/// of custom-property definitions read as data from an approved source. It
/// is applied whole or not at all, and checking it never touches content.
module Textus.Tests.ThemeTests

open Xunit
open Textus.Core
open Textus.App
open Textus.App.State
open Textus.Tests.Support

let private declaration (name: string) (value: string) (media: Theme.Media) : Theme.Declaration =
    { Name = name
      Value = value
      Media = media }

let private codes (result: Result<Theme.Declaration list, Diagnostic list>) =
    match result with
    | Ok _ -> []
    | Error problems -> problems |> List.map _.Code

let private refused (code: string) (text: string) = Assert.Contains(code, codes (Theme.parse text))

// ---------------------------------------------------------------------------
// The validator

[<Fact>]
let ``a file of custom-property definitions is read as data, by medium`` () =
    let text =
        "/* a comment */\n:root {\n  --forma-color-accent-primary: #8a3b12;\n  --forma-layout-measure: 38rem;\n}\n@media print {\n  :root { --ef-print-page-margin: 1in; }\n}\n"

    match Theme.parse text with
    | Error problems -> failwithf "refused: %A" problems
    | Ok declarations ->
        Assert.Equal(3, declarations.Length)
        Assert.Contains(declaration "--forma-color-accent-primary" "#8a3b12" Theme.Media.All, declarations)
        Assert.Contains(declaration "--ef-print-page-margin" "1in" Theme.Media.Print, declarations)

[<Fact>]
let ``the example report that carries its own styling is valid`` () =
    let root = System.IO.Path.Combine(repoRoot, "examples", "own-styling-synthetic")

    match ReportConfig.parse (System.IO.File.ReadAllText(System.IO.Path.Combine(root, "textus.report.yaml"))) with
    | Ok config, diagnostics ->
        Assert.DoesNotContain(diagnostics, fun d -> d.Severity <> Severity.Info)
        Assert.Equal(Some "branding/variables.css", config.Theme)

        match Theme.parse (System.IO.File.ReadAllText(System.IO.Path.Combine(root, "branding", "variables.css"))) with
        | Ok declarations -> Assert.Equal(14, declarations.Length)
        | Error problems -> failwithf "the example styling file was refused: %A" problems
    | Error diagnostics, _ -> failwithf "the example project file did not parse: %A" diagnostics

[<Fact>]
let ``the shipped synthetic themes are valid and differ in every token`` () =
    let read key = System.IO.File.ReadAllText(System.IO.Path.Combine(repoRoot, "themes", key, "variables.css"))

    match Theme.parse (read "clinic-warm"), Theme.parse (read "ledger-cool") with
    | Ok warm, Ok cool ->
        Assert.Equal<string list>(warm |> List.map _.Name, cool |> List.map _.Name)
        Assert.All(List.zip warm cool, fun (a, b) -> Assert.NotEqual<string>(a.Value, b.Value))
    | warm, cool -> failwithf "refused: %A %A" warm cool

[<Fact>]
let ``selectors, rules and imports are refused`` () =
    refused "theme-structure" ".tx-app { --forma-color-accent-primary: #000000; }"
    refused "theme-structure" "body { display: none }"
    refused "theme-structure" "@import url(https://example.invalid/x.css);"
    refused "theme-structure" ":root { --forma-color-accent-primary: #000000; } .tx-footer { display: none }"
    refused "theme-structure" "@font-face { font-family: X; src: url(x.woff2); }"

[<Fact>]
let ``ordinary declarations are refused: only custom properties`` () =
    refused "theme-declaration" ":root { color: red; }"
    refused "theme-declaration" ":root { --forma-color-accent-primary: #000000; display: none; }"

[<Fact>]
let ``tokens that the installed releases do not define are refused`` () =
    refused "theme-unknown-token" ":root { --forma-made-up-token: 1rem; }"
    refused "theme-unknown-token" ":root { --my-own-variable: 1rem; }"
    refused "theme-value" ":root { --forma-layout-measure: var(--not-a-token); }"

[<Fact>]
let ``values that reach outside the theme are refused`` () =
    refused "theme-value" ":root { --ef-print-art-image: url(https://example.invalid/track.png); }"
    refused "theme-value" ":root { --forma-layout-measure: expression(alert(1)); }"
    refused "theme-value" ":root { --forma-layout-measure: 38rem</style><script>; }"
    refused "theme-value" ":root { --forma-layout-measure: calc(1rem; }"
    refused "theme-value" ":root { --forma-layout-measure: attr(data-x); }"

[<Fact>]
let ``values of the wrong type or out of range are refused`` () =
    refused "theme-value" ":root { --forma-color-accent-primary: 12px; }"
    refused "theme-value" ":root { --forma-layout-measure: wide; }"
    refused "theme-value" ":root { --forma-type-size-body: 99999rem; }"

[<Fact>]
let ``a rule or border accent is a width, and a measure may be none`` () =
    Assert.Empty(codes (Theme.parse ":root { --tx-print-rule-accent: 3pt; --forma-primitive-border-width-accent: 4px; --forma-type-measure-h1: none; }"))
    refused "theme-value" ":root { --tx-print-rule-accent: thick; }"

[<Fact>]
let ``duplicates and cycles are refused`` () =
    refused "theme-duplicate" ":root { --forma-space-4: 1rem; --forma-space-4: 2rem; }"
    refused "theme-cycle" ":root { --forma-space-4: var(--forma-space-5); --forma-space-5: var(--forma-space-4); }"

[<Fact>]
let ``one refused definition refuses the whole theme`` () =
    match Theme.parse ":root { --forma-color-accent-primary: #8a3b12; --forma-made-up-token: 1rem; }" with
    | Ok declarations -> failwithf "accepted in part: %A" declarations
    | Error problems -> Assert.Single problems |> ignore

[<Fact>]
let ``an empty or oversized file is refused`` () =
    refused "theme-empty" ""
    refused "theme-empty" "/* nothing */ :root { }"
    refused "theme-too-large" (":root { " + String.replicate 70000 " " + "}")

[<Fact>]
let ``the adapter receives triples, never CSS text`` () =
    match Theme.parse ":root { --forma-space-4: 1.25rem; } @media print { :root { --ef-print-page-size: A4; } }" with
    | Ok declarations -> Assert.Equal("[[\"--forma-space-4\",\"1.25rem\",\"all\"],[\"--ef-print-page-size\",\"A4\",\"print\"]]", Theme.encode declarations)
    | Error problems -> failwithf "refused: %A" problems

[<Fact>]
let ``a brand reference may name a theme, and the trusted identity is unchanged`` () =
    Assert.Equal(("helix-note", Some "clinic-warm"), Theme.splitBrand "helix-note@clinic-warm")
    Assert.Equal(("helix-note", None), Theme.splitBrand "helix-note")
    let brand, diagnostics = Brand.resolve "helix-note@clinic-warm"
    Assert.Equal("helix-note", brand.Id)
    Assert.Empty diagnostics
    Assert.False(Theme.validKey "../../etc")
    Assert.False(Theme.validKey "Clinic Warm")

// ---------------------------------------------------------------------------
// The engine: a theme is its own source with its own revision

let private themedHash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic&brand=example-harbor%40clinic-warm"
let private plainHash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic&brand=example-harbor"

let private github () =
    FakeGitHub.create (Map.fold (fun files path bytes -> Map.add path bytes files) (filesUnder ordinaryRoot |> Map.filter (fun path _ -> not (path.EndsWith ".yaml"))) (filesUnder "themes"))

let private isContent (url: string) = url.EndsWith ".md" || url.EndsWith ".markdown" || url.Contains "/git/trees/"

let private theme (model: Model) = model.Theme |> Option.defaultWith (fun () -> failwith "no theme state")

[<Fact>]
let ``a report that names a theme has it retrieved from the approved source and applied`` () =
    let model, effects = openRoute (github ()) themedHash
    let state = theme model
    Assert.Equal("clinic-warm", state.Key)
    Assert.Equal(ThemeStatus.Current, state.Status)
    Assert.Contains(httpUrls effects, fun url -> url.EndsWith "themes/clinic-warm/variables.css")
    let html = rendered model
    Assert.Contains("data-tx-theme-key=\"clinic-warm\"", html)
    Assert.Contains("--forma-layout-measure", html)
    // The identity is still the trusted brand's.
    Assert.Contains("Example Harbor", html)
    Assert.Equal(9, (publication model).Occurrences.Length)

[<Fact>]
let ``a report without a theme carries none, and a theme does not leak into the next report`` () =
    let gh = github ()
    let themed, _ = openRoute gh themedHash
    Assert.Contains("data-tx-theme=", rendered themed)
    let plain, _ = navigate gh plainHash themed
    Assert.True(plain.Theme.IsNone)
    Assert.DoesNotContain("data-tx-theme=", rendered plain)

[<Fact>]
let ``Get latest styling applies a changed theme without fetching or parsing any document`` () =
    let gh = github ()
    let model, _ = openRoute gh themedHash
    let before = (theme model).Applied.Value
    let cache = model.Cache
    let documents = model.Session.Value.Documents

    let gh = gh |> FakeGitHub.change [ "themes/clinic-warm/variables.css", Some ":root { --forma-layout-measure: 30rem; }" ]
    let model, effects = activate gh "refresh-theme" "" model
    let after = theme model
    Assert.Equal(ThemeStatus.Changed, after.Status)
    Assert.NotEqual<string>(before.Sha, after.Applied.Value.Sha)
    Assert.Equal<Theme.Declaration list>([ declaration "--forma-layout-measure" "30rem" Theme.Media.All ], after.Applied.Value.Declarations)
    // Content was not touched: no listing, no document, same parsed documents.
    Assert.DoesNotContain(httpUrls effects, isContent)
    Assert.Same(cache, model.Cache)
    Assert.Same(documents, model.Session.Value.Documents)
    Assert.Contains("Newer styling was found and applied.", rendered (fst (navigate gh (themedHash + "&view=status") model)))

[<Fact>]
let ``an unchanged theme is reported as unchanged`` () =
    let gh = github ()
    let model, _ = openRoute gh themedHash
    let model, _ = activate gh "refresh-theme" "" model
    Assert.Equal(ThemeStatus.Unchanged, (theme model).Status)
    // A commit elsewhere in the theme repository is not a styling change.
    let gh = gh |> FakeGitHub.change [ "themes/ledger-cool/variables.css", Some ":root { --forma-space-4: 2rem; }" ]
    let model, _ = activate gh "refresh-theme" "" model
    Assert.Equal(ThemeStatus.Unchanged, (theme model).Status)

[<Fact>]
let ``an invalid newer theme is not applied and the last valid theme stays`` () =
    let gh = github ()
    let model, _ = openRoute gh themedHash
    let valid = (theme model).Applied

    let gh = gh |> FakeGitHub.change [ "themes/clinic-warm/variables.css", Some ":root { --forma-layout-measure: 30rem; } body { display: none }" ]
    let model, _ = activate gh "refresh-theme" "" model
    let after = theme model
    Assert.Equal(valid, after.Applied)

    match after.Status with
    | ThemeStatus.Invalid problems -> Assert.Contains("theme-structure", problems |> List.map _.Code)
    | other -> failwithf "expected invalid, was %A" other

    let status = rendered (fst (navigate gh (themedHash + "&view=status") model))
    Assert.Contains("was not applied. The last valid styling is still shown.", status)

[<Fact>]
let ``a theme that does not exist leaves the built-in styling and says so`` () =
    let model, _ = openRoute (github ()) (themedHash.Replace("clinic-warm", "no-such-theme"))
    let state = theme model
    Assert.True(state.Applied.IsNone)

    match state.Status with
    | ThemeStatus.Unavailable _ -> ()
    | other -> failwithf "expected unavailable, was %A" other

    Assert.DoesNotContain("data-tx-theme=", rendered model)
    Assert.Equal(9, (publication model).Occurrences.Length)

[<Fact>]
let ``print waits for the styling and says when it prints without the named theme`` () =
    let printHash (hash: string) = hash + "&view=print&print=all"
    let themed, _ = openRoute (github ()) (printHash themedHash)
    let html = rendered themed
    Assert.Contains("Ready to print: 9 document(s)", html)
    Assert.Contains("data-tx-theme-key=\"clinic-warm\"", html)
    Assert.DoesNotContain("data-tx-print-styling", html)

    // Before the theme has been read, the report is not offered for print.
    let waiting = { themed with Theme = Some { (theme themed) with Applied = None; Status = ThemeStatus.Checking } }
    let pending = rendered waiting
    Assert.Contains("reading the report's styling", pending)
    Assert.DoesNotContain("Ready to print", pending)
    Assert.Contains("tx-print-blocked", pending)

    // A theme that cannot be used does not block print, but print says so.
    let missing, _ = openRoute (github ()) (printHash (themedHash.Replace("clinic-warm", "no-such-theme")))
    let fallback = rendered missing
    Assert.Contains("Ready to print: 9 document(s)", fallback)
    Assert.Contains("data-tx-print-styling=\"fallback\"", fallback)
    Assert.Contains("built-in styling of the brand", fallback)

[<Fact>]
let ``an address cannot name a theme outside the approved source`` () =
    let model, effects = openRoute (github ()) (themedHash.Replace("clinic-warm", "..%2F..%2Fexamples"))
    Assert.True((theme model).Applied.IsNone)
    Assert.DoesNotContain(httpUrls effects, fun url -> url.Contains "variables.css")

[<Fact>]
let ``Get latest all checks content and styling independently`` () =
    let gh = github ()
    let model, _ = openRoute gh themedHash
    let sha = model.Session.Value.Sha

    let gh =
        gh
        |> FakeGitHub.change
            [ "themes/clinic-warm/variables.css", Some ":root { --forma-layout-measure: 30rem; }"
              ordinaryRoot + "/construction/site-c/notes.md", Some "# Site C\n\nAdded later.\n" ]

    let model, _ = activate gh "refresh-all" "" model
    Assert.NotEqual(sha, model.Session.Value.Sha)
    Assert.Equal(ThemeStatus.Changed, (theme model).Status)
    Assert.Contains("construction-site-c-notes", (publication model).Occurrences |> List.map _.Entry.Id)
