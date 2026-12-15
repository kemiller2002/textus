# Branding a report

A brand is a small, trusted definition compiled into Textus. A report names a brand by identifier; it cannot supply colours, fonts, CSS or images of its own. That is deliberate: report sources are untrusted Markdown and configuration, and a brand that could be loaded from them would be a way to inject styles or remote content.

## How one brand drives screen and print

```
Core/Brand.fs (identity: name, descriptor, mark, footer, Forma scope)
      │
      ├── screen: <div data-forma-brand="…"> → Forma's brand stylesheet sets --forma-* tokens
      │
      └── print:  the same element and tokens → web/styles/folio-theme-adapter.css
                  maps --forma-* onto Folio's --ef-print-* tokens
```

There is one definition and one mapping. No colour, font or spacing value appears in generated markup or in `Brand.fs`. `tests/browser/reader.spec.mjs` ("two brands, identical content…") proves it: the same documents under two brands produce different computed styles on screen and in print, with identical text (TXT-058, TXT-062).

## The application is Textus

The application is called Textus in every header, on every screen. The header shows the Textus mark and name, and that link leads back to the opening page where a report is chosen; the side navigation and the footer of a report also carry "Open another report". A report's own brand (for example HelixNote) is the line beside the name in the header, and appears in full on the report's cover, footer and printed pages. A brand never renames the application.

The Textus mark was drawn for this project at the owner's request (2026-12-14): a letter T woven from two weft and two warp threads ("textus" is Latin for woven). Sources are `web/brand/textus-mark.svg` (square mark, also the browser tab icon) and `web/brand/textus-logo.svg` (mark with the name; the name is live text and should be converted to outlines before use where the fonts cannot be relied on). It is not in the Echelon design-system logo catalogue; whether it should be submitted there is the owner's decision.

## Brands available

| Identifier | Readers see | Forma scope | Mark |
|---|---|---|---|
| `textus` (default) | Textus · Report reader | Forma neutral | Textus mark |
| `helix-note` | HelixNote · Case report | `echelon` | Echelon Foundry parent mark, as endorsement, on the printed cover |
| `example-harbor` | Example Harbor · Review report | `example-harbor` | none (fictional demonstration brand) |

**Helix Note has no approved mark** (blocker B-003). The design-system logo catalogue approves only the Echelon Foundry and Signal marks. Textus therefore shows the text wordmark "HelixNote" with the Echelon Foundry parent mark and the line "Created by HelixNote, an Echelon Foundry initiative". No Helix artwork has been drawn or adapted. The review notes that a reader may take the parent mark for a Helix logo (V-04 in the [visual review](evidence/VISUAL-REVIEW.md)); the remedy is an approved mark, not an invented one.

## Themes: changing styling without a deployment

A brand is a trusted identity built into Textus. A **theme** is a file of token values that Textus reads at run time, so it can be edited at any moment with no build.

To use one, name it after the brand:

```yaml
report:
  brand: helix-note@clinic-warm
```

or add `&brand=helix-note@clinic-warm` to a directory report's address. The name selects `themes/clinic-warm/variables.css` in the approved theme source. The file holds custom-property definitions and nothing else:

```css
:root {
  --forma-color-accent-primary: #8a3b12;
  --forma-layout-measure: 38rem;
}
@media print {
  :root {
    --ef-print-page-size: A4;
    --ef-print-page-margin: 1in;
  }
}
```

After editing the file, open the report's **Status** page and press **Get latest styling**. The new values apply to reading, the combined report and print at once; no document is fetched again. If the file has a mistake (an unknown token, a selector, a URL), none of it is applied, the previous styling stays, and the Status page lists what is wrong.

## White-label output

