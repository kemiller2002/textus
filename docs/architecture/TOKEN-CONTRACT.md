# Token contract

Contract version 1. Applies to Forma 1.6.0 (`--forma-*`), Folio 0.4.3 (`--ef-print-*`) and the Textus token layer (`--tx-*`). Requirements: TXT-099 to TXT-116 in [VARIABLE-DRIVEN-STYLING.md](../requirements/VARIABLE-DRIVEN-STYLING.md).

Every visual value in Textus is a CSS custom property. This document says who owns each token, where a literal may be written, in what order definitions win, what a runtime theme may contain, and what is not yet built. The list of tokens is generated: [TOKEN-INVENTORY.md](TOKEN-INVENTORY.md).

## Ownership

| Layer | Tokens | Owner | Where the literals are |
|---|---|---|---|
| Screen design system | `--forma-*` (417) | Forma, pinned release | `web/vendor/forma` (copied from the package at build) |
| Print design system | `--ef-print-*` (113) | Folio, pinned release | `web/vendor/folio` |
| Publication-specific decisions | `--tx-*` (84) | Textus | `web/styles/tokens.css` only |
| Forma to Folio bridge | sets `--ef-print-*` from `--forma-*` | Textus | `web/styles/folio-theme-adapter.css` (references only, no literals) |
| Runtime theme | any of the above | The theme's author | `variables.css` in the approved theme source |

A `--tx-*` token exists only where the pinned Forma or Folio release has no public token for the decision: the width of the navigation rail, the size of the cover title in print, the inset of the document-boundary rule. When upstream gains an equivalent, the Textus token becomes a reference to it and then disappears.

Textus component rules (`textus.css`, `print-preview.css`, `print.css`) contain no literal visual value and no literal `var()` fallback. F# emits elements, classes, ids, accessibility attributes and brand and theme identifiers; it emits no `style` attribute and makes no decision on a brand's name.

## What is checked, and how

`tools/token-hygiene.mjs` runs in CI and in the evaluation. It parses every Textus-owned stylesheet with PostCSS and fails on:

- a literal in any declaration outside the token layer, including numbers in shorthands, colours, font names, and literal fallbacks inside `var()`;
- a `style` attribute, `<style>` element or remote stylesheet in HTML;
- style injection in scripts (`.style.`, `cssText`, `insertRule`, `setProperty`, `adoptedStyleSheets`) outside the fenced theme capability;
- colour, font or dimension literals and `style` attributes in F# view code.

`--self-test` injects each kind of violation and fails if any goes undetected. The exception list is `tools/token-hygiene.config.json`: structural properties (`display`, `position`, `grid-template-areas`, break rules and the like), structural values (`0`, `100%`, `1fr`, `auto`, `none`), and three breakpoints, which CSS cannot read from a custom property in a media query. The `exceptions` array for individual declarations is empty. Vendored Forma and Folio code is not scanned; it is third-party and pinned by checksum.

A static scan does not prove that tokens take effect. That is tested in a browser: `tests/browser/theme.spec.mjs` applies two themes to one unchanged report and asserts computed styles on screen and the page size, margins and text position of the printed PDF.

## Cascade order

Later wins.

1. Forma and Folio defaults.
2. The trusted brand (`data-forma-brand` on the report root, mirrored to the document root).
3. The Textus token layer and the Folio adapter (`:root, .tx-app`).
4. The validated runtime theme (`:root, .tx-app`, one constructed stylesheet, after all linked stylesheets).
5. Within the theme, `@media print` and `@media screen` blocks over unconditioned ones.

Component rules only consume tokens. Neither a brand nor a theme can add a selector or replace a rule.

## Scope

Tokens are declared on the document root and on the report root (`.tx-app`). Page margin boxes (`@page`) resolve custom properties from the document root only, which is why the adapter mirrors the brand to the root and a theme writes to both. A page-number token set only on an inner element would not reach the page footer.

One report is on screen at a time. The theme stylesheet is emptied whenever the route has no theme, so a theme does not follow the reader to another report or to the home page; `ThemeTests` "a report without a theme carries none, and a theme does not leak into the next report" checks the engine; the browser test "a report without a theme, and a theme that does not exist, use the built-in styling" checks the computed styles.

## Brands and themes

A **brand** is a trusted identity built into the shell: a Forma brand, a name, and optionally an approved mark. Adding one is a change to `Core/Brand.fs` and a deployment. Textus does not invent a mark; a brand without an approved one shows its name as text.

A **theme** is a file of token values retrieved at run time. Adding or editing one needs no Textus build. A report names a theme after its brand:

```yaml
report:
  brand: helix-note@clinic-warm
```

