module Textus.Tests.SecurityTests

open Xunit
open Textus.Core
open Textus.Core.Html
open Textus.Tests.Support

[<Fact>]
let ``disallowed tags and attributes never enter the tree`` () =
    let html = toHtml (el "div" [ "onclick", "x()"; "style", "color:red"; "class", "ok" ] [ el "script" [] [ text "alert(1)" ]; el "iframe" [] [] ])
    Assert.DoesNotContain("onclick", html)
    Assert.DoesNotContain("style=", html)
    Assert.DoesNotContain("<script", html)
    Assert.DoesNotContain("<iframe", html)
    Assert.Contains("class=\"ok\"", html)

[<Fact>]
let ``unsafe URLs are dropped`` () =
    for url in [ "javascript:alert(1)"; " JAVASCRIPT:x"; "data:text/html,x"; "vbscript:x" ] do
        Assert.False(isSafeUrl url, url)
        Assert.DoesNotContain("href", toHtml (el "a" [ "href", url ] [ text "x" ]))

[<Fact>]
let ``text is always escaped`` () =
    Assert.Contains("&lt;b&gt;", toHtml (el "p" [] [ text "<b>" ]))

[<Fact>]
let ``malicious markdown renders inert`` () =
    let model, _ = openRoute (FakeGitHub.create (fixtureFiles ())) (configHash + "&view=doc&doc=findings")
    let html = rendered model
    Assert.DoesNotContain("<script", html)
    Assert.DoesNotMatch("<[^>]*\\son[a-z]+=", html)
    Assert.DoesNotContain("href=\"javascript:", html)
    Assert.Contains("&lt;script&gt;", html)

[<Fact>]
let ``the projection is valid JSON within the adapter depth limit`` () =
    let model, _ = openRoute (FakeGitHub.create (fixtureFiles ())) (configHash + "&view=combined")
    use doc = System.Text.Json.JsonDocument.Parse(Html.toJson (Textus.App.Views.view model), System.Text.Json.JsonDocumentOptions(MaxDepth = 60))
    Assert.Equal(System.Text.Json.JsonValueKind.Array, doc.RootElement.ValueKind)

[<Theory>]
[<InlineData("brackets")>]
[<InlineData("quotes")>]
[<InlineData("lists")>]
[<InlineData("emphasis")>]
let ``hostile nesting is bounded, visible and within the projection depth`` (kind: string) =
    let hostile =
        match kind with
        | "brackets" -> String.replicate 5000 "["
        | "quotes" -> String.replicate 400 "> " + "deep\n"
        | "lists" -> [ for i in 0..60 -> String.replicate (i * 2) " " + "- item" ] |> String.concat "\n"
        | _ -> String.replicate 300 "*a " + "\n"

    let doc = parseDoc "a.md" hostile
    // Either Textus bounded the nesting or Markdig refused it; both are
    // reported and the content stays visible.
    Assert.True(doc.Diagnostics |> List.exists (fun d -> d.Code = "nesting-limit" || d.Code = "parse-failed") || kind = "emphasis")
    Assert.NotEmpty doc.Blocks
    let tree = Html.el "div" [] (Textus.Core.Render.documentBody (renderContextFor doc) doc)
    use json = System.Text.Json.JsonDocument.Parse(Html.toJson tree, System.Text.Json.JsonDocumentOptions(MaxDepth = 48))
    Assert.Equal(System.Text.Json.JsonValueKind.Array, json.RootElement.ValueKind)

[<Fact>]
let ``every element the projections emit is on the allowlist`` () =
    // A projected element missing from the allowlist would render as text;
    // keep the vocabulary and the allowlist in step.
    let sources = [ "src/Textus.App/Views.fs"; "src/Textus.Core/Render.fs" ] |> List.map (fun p -> System.IO.File.ReadAllText(System.IO.Path.Combine(repoRoot, p)))
    let tags =
        sources
        |> List.collect (fun s -> System.Text.RegularExpressions.Regex.Matches(s, "\\bel\\s+\"([a-z0-9-]+)\"") |> Seq.map (fun m -> m.Groups[1].Value) |> List.ofSeq)
        |> List.distinct
    Assert.NotEmpty tags
    Assert.All(tags, fun t -> Assert.True(Html.allowedTags.Contains t, t))

[<Fact>]
let ``the browser adapter allowlist covers the F# allowlist`` () =
    let adapter = System.IO.File.ReadAllText(System.IO.Path.Combine(repoRoot, "web/tree-adapter.js"))
    Assert.All(Html.allowedTags, fun t -> Assert.True(adapter.Contains($"\"{t}\""), t))

[<Fact>]
let ``notes landmarks are named after their document and code blocks are keyboard reachable`` () =
    let doc = parseDoc "a.md" "# Alpha\n\nText.[^1]\n\n```\nlong line\n```\n\n[^1]: A note."
    let html = toHtml (el "div" [] (Render.documentBody (renderContextFor doc) doc))
    Assert.Contains("aria-label=\"Notes to ", html)
    Assert.DoesNotContain("aria-label=\"Footnotes\"", html)
    Assert.Contains("<pre class=\"tx-code\" tabindex=\"0\">", html)
