module Textus.Tests.MarkdownTests

open Xunit
open Textus.Core
open Textus.Tests.Support

let private blocks (doc: Document) = doc.Blocks |> List.map _.Block

[<Fact>]
let ``headings get GitHub-style unique anchors`` () =
    let doc = parseDoc "a.md" "# Title\n\n## Scope\n\n## Scope\n\n### Café & Co.\n"
    Assert.Equal<string list>([ "title"; "scope"; "scope-1"; "caf-co" ] |> List.take 3, doc.Headings |> List.map _.Anchor |> List.take 3)
    Assert.Equal(4, doc.Headings.Length)

[<Fact>]
let ``title comes from front matter, then first H1`` () =
    let withFront = parseDoc "a.md" "---\ntitle: From front matter\n---\n# Heading\n"
    let withH1 = parseDoc "b.md" "Intro\n\n# The heading\n"
    let none = parseDoc "c.md" "Just text.\n"
    Assert.Equal(Some "From front matter", withFront.SourceTitle)
    Assert.Equal(Some "The heading", withH1.SourceTitle)
    Assert.Equal(None, none.SourceTitle)

[<Fact>]
let ``a document that opens with a lower-level heading is titled by it, not by a later H1`` () =
    let notes = parseDoc "n.md" "### Reading notes\n\nText.\n\n# A first-level heading that arrives late\n"
    let afterFrontMatter = parseDoc "m.md" "---\nauthor: x\n---\n## Visit\n\n# Later\n"
    Assert.Equal(Some "Reading notes", notes.SourceTitle)
    Assert.Equal(Some "Visit", afterFrontMatter.SourceTitle)

[<Fact>]
let ``nested and task lists are typed`` () =
    let doc = parseDoc "a.md" "- one\n  - two\n    - three\n\n- [x] done\n- [ ] open\n"

    let tasks =
        blocks doc
        |> List.collect (function Block.List (_, _, items) -> items | _ -> [])
        |> List.choose _.Task

    Assert.Equal<bool list>([ true; false ], tasks)

[<Fact>]
let ``tables keep alignment and cells`` () =
    let doc = parseDoc "a.md" "| A | B |\n|:-:|--:|\n| 1 | 2 |\n"

    match blocks doc with
    | [ Block.Table (alignments, header, rows) ] ->
        Assert.Equal(2, alignments.Length)
        Assert.Equal(2, header.Length)
        Assert.Equal(1, rows.Length)
    | other -> failwithf "expected a table, got %A" other

[<Fact>]
let ``footnotes keep labels without the caret and are ordered`` () =
    let doc = parseDoc "a.md" "Text[^n] and[^2].\n\n[^n]: First.\n[^2]: Second.\n"
    Assert.Equal<string list>([ "n"; "2" ], doc.Footnotes |> List.map _.Label)
    Assert.Equal<int list>([ 1; 2 ], doc.Footnotes |> List.map _.Ordinal)

[<Fact>]
let ``GitHub alerts become typed alerts`` () =
    let doc = parseDoc "a.md" "> [!WARNING]\n> Careful.\n"
    Assert.Contains(blocks doc, fun b -> match b with Block.Alert (AlertKind.Warning, _) -> true | _ -> false)

[<Fact>]
let ``malformed front matter warns and content still renders`` () =
    let doc = parseDoc "a.md" "---\ntitle: [unclosed\n---\n# Body\n\nStill here.\n"
    Assert.Contains(doc.Diagnostics, fun d -> d.Severity = Severity.Warning)
    Assert.Contains(blocks doc, fun b -> match b with Block.Paragraph _ -> true | _ -> false)

[<Fact>]
let ``raw HTML is preserved as visible source, never as markup`` () =
    let doc = parseDoc "a.md" "<div onclick=\"x()\">hi</div>\n\nText <script>alert(1)</script>.\n"
    Assert.Contains(blocks doc, fun b -> match b with Block.RawHtml _ -> true | _ -> false)
    Assert.Contains(doc.Diagnostics, fun d -> d.Code.StartsWith "raw-html")