or, for a directory report, `&brand=helix-note@clinic-warm` in its address. The part after `@` is a key, not a location: it selects `themes/<key>/variables.css` in the approved theme source. A reader can choose among approved themes by address but cannot point Textus at any other file, repository or URL. A report with no theme key uses its brand's built-in styling.

### The approved theme source

`Theme.approvedSource` in `Core/Theme.fs`: currently the `themes` directory of this repository's default branch. It is the one compiled-in fact about themes. Moving it to a dedicated repository is a one-line change and an owner decision (blocker B-013). A per-report theme repository, chosen by a manager in settings (TXT-109), needs the publication registry, which does not exist yet (B-012).

### Theme file format

`variables.css` contains only:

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

- Blocks: `:root { }`, optionally inside `@media print { }` or `@media screen { }`. Comments are allowed. Nothing else is: no other selector, no `@import`, `@font-face`, `@supports` or nested rule.
- Names: only tokens in the inventory. An unknown name is an error, not a warning, so a misspelt token cannot silently do nothing.
- Values: at most 200 characters from a restricted character set; no `url()`, `image()` or `expression()`; functions limited to `var`, `calc`, `min`, `max`, `clamp` and the colour functions; `var()` may refer only to inventory tokens; colour tokens must hold a colour; dimension tokens must hold a number no greater than 2000.
- No token defined twice in one medium; no reference cycles; at most 400 definitions and 64 KB.

Any one error refuses the whole file. A theme is never applied in part.

### Trust boundary

The theme is fetched separately from content, from the theme source, at a resolved commit. It is parsed in F# (`Theme.parse`) as data into (token, value, medium) triples. Only the triples leave the engine. The browser adapter re-checks each name and medium and sets each value with `CSSStyleDeclaration.setProperty` on a rule of one constructed stylesheet; a value the browser's own parser rejects is dropped and cannot close the rule or start another. The content security policy is unchanged (`style-src 'self'`): no inline style, no `<style>` element, no remote stylesheet. Markdown, front matter and report configuration cannot carry token values at all.

### Refresh

Styling state is separate from content state. The status page shows the theme's key, revision, when it was checked, and one of: current, changed, unchanged, invalid, unavailable.

| Action | Fetches | Does not fetch |
|---|---|---|
| Get latest (report) | content revision, changed documents | theme |
| Get latest styling | theme revision; the theme file if the revision changed | any document |
| Get latest all | both, reported separately | |

An invalid or unreachable newer theme leaves the last valid theme applied and says so. Print waits for the first theme check as it waits for content, and when the named theme could not be used the print toolbar says which styling the print has. If no valid theme has ever been loaded, the brand's built-in styling is used and the reason is shown.

## Fallbacks

| Condition | Behaviour |
|---|---|
| Unknown brand | Neutral Textus brand, with a diagnostic naming the trusted brands |
| Unknown or malformed theme key | Brand's built-in styling; status "unavailable" |
| Theme file invalid | Last valid theme, or brand's built-in styling; diagnostics listed |
| Theme source unreachable | Last valid theme, or brand's built-in styling; status "unavailable" |
| A value the browser rejects | That one token keeps its previous value in the cascade |

## Not yet built

Stated so that nothing here is read as more than it is.

- **Theme manifests and assets** (TXT-110, TXT-113): only the standalone `variables.css` form exists. There is no `theme.yaml`, no separate screen and print files, and no theme-supplied logo or font. Fonts must already be available to the browser.
- **Manager-chosen theme repository** (TXT-109, TXT-114): needs the registry (B-012).
- **Unauthorized as a distinct status** (TXT-113): public sources only; a refused request shows as unavailable.
- **Snapshot theme pinning** (TXT-115): a fixed snapshot pins content; its theme still follows the theme source. Pinning needs care: GitHub serves a commit of any fork through the parent repository's address, so a theme revision taken from a link must be shown to belong to the approved source before it is used.
- **Get latest file** (TXT-085, TXT-112): not built.
- **Type checking is by token name**, from the suffix conventions of the pinned releases, not from a typed schema published upstream. A wrong-typed value that passes is still inert: the browser ignores it at the point of use.
- **Forma's own literals** (U-010): Forma 1.6.0 hard-codes many font sizes inside its components, so a theme rescales reading text, headings and spacing but not every control label. Textus cannot fix this without cloning Forma, which TXT-099 forbids.
- **Reading width** (U-011): a theme can narrow the reading width; widening it past the layout's reading column has no effect.
- **Breakpoints** are literals in media queries (CSS has no variable form). They are listed in the hygiene configuration.
- **WebKit and Firefox**: computed-style assertions run where the cross-browser job runs; PDF assertions are Chromium only, because only Chromium can produce a PDF under automation.
