# Textus evaluation

Generated 2026-12-14T00:24:13.099Z by `tools/evaluate.mjs` against `site-dist` (Chromium 158.0.8127.88).

**Overall score: 100/100** — 0 fail, 0 warn, 3 info.

| Check | Score | Findings |
|---|---:|---|
| Startup and loading | 100 | — |
| Payload | 100 | — |
| GitHub request budget | 100 | — |
| Accessibility (axe, WCAG 2.2 AA) | 100 | — |
| Responsive layout | 100 | — |
| Navigation responsiveness | 100 | — |
| Scale (60 documents) | 100 | — |
| Content integrity | 100 | — |
| Runtime hygiene | 100 | — |
| Print (Folio) | 100 | — |
| Keyboard | 100 | — |
| Brand hygiene (static) | 100 | — |

## Startup and loading (100)

Cold starts of the cover. Budgets apply to the realistic case: gzip in transit (as a CDN serves it) on a 10 Mbit/s, 40 ms connection. Also measured: the same connection with no compression (worst case), a 150 ms round-trip connection (exposes request waterfalls) and no throttling (runtime start-up cost alone).

| Metric | Value |
|---|---|
| firstContentfulPaintMs | 212 |
| engineReadyMs | 2406 |
| coverMs | 2831 |
| allDocumentsMs | 3513 |
| uncompressedCoverMs | 5419 |
| highLatencyCoverMs | 2330 |
| unthrottledEngineMs | 465 |
| startupPlaceholderShown | true |

No findings.

## Payload (100)

Bytes the site itself serves for a cold report open, raw and gzip-estimated (GitHub Pages compresses text), and the largest files.

| Metric | Value |
|---|---|
| requests | 61 |
| rawKiB | 5754 |
| gzipKiB | 2336 |
| frameworkGzipKiB | 2092 |
| cssGzipKiB | 91 |
| fontGzipKiB | 110 |
| largest | `["_framework/dotnet.native.5ljpe9yevl.wasm 487 KiB gz","_framework/System.Private.CoreLib.2oqly5n69n.wasm 461 KiB gz","_framework/Limen.Contract.yb4hkdleci.wasm 246 KiB gz","_framework/FSharp.Core.u7k3oli3o9.wasm 145 KiB gz","_framework/Textus.Core.53d2r8ann0.wasm 126 KiB gz","_framework/System.Text.RegularExpressions.c16m0qhm7l.wasm 116 KiB gz"]` |

- **info** 61 requests; with HTTP/2 the waterfall depth matters more than the count (see startup at 150 ms round trips)

## GitHub request budget (100)

Requests to GitHub for opening a report, moving between views and refreshing. Unauthenticated readers get 60 API calls an hour, so API calls are the scarce resource.

| Metric | Value |
|---|---|
| openApiCalls | 2 |
| openRawFetches | 7 |
| viewSwitchApiCalls | 0 |
| viewSwitchRawFetches | 2 |
| reloadApiCalls | 2 |
| reloadRawFetches | 7 |

- **info** 2 images or attachments loaded when first shown — floor-plan.png; photo-ceiling-stain.png
- **info** Reload re-downloads 7 files: nothing persists across page loads (by design for privacy; public reports could use the HTTP cache)

## Accessibility (axe, WCAG 2.2 AA) (100)

axe-core with WCAG 2.0–2.2 A/AA rules on every view, plus best practices reported as warnings.

| Metric | Value |
|---|---|
| viewsChecked | 14 |
| wcagViolations | 0 |
| bestPracticeIssues | 0 |

No findings.

## Responsive layout (100)

Horizontal overflow and elements wider than the viewport at five widths, and WCAG 2.2 target size (24×24 CSS px) on touch widths.

| Metric | Value |
|---|---|
| combinations | 30 |
| overflowing | 0 |
| smallTargetViews | 0 |

No findings.

## Navigation responsiveness (100)

Time from activating a contents link or the next-document control to the new document heading being on screen, once the report is loaded.

| Metric | Value |
|---|---|
| documentSwitchP50Ms | 32 |
| documentSwitchMaxMs | 37 |
| combinedSwitchMs | 50 |
| samples | `[37,23,31,32,33,29]` |

No findings.

## Scale (60 documents) (100)

A generated report of 60 long documents (8 sections, a 30-row table each, about 1.7 MB of Markdown): time to load everything, to switch documents once loaded, and to open the combined view; and the size of the page it produces.

| Metric | Value |
|---|---|
| markdownKiB | 1414 |
| coverMs | 982 |
| allDocumentsMs | 3368 |
| documentSwitchMedianMs | 40 |
| documentSwitchSamples | `[52,40,37,36]` |
| combinedViewMs | 734 |
| combinedDomNodes | 14786 |
| combinedToDocumentMs | 48 |
| jsHeapMiB | 10 |

No findings.

## Content integrity (100)

In the combined view: unique ids, every in-page link has a target, images have text alternatives, new-window links are isolated, and the projection stays semantic (no inline styles).

| Metric | Value |
|---|---|
| elementsWithIds | 48 |
| inPageLinks | 1 |
| routeLinks | 60 |
| headingLevelSkips | 0 |

No findings.

## Runtime hygiene (100)

Console errors and warnings, uncaught exceptions, Content-Security-Policy violations and failed requests across every view.

| Metric | Value |
|---|---|
| consoleMessages | 0 |
| pageErrors | 0 |
| cspViolations | 0 |
| failedRequests | 0 |
| ownErrors | 0 |

No findings.

## Print (Folio) (100)

Formal print of the incomplete fixture report must be blocked. The Findings document printed to PDF by Chromium: interface chrome hidden, no text past the page margins (measured in the PDF with pdftotext), page count and time to produce.

| Metric | Value |
|---|---|
| completeReportBlocked | true |
| pdfPages | 4 |
| pageSizePt | 612×792 |
| leftMarginPt | 50 |
| rightMarginPt | 50 |
| pdfKiB | 304 |
| pdfMs | 47 |
| visibleChromeElements | 0 |

No findings.

## Keyboard (100)

The first Tab reaches a skip link that moves focus to the main content, and focus is visible.

| Metric | Value |
|---|---|
| firstFocus | Skip to content |
| focusIndicator | true |
| skipLandsInMain | true |

No findings.

## Brand hygiene (static) (100)

Textus CSS uses Forma/Folio tokens, not literal colours or font names, so a brand change needs no CSS change. F# view code emits no inline styles.

| Metric | Value |
|---|---|
| stylesheets | 4 |
| literalValues | 0 |
| inlineStyleSites | 0 |

No findings.