[<Fact>]
let ``parsing never throws on hostile input`` () =
    let inputs =
        [ String.replicate 5000 "["; String.replicate 3000 "> "; "\u0000\u0001"; String.replicate 2000 "- "; "---\n" + String.replicate 200 "a: &x [*x, *x]\n" ]

    for input in inputs do
        parseDoc "a.md" input |> ignore

[<Fact>]
let ``every synthetic fixture document parses`` () =
    for file in [ "summary.md"; "a-background.md"; "chronology.md"; "findings.md"; "evidence/supporting-evidence.md"; "10-conclusions.md"; "appendix-draft-notes.md" ] do
        let doc = Markdown.parse fixtureRoot (identity (fixtureRoot + "/" + file)) (fixtureText file)
        Assert.NotEmpty doc.Blocks

// A table written straight after a paragraph line, as GitHub accepts.

[<Fact>]
let ``a table directly after a paragraph line is a table, not running text`` () =
    let doc = parseDoc "a.md" "Slots 27-30 are unfilled.\n| Authority | Requirement |\n|---|---|\n| 408.38 | Dead-front enclosure |\n| 110.27(A) | Guard live parts |\n\nAfter.\n"

    match blocks doc with
    | [ Block.Paragraph _; Block.Table (_, header, rows); Block.Paragraph _ ] ->
        Assert.Equal(2, header.Length)
        Assert.Equal(2, rows.Length)
    | other -> failwithf "expected a paragraph, a table and a paragraph, got %A" other

let private exhibits = "| Exhibit | Upload name | Bytes |\n|---|---|---:|\n| MQ-E35 | IMG_3128.jpeg | 535555 |\n| MQ-E36 | IMG_3127.jpeg | 453515 |"

let private indentBy (width: int) (text: string) =
    text.Split('\n') |> Array.map (fun line -> String.replicate width " " + line) |> String.concat "\n"

let rec private tablesIn (blocks: Block list) : (Inline list list * Inline list list list) list =
    blocks
    |> List.collect (function
        | Block.Table (_, header, rows) -> [ header, rows ]
        | Block.List (_, _, items) -> items |> List.collect (fun item -> tablesIn item.Blocks)
        | Block.Quote inner -> tablesIn inner
        | _ -> [])

[<Fact>]
let ``a line of text straight after a table does not turn the table into running text`` () =
    let doc = parseDoc "a.md" ("## Photos\n" + exhibits + "\nAll 1536x1152. No capture timestamp recovered.\n")

    match blocks doc with
    | [ Block.Heading _; Block.Table (_, header, rows); Block.Paragraph _ ] ->
        Assert.Equal(3, header.Length)
        Assert.Equal(2, rows.Length)
    | other -> failwithf "expected a heading, a table and a paragraph, got %A" other

[<Fact>]
let ``a table is a table after text, in a list item, in a nested list and in a block quote`` () =
    let quoted = exhibits.Split('\n') |> Array.map (fun line -> "> " + line) |> String.concat "\n"

    let cases =
        [ "after a paragraph, text after", "Intro line\n" + exhibits + "\nAll 1536x1152."
          "after a bold label", "**Panel: MQ-E35**\n" + exhibits + "\nAll 1536x1152."
          "after a line that has a pipe", "Status: open | priority high\n" + exhibits + "\nAll 1536x1152."
          "after a list item, at the margin", "- Photos uploaded:\n" + exhibits + "\nAll 1536x1152."
          "inside a list item", "- Photos uploaded:\n" + indentBy 2 exhibits + "\n  All 1536x1152."
          "inside a numbered item", "1. Photos uploaded:\n" + indentBy 3 exhibits + "\n   All 1536x1152."
          "inside a nested list", "- a\n  - b:\n" + indentBy 4 exhibits + "\n    All 1536x1152."
          "inside a block quote", "> Note:\n" + quoted + "\n> All 1536x1152."
          "with Windows line endings", ("Intro line\n" + exhibits + "\nAll 1536x1152.").Replace("\n", "\r\n")
          "two tables with one line between", "Intro\n" + exhibits + "\nMiddle\n" + exhibits + "\nEnd" ]

    for name, source in cases do
        let doc = parseDoc "a.md" ("# T\n\n" + source + "\n")
        let tables = tablesIn (blocks doc)
        Assert.True(not tables.IsEmpty, $"no table was found {name}")
        Assert.All(tables, fun (header, rows) ->
            Assert.True((header.Length = 3), $"wrong columns {name}")
            Assert.True((rows.Length = 2), $"wrong rows {name}: the following text was taken into the table"))

