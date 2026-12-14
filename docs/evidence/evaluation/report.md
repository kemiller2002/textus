# Textus evaluation

Generated 2026-12-14T02:30:31.999Z by `tools/evaluate.mjs` against `site-dist` (Chromium 153.0.8010.12).

## Readiness: NOT READY FOR PRODUCTION

50 of 67 P0 requirements are met. 7 have work outstanding in this repository (TXT-004, TXT-009, TXT-020, TXT-029, TXT-037, TXT-038, TXT-071); 10 wait on an owner action or an upstream release (TXT-002, TXT-018, TXT-032, TXT-033, TXT-044, TXT-045, TXT-059, TXT-064, TXT-067, TXT-072).

A category's score is the lower of what was measured and the share of its P0 requirements that are met (a requirement that is partly built and tested but not accepted counts half; a planned or wholly blocked one counts nothing). Requirement status comes from [`readiness.json`](../../implementation/readiness.json).

| Category | Status | Score | Measured | P0 met | Open |
|---|---|---:|---:|---:|---|
| Functional completeness | incomplete | 92 | 100 | 20/24 | TXT-004, TXT-029, TXT-037, TXT-038 |
| Document fidelity | blocked | 95 | 100 | 10/11 | TXT-064 |
| Visual presentation | blocked | 94 | 100 | 7/8 | TXT-059 |
| Print quality | verified | 100 | 100 | 4/4 | — |
| Runtime performance | incomplete | 83 | 100 | 2/3 | TXT-009 |
| Accessibility | incomplete | 50 | 100 | 0/1 | TXT-020 |
| Security | blocked | 70 | 100 | 5/10 | TXT-002, TXT-033, TXT-045, TXT-067, TXT-072 |
| Deployment readiness | blocked | 33 | 100 | 0/3 | TXT-018, TXT-032, TXT-044 |
| Operational usability | incomplete | 83 | — | 2/3 | TXT-071 |

### Open P0 requirements

| ID | Gate | What is missing | Next action |
|---|---|---|---|
| TXT-004 | unmet | Recursive discovery and truncated-tree honesty are tested. Glob include/exclude filters do not exist; filtering is per document. | Add include/exclude globs to the configuration, or revise the requirement. |
| TXT-029 | unmet | Manifest records revision, blobs, configuration and versions. It does not record asset hashes, required/optional status or omissions, and there is no validation of a manifest against a later view. | Add asset digests and omissions to the manifest; add manifest validation. |
| TXT-037 | unmet | Unit, scenario, server, browser, accessibility and print tests run in CI on Chromium. No Firefox or WebKit run; no deployment smoke test because nothing is deployed. | Add Firefox/WebKit projects; smoke test after B-004. |
| TXT-038 | unmet | Limen 0.9.1, Forma 1.6.0, Folio 0.4.3, Fides 0.3.0 pinned by checksum. Forma 1.6.0 is not in the echelon-registry set (which registers 1.3.1), and Textus has no conditor.json, ros.json or registry entry. | Register Textus and Forma 1.6.0 in echelon-registry, or record an owner exception. |
| TXT-064 | blocked | Public reports: images, captions, labelled originals, missing assets visible. Protected reports: an <img> cannot carry a bearer token and Fides 0.3.0 has no resource session, so authenticated images cannot load. | Decide the authenticated-asset design (TXT-072); upstream Fides request U-003. |
| TXT-059 | blocked | No approved Helix Note mark exists: the design-system logo catalog approves only echelon-foundry and signal. The report shows the name as text. | Owner approves a mark and brand manifest (B-003). |
| TXT-009 | unmet | Cache by blob and parser version works. cacheDurationSeconds is parsed but nothing revalidates on navigation after the TTL; only manual refresh does. | Revalidate the ref on navigation once the TTL has elapsed. |
| TXT-020 | unmet | Automated axe and keyboard tests pass. No manual screen-reader or VoiceOver pass has been recorded, which WCAG 2.2 AA conformance requires. | Manual assistive-technology review on a real device. |
| TXT-002 | blocked | Public repositories work. Private repositories: server tested, but the browser cannot sign in (B-007) and nothing is hosted (B-001, B-002). | Wire Fides.Client into the shell; owner provides host and GitHub App. |
| TXT-033 | blocked | Server authorization tested on every route. The browser shell sends no bearer token, so no reader can sign in (B-007). Not deployed. | Fides.Client sign-in in the shell; hosting (B-001). |
| TXT-045 | blocked | Server-side leak tests pass, including the asset-root fix (SR-001). Cannot be confirmed end to end without a deployment. | After B-001/B-002/B-007. |
| TXT-067 | blocked | Server routes deny by default. Not usable end to end (B-001, B-002, B-007). | As TXT-033. |
| TXT-072 | blocked | Authenticated retrieval of images and attachments in protected reports. | Design decision plus Fides resource session (U-003). |
| TXT-018 | blocked | Hash routes, reload, back/forward tested under /textus/ locally. Never exercised on the real Pages origin. | Owner enables Pages (B-004); then run the live smoke test. |
| TXT-032 | blocked | Workflow builds and tests the shell; the deploy step fails because Pages is not enabled. | Owner: Settings > Pages > Source: GitHub Actions, then re-run 'Deploy public shell to GitHub Pages' (B-004). |
| TXT-044 | blocked | One ASP.NET Core process, no database. No approved host exists for it. | Owner chooses a host (B-001). |
| TXT-071 | unmet | The report definition can be copied as YAML and reads back unchanged. There is no file download or import from the device, and the round trip is not yet exercised in a browser test. | Download and import through limen.files v1. |