Textus is the application; it is not part of a report. Its name and mark appear in the application header and nowhere in a report's cover, pages, footers or PDF. A report with no `brand` shows only what its project file gives: `report.logo` (or the `organization` name), its own styling file and `print.footer` (printed at the foot of the pages after the cover; on the cover too with `print.footerOnCover: true`). A report under a built-in brand shows that brand, unless it names a logo of its own, which then replaces the brand's mark, name and footer. See [Making a report](MAKING-A-REPORT.md#white-label-reports-your-logo-and-footer-no-textus-name).

## A report with its own styling file

A report does not have to use an approved theme. Its project file, `textus.report.yaml`, can name a styling file kept with the report:

```yaml
report:
  theme: branding/variables.css
```

Textus reads that file from the report's own repository, at the path given relative to the report's directory (a path such as `../shared/brand.css` is allowed, so reports can share one file). The file has exactly the same format and limits as an approved theme: custom-property definitions inside `:root` and `@media print`, checked against the same token list, applied whole or not at all. It is refreshed with **Get latest styling**, and the Status page shows which file was used and at which revision. [`examples/own-styling-synthetic`](../examples/own-styling-synthetic) is a working example.

What it cannot do: name a web address or a different repository, add selectors or rules, import anything, load a font or an image, or change the Textus name and mark. In a private repository read with the reader's own token, the styling file is read with that token like the documents. A report served by the protected server does not use a project styling file yet. If the address names an approved theme after the brand, the approved theme is used and the project's file is not read.

Which tokens exist, what a theme may contain, and what is not built yet (theme-supplied logos and fonts, pinning a theme in a snapshot) are in [the token contract](architecture/TOKEN-CONTRACT.md) and [the token inventory](architecture/TOKEN-INVENTORY.md). The two themes shipped, `clinic-warm` and `ledger-cool`, are fictional test themes.

## Professional report theme

The `professional-report` theme is a neutral professional publication style, not a replacement for the official Helix Note identity. It defines 72 existing public Forma and Folio tokens only: white paper-like surfaces, restrained slate/teal accents, an editorial serif heading face, readable sans-serif body text, a moderated heading scale and Letter print geometry. No new Textus tokens, component rules, remote fonts or external stylesheets are introduced.

- [Runtime theme file](../themes/professional-report/variables.css)
- [Open the complete synthetic corpus with this theme](https://textus.echelonfoundry.com/#/report?gh=kemiller2002%2Ftextus&ref=main&dir=examples%2Fordinary-markdown-synthetic&brand=helix-note%40professional-report&title=Professional%20report%20preview)

For a configured report, set `report.brand: helix-note@professional-report`. For a public directory address, set `brand=helix-note%40professional-report`. Use **Report status → Get latest styling** to reload revisions without fetching Markdown or rebuilding the shell.

The existing brand defaults and regression fixtures remain unchanged. All 72 distinct token names were checked against the current generated inventory; visual and print acceptance of this specific theme still needs a browser run (desktop, mobile and complete PDF). Forma remains the screen design system, with existing Textus publication-specific composition CSS and Folio for print. This theme does not certify the elimination of all custom composition rules.

## Adding a brand

A brand needs an approved Forma brand stylesheet. Everything else is identity text.

1. **Forma brand stylesheet.** The brand must exist in the pinned Forma release as `dist/brands/<scope>.css`, defining `--forma-*` tokens under `[data-forma-brand="<scope>"]`. If it does not, it is added to Forma (the `design-system` repository) and released there first; Textus does not carry private token values.
2. **Ship the stylesheet.** In `tools/build-site.sh`, copy it into `vendor/forma/brands/` beside the existing `example-harbor.css` line, and add its `<link>` in `web/index.html`.
3. **Ship an approved mark, if there is one.** Copy the file from the Echelon theme release (`echelon-theme/logos/<name>/`) into `brand-assets/<name>/` in the same script. Only marks listed in the design-system logo catalogue may be used. With no approved mark, set `Mark = None`; the wordmark is text.
4. **Register the identity** in `src/Textus.Core/Brand.fs`:

   ```fsharp
   let northwind =
       { Id = "northwind"                       // what a report or address names
         FormaBrand = Some "northwind"          // the data-forma-brand scope
         Name = "Northwind"                     // wordmark text
         Descriptor = "Inspection report"
         Mark = None
         MarkLabel = None
         FooterText = Some "Northwind Inspection Services" }

   let registry = [ helixNote; harbor; textus; northwind ]
   ```

5. **Test it.** Add the identifier to the brand cases in `tests/Textus.Tests` (unknown brands must still fall back to `textus` with a `brand-unknown` diagnostic) and run the browser suite: the contrast checks (axe) and the print tests run under every registered brand used by a fixture.

A report then selects it with `brand: northwind` in `textus.report.yaml`, with `&brand=northwind` in its address, or from the **Brand** list on the home page.

## What a brand may not do

- Load a stylesheet, font or image from a report source or from another origin. The content security policy allows styles and fonts from the site itself only.
- Change document content, order, headings or metadata.
- Grant access. Brand is presentation; the same report under another brand is subject to the same authorization.