[<Fact>]
let ``an indented code block that holds a table is left exactly as written`` () =
    let code = "Intro\n\n" + indentBy 4 (exhibits + "\nAll") + "\n\nAfter\n"
    Assert.Equal(code, fst (Markdown.separateTables code))

[<Fact>]
let ``pipes inside a code fence, and prose that merely contains a pipe, are left alone`` () =
    let fenced = "Text.\n```\nabove\n| A | B |\n|---|---|\n```\n"
    Assert.Equal(fenced, fst (Markdown.separateTables fenced))
    let prose = "Use a | b to choose.\nNext line.\n"
    Assert.Equal(prose, fst (Markdown.separateTables prose))
    let already = "Text.\n\n| A | B |\n|---|---|\n| 1 | 2 |\n"
    Assert.Equal(already, fst (Markdown.separateTables already))

[<Fact>]
let ``a note after an added blank line still names the line the author wrote`` () =
    let source = "Intro.\n| A | B |\n|---|---|\n| 1 | 2 |\n\nSee <span>this</span>.\n"
    let prepared, added = Markdown.separateTables source
    Assert.Equal<int list>([ 2 ], added)
    Assert.Equal("Intro.\n\n| A | B |\n|---|---|\n| 1 | 2 |\n\nSee <span>this</span>.\n", prepared)
    let doc = parseDoc "a.md" source
    let html = doc.Diagnostics |> List.find (fun d -> d.Code = "raw-html-inline")
    Assert.Equal(Some 6, html.Line)


[<Fact>]
let pageFrontMatterDescribesDivider () =
    let doc = parseDoc "divider.md" "---\npage_type: section_divider\nsection: B\ntitle: Executive Summary\nbranding: helixnote\n---\n# Section B: Executive Summary\n\nEvidence overview.\n"
    let meta = Markdown.pagePresentation doc
    Assert.Equal("section_divider", meta.PageType)
    Assert.Equal(Some "B", meta.Section)
    Assert.Equal(Some "Executive Summary", meta.Title)
    Assert.Equal(Some "helixnote", meta.Branding)
    Assert.Equal(2, doc.Blocks.Length)

[<Fact>]
let pageMetadataSuppressesTitle () =
    let doc = parseDoc "body.md" "---\npage_type: narrative\nshow_title: false\n---\n# Summary\n\n## Scope\n"
    Assert.False((Markdown.pagePresentation doc).ShowTitle)
    Assert.Equal(2, doc.Headings.Length)
    Assert.True((Markdown.pagePresentation (parseDoc "ordinary.md" "# Ordinary\n")).ShowTitle)

[<Fact>]
let invalidSectionMetadataIsDiagnosed () =
    let doc = parseDoc "divider.md" "---\npage_type: section_divider\n---\n# Divider\n"
    Assert.Contains(doc.Diagnostics, fun d -> d.Code = "page-metadata-invalid")

[<Fact>]
let embeddedRasterRestrictedToImagePositions () =
    let uri = "data:image/png;base64,iVBORw0KGgo="
    let doc = parseDoc "image.md" ("![Evidence](" + uri + ")\n")
    Assert.Empty(Composition.documentTargets doc)
    Assert.DoesNotContain(doc.Diagnostics, fun d -> d.Code = "unsafe-link")
    let link = parseDoc "link.md" ("[Not an image](" + uri + ")\n")
    Assert.NotEmpty(Composition.documentTargets link)
    Assert.Contains(link.Diagnostics, fun d -> d.Code = "unsafe-link")
    Assert.False(Paths.isEmbeddedRaster "data:image/svg+xml;base64,AAAA")
    Assert.False(Paths.isEmbeddedRaster "data:text/html;base64,AAAA")