## Measured quality of what is built

Mean of the check scores: 100/100 — 0 fail, 0 warn, 1 blocked, 3 info. This number describes the built shell reading synthetic reports in Chromium. It is not a readiness score.

| Check | Category | Score | Findings |
|---|---|---:|---|
| Startup and loading | performance | 100 | — |
| Payload | performance | 100 | — |
| GitHub request budget | performance | 100 | — |
| Accessibility (axe, WCAG 2.2 AA) | accessibility | 100 | — |
| Responsive layout | visual | 100 | — |
| Navigation responsiveness | performance | 100 | — |
| Scale (60 documents) | performance | 100 | — |
| Full-text search | functional | 100 | — |
| Content integrity | fidelity | 100 | — |
| Document fidelity (ordinary Markdown) | fidelity | 100 | — |
| Runtime hygiene | security | 100 | — |
| Print (Folio) | print | 100 | — |
| Print of a complete report | print | 100 | — |
| Keyboard | accessibility | 100 | — |
| Brand hygiene (static) | visual | 100 | — |
| Live public deployment | deployment | 100 | 1 |

## Startup and loading (100)

Cold starts of the cover. Budgets apply to the realistic case: gzip in transit (as a CDN serves it) on a 10 Mbit/s, 40 ms connection. Also measured: the same connection with no compression (worst case), a 150 ms round-trip connection (exposes request waterfalls) and no throttling (runtime start-up cost alone).

| Metric | Value |
|---|---|
| firstContentfulPaintMs | 248 |
| engineReadyMs | 2465 |
| coverMs | 2925 |
| allDocumentsMs | 3615 |
| uncompressedCoverMs | 5798 |
| highLatencyCoverMs | 2495 |
| unthrottledEngineMs | 619 |
| startupPlaceholderShown | true |

No findings.

## Payload (100)

Bytes the site itself serves for a cold report open, raw and gzip-estimated (GitHub Pages compresses text), and the largest files.

| Metric | Value |
|---|---|
| requests | 61 |
| rawKiB | 5848 |
| gzipKiB | 2377 |
| frameworkGzipKiB | 2132 |
| cssGzipKiB | 91 |
| fontGzipKiB | 110 |
| largest | `["_framework/dotnet.native.ne8ry7lqd5.wasm 487 KiB gz","_framework/System.Private.CoreLib.c66ix3ks8g.wasm 478 KiB gz","_framework/Limen.Contract.yb4hkdleci.wasm 246 KiB gz","_framework/FSharp.Core.2ypmu03z8c.wasm 148 KiB gz","_framework/Textus.Core.pq5y1cs8yh.wasm 143 KiB gz","_framework/System.Text.RegularExpressions.c16m0qhm7l.wasm 116 KiB gz"]` |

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
| documentSwitchP50Ms | 33 |
| documentSwitchMaxMs | 44 |
| combinedSwitchMs | 73 |
| samples | `[44,25,37,33,23,25]` |

No findings.

## Scale (60 documents) (100)

A generated report of 60 long documents (8 sections, a 30-row table each, about 1.7 MB of Markdown): time to load everything, to switch documents once loaded, and to open the combined view; and the size of the page it produces.

| Metric | Value |
|---|---|
| markdownKiB | 1414 |
| coverMs | 1352 |
| allDocumentsMs | 4629 |
| documentSwitchMedianMs | 55 |
| documentSwitchSamples | `[65,53,55,52]` |
| combinedViewMs | 1007 |
| combinedDomNodes | 14789 |
| combinedToDocumentMs | 66 |
| jsHeapMiB | 10 |

No findings.

## Full-text search (100)

Search across the whole report from a direct address: time until every document has been searched, time to answer a new query once loaded, whether coverage is stated, and whether a result leads to the matching section.

| Metric | Value |
|---|---|
| allDocumentsSearchedMs | 1194 |
| queryMs | 66 |
| hits | 3 |
| highlighted | 3 |
| landedOnMatchingDocument | true |
| localStorageKeys | 0 |
| sessionStorageKeys | 0 |

No findings.

## Content integrity (100)

In the combined view: unique ids, every in-page link has a target, images have text alternatives, new-window links are isolated, and the projection stays semantic (no inline styles).

| Metric | Value |
|---|---|
| elementsWithIds | 48 |
| inPageLinks | 1 |
| routeLinks | 62 |
| headingLevelSkips | 0 |

No findings.

## Document fidelity (ordinary Markdown) (100)

Nine documents that were not written for Textus (research notes, a clinical-style summary, API reference, legal summary, long table, Unicode names, legacy formatting), shown as one combined report. Every word of five letters or more in the Markdown sources must appear in the rendered report; every document must appear once; ids must be unique.

| Metric | Value |
|---|---|
| documents | 9 |
| sectionsRendered | 9 |
| sourceWordsChecked | 1033 |
| wordsMissing | 0 |
| duplicateIds | 0 |
| brokenImages | 0 |
| tableRows | 89 |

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
| pdfKiB | 306 |
| pdfMs | 49 |
| visibleChromeElements | 0 |

No findings.

## Print of a complete report (100)

The complete nine-document report printed to PDF by Chromium and read back with pdftotext: every document present once and in order, cover, contents, source register and page numbering present, nothing within 0.25 in of the page edge.

| Metric | Value |
|---|---|
| documents | 9 |
| pdfPages | 19 |
| pdfKiB | 293 |
| pdfMs | 160 |
| documentsMissing | 0 |
| inOrder | true |
| blankPages | 0 |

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

## Live public deployment (100)

Whether the public shell is actually being served at https://kemiller2002.github.io/textus/. This check reads the live address; it does not deploy anything. If the address cannot be reached from where the evaluation runs, the result is recorded as not verified rather than as a pass.

| Metric | Value |
|---|---|
| url | https://kemiller2002.github.io/textus/ |
| httpStatus | 404 |
| servesTextusShell | false |

- **blocked** The public shell is not deployed: the Pages address returns 404. The owner must enable GitHub Pages (Settings > Pages > Source: GitHub Actions) and re-run the deploy workflow (B-004).
