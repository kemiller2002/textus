# Textus evaluation

Generated 2026-12-14T03:03:25.347Z by `tools/evaluate.mjs` against `site-dist` (Chromium 153.0.8010.12).

## Readiness: NOT READY FOR PRODUCTION

54 of 95 P0 requirements are met. 20 have work outstanding in this repository (TXT-004, TXT-020, TXT-029, TXT-037, TXT-038, TXT-070, TXT-071, TXT-074, TXT-075, TXT-076, TXT-077, TXT-081, TXT-084, TXT-085, TXT-086, TXT-089, TXT-094, TXT-095, TXT-096, TXT-097); 21 wait on an owner action or an upstream release (TXT-002, TXT-018, TXT-032, TXT-033, TXT-044, TXT-045, TXT-059, TXT-064, TXT-067, TXT-078, TXT-079, TXT-080, TXT-082, TXT-083, TXT-088, TXT-090, TXT-091, TXT-092, TXT-093, TXT-098, TXT-119).

A category's score is the lower of what was measured and the share of its P0 requirements that are met (a requirement that is partly built and tested but not accepted counts half; a planned or wholly blocked one counts nothing). Requirement status comes from [`readiness.json`](../../implementation/readiness.json).

| Category | Status | Score | Measured | P0 met | Open |
|---|---|---:|---:|---:|---|
| Functional completeness | incomplete | 74 | 100 | 25/42 | TXT-004, TXT-029, TXT-037, TXT-038, TXT-070, TXT-076, TXT-077, TXT-080, TXT-082, TXT-084, TXT-085, TXT-086, TXT-089, TXT-092, TXT-093, TXT-097, TXT-098 |
| Document fidelity | incomplete | 91 | 100 | 9/11 | TXT-064, TXT-071 |
| Visual presentation | incomplete | 89 | 100 | 7/9 | TXT-059, TXT-096 |
| Print quality | verified | 100 | 100 | 4/4 | — |
| Runtime performance | incomplete | 80 | 100 | 3/5 | TXT-094, TXT-095 |
| Accessibility | incomplete | 50 | 100 | 0/1 | TXT-020 |
| Security | incomplete | 58 | 100 | 4/12 | TXT-002, TXT-033, TXT-045, TXT-067, TXT-075, TXT-083, TXT-091, TXT-119 |
| Deployment readiness | blocked | 33 | 100 | 0/6 | TXT-018, TXT-032, TXT-044, TXT-078, TXT-079, TXT-088 |
| Operational usability | incomplete | 60 | — | 2/5 | TXT-074, TXT-081, TXT-090 |

### Open P0 requirements

| ID | Gate | What is missing | Next action |
|---|---|---|---|
| TXT-004 | unmet | Recursive discovery and truncated-tree honesty are tested. Glob include/exclude filters do not exist; filtering is per document. | Add include/exclude globs to the configuration, or revise the requirement. |
| TXT-029 | unmet | Manifest records revision, blobs, configuration and versions. It does not record asset hashes, required/optional status or omissions, and there is no validation of a manifest against a later view. | Add asset digests and omissions to the manifest; add manifest validation. |
| TXT-037 | unmet | Unit, scenario, server, browser, accessibility and print tests run in CI on Chromium. No Firefox or WebKit run; no deployment smoke test because nothing is deployed. | Add Firefox/WebKit projects; smoke test after B-004. |
| TXT-038 | unmet | Limen 0.9.1, Forma 1.6.0, Folio 0.4.3, Fides 0.3.0 pinned by checksum. Forma 1.6.0 is not in the echelon-registry set (which registers 1.3.1), and Textus has no conditor.json, ros.json or registry entry. | Register Textus and Forma 1.6.0 in echelon-registry, or record an owner exception. |
| TXT-070 | unmet | Automatic recursive discovery, a top-level-only option, .md/.markdown in any case, and default exclusions (hidden paths, tooling directories, agent and contributor files) with the reason for each shown in report status. Explicit lists exist separately. Missing: hybrid discovery with overrides, glob filters, per-document overrides, and a way to re-include an excluded file. | Add a `discover:` section to the configuration (globs, depth, overrides). |
| TXT-076 | unmet | Empty directories, unknown refs, missing directories, truncated listings (warned) and rate limits are handled and tested; work is bounded to four requests in flight. Missing: symbolic links are treated as documents, submodules are silently absent, a truncated listing does not block formal print, and directories beyond about 250 documents load too slowly (see PERFORMANCE.md). | Carry file mode in the listing; block formal print on a truncated listing; make search and status incremental. |
| TXT-077 | unmet | Discovery is a pure function of a listing, independent of GitHub. There is no local directory import and no documented provider contract. | Local directory selection through limen.files; document the provider contract. |
| TXT-080 | blocked | A public directory report opens directly from its link, with brand and view preserved, with no deployment in either repository. Opaque identifiers for protected directories do not exist. | Protected deployment (B-001, B-002, B-007). |
| TXT-082 | blocked | No registry exists. Keys need durable server-side state, which needs the approved host. | Owner chooses the durable store and host (B-001). |
| TXT-084 | unmet | "Get latest" re-resolves the moving ref regardless of cache age, re-reads the configuration or re-discovers the directory, and switches coherently; unchanged documents are reused from the blob cache; nothing is redeployed or written. It sits in the page footer of every report view, which is not prominent. | Move the action into the report header. |
| TXT-085 | unmet | No per-file "Get latest file". "Try again" retries failed retrieval at the pinned revision. | Implement targeted refresh and its result states. |
| TXT-086 | unmet | The resolved commit and last-checked time are shown, and a refresh reports changed, unchanged or failed; outdated answers are ignored. Missing: last successful refresh as a separate time, per-file blob information, cancel, and a stale warning that persists after a failed check. | Extend the revision panel. |
| TXT-089 | unmet | Direct public mode works with no registry and no database, and no report needs a rebuild. Registered mode does not exist. | Design and build the registry once a durable store is approved. |
| TXT-092 | blocked | No registry record or store. | Owner chooses the durable store. |
| TXT-093 | blocked | The direct-mode equivalent exists (resolve commit, discover, build navigation, load the requested document first). Nothing resolves a key. | Registry. |
| TXT-097 | unmet | A living report offers "Open this revision as a fixed snapshot": a separate address pinned to the commit shown, which keeps its documents and order when the source moves. The manifest records commit, configuration, ordered documents and versions but not asset hashes, and no registry configuration version exists. | Asset digests in the manifest; registry version when the registry exists. |
| TXT-098 | blocked | No programmatic contract. Helix Note today produces Typst PDFs from its database and no Markdown (see HELIX-NOTE-INTEGRATION.md). | Registry and host; Helix Note Markdown export. |
| TXT-064 | blocked | Public reports: images, captions, labelled originals, missing assets visible. Protected reports: an <img> cannot carry a bearer token and Fides 0.3.0 has no resource session, so authenticated images cannot load. | Decide the authenticated-asset design (TXT-119); upstream Fides request U-004. |
| TXT-071 | unmet | Natural numeric path order, README/index first in its directory, a total stable order, and identities from full relative paths. Explicit order works through a configuration file. Missing: order overrides from document metadata. | Decide which metadata key orders documents; implement and test. |
| TXT-059 | blocked | No approved Helix Note mark exists: the design-system logo catalog approves only echelon-foundry and signal. The report shows the name as text. | Owner approves a mark and brand manifest (B-003). |
| TXT-096 | unmet | The same directory opens under different trusted brands by link, with no content copied, and brand does not leak between reports (S10/S11). Independent keys and access policies need the registry. | Registry. |
| TXT-094 | unmet | Parsed documents are cached by blob and parser version in memory (public only), so changing brand or order does not re-fetch unchanged Markdown. Manifest and composition are not cached separately, the cache is unbounded with no eviction, and configuration and content revisions are not tracked separately. | Bound the cache; separate caches. |
| TXT-095 | unmet | Manual Get latest and revalidation on navigation after 300 seconds (configurable). No periodic check while a report is simply being read, no visibility or backoff handling, no per-file refresh. | Periodic check through limen.schedule. |
| TXT-020 | unmet | Automated axe and keyboard tests pass. No manual screen-reader or VoiceOver pass has been recorded, which WCAG 2.2 AA conformance requires. | Manual assistive-technology review on a real device. |
| TXT-002 | blocked | Public repositories work. Private repositories: server tested, but the browser cannot sign in (B-007) and nothing is hosted (B-001, B-002). | Wire Fides.Client into the shell; owner provides host and GitHub App. |
| TXT-033 | blocked | Server authorization tested on every route. The browser shell sends no bearer token, so no reader can sign in (B-007). Not deployed. | Fides.Client sign-in in the shell; hosting (B-001). |
| TXT-045 | blocked | Server-side leak tests pass, including the asset admission fix (SR-001, TXT-075). Cannot be confirmed end to end without a deployment. | After B-001/B-002/B-007. |
| TXT-067 | blocked | Server routes deny by default. Not usable end to end (B-001, B-002, B-007). | As TXT-033. |
| TXT-075 | unmet | The protected server authorizes every listing, document and asset request and no longer serves a file merely because it is under the report root (SR-001). It still admits any servable file under a declared `assetRoots` directory, which is a declared prefix rather than a resolved reference, and it has no directory discovery at all. | Server-side directory discovery; admit only assets declared or referenced by an included document. |
| TXT-083 | blocked | The server reads private repositories only through a GitHub App installation token minted server-side; no token is accepted from or sent to the browser, a URL, a configuration or a log. There is no registry to associate a credential with a report key. | B-002; registry. |
| TXT-091 | blocked | The server policy distinguishes readers per publication and resource kind. There are no manager or administrator roles and no management operations to authorize. | Registry and host. |
| TXT-119 | blocked | Authenticated retrieval of images and attachments in protected reports. | Design decision plus Fides resource session (U-004, B-008). |
| TXT-018 | blocked | Hash routes, reload, back/forward tested under /textus/ locally. Never exercised on the real Pages origin. | Owner enables Pages (B-004); then run the live smoke test. |
| TXT-032 | blocked | Workflow builds and tests the shell; the deploy step fails because Pages is not enabled. | Owner: Settings > Pages > Source: GitHub Actions, then re-run 'Deploy public shell to GitHub Pages' (B-004). |
| TXT-044 | blocked | One ASP.NET Core process, no database. No approved host exists for it. | Owner chooses a host (B-001). |
| TXT-078 | blocked | A one-step quickstart is documented (MAKING-A-REPORT.md) and the phone workflow is tested against the built shell. There is no deployed example to run, and no protected directory example. | Owner enables Pages (B-004). |
| TXT-079 | blocked | Any public owner/repository/ref/directory is read at runtime and the shell artifact contains no report content (the Pages build rejects Markdown and YAML). Not demonstrated against a repository other than this one, because no separate synthetic content repository exists. | Owner creates or authorizes a public synthetic content repository (B-011). |
| TXT-088 | blocked | Nothing has been verified against real GitHub or against two external repositories; all evidence is from provider doubles. | B-004, B-011. |
| TXT-074 | unmet | Public directory reports have shareable, reloadable links, and the derived configuration can be copied and reads back identically. Missing: import of a saved configuration from the device, any remembered list of reports, and opaque identifiers for private reports (needs the protected deployment). | Download/import through limen.files; remembered reports in registered mode. |
| TXT-081 | unmet | The home form takes an address or repository, branch (default: the provider's default branch) and brand, and opens the report without code or deployment. There is no report key and nothing is saved. | Registered mode (TXT-089). |
| TXT-090 | blocked | No administration interface. | Registry and host (B-001). |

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
| firstContentfulPaintMs | 232 |
| engineReadyMs | 2456 |
| coverMs | 2943 |
| allDocumentsMs | 3645 |
| uncompressedCoverMs | 5783 |
| highLatencyCoverMs | 2272 |
| unthrottledEngineMs | 595 |
| startupPlaceholderShown | true |

No findings.

## Payload (100)

Bytes the site itself serves for a cold report open, raw and gzip-estimated (GitHub Pages compresses text), and the largest files.

| Metric | Value |
|---|---|
| requests | 61 |
| rawKiB | 5877 |
| gzipKiB | 2389 |
| frameworkGzipKiB | 2145 |
| cssGzipKiB | 91 |
| fontGzipKiB | 110 |
| largest | `["_framework/dotnet.native.ne8ry7lqd5.wasm 487 KiB gz","_framework/System.Private.CoreLib.c66ix3ks8g.wasm 478 KiB gz","_framework/Limen.Contract.yb4hkdleci.wasm 246 KiB gz","_framework/Textus.Core.cs616s63hd.wasm 150 KiB gz","_framework/FSharp.Core.hrndrkddef.wasm 149 KiB gz","_framework/System.Text.RegularExpressions.bf0n6rknzm.wasm 116 KiB gz"]` |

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
| documentSwitchP50Ms | 30 |
| documentSwitchMaxMs | 40 |
| combinedSwitchMs | 79 |
| samples | `[40,27,39,29,23,30]` |

No findings.

## Scale (60 documents) (100)

A generated report of 60 long documents (8 sections, a 30-row table each, about 1.7 MB of Markdown): time to load everything, to switch documents once loaded, and to open the combined view; and the size of the page it produces.

| Metric | Value |
|---|---|
| markdownKiB | 1414 |
| coverMs | 1365 |
| allDocumentsMs | 5039 |
| documentSwitchMedianMs | 72 |
| documentSwitchSamples | `[72,60,81,60]` |
| combinedViewMs | 1102 |
| combinedDomNodes | 14789 |
| combinedToDocumentMs | 72 |
| jsHeapMiB | 10 |

No findings.

## Full-text search (100)

Search across the whole report from a direct address: time until every document has been searched, time to answer a new query once loaded, whether coverage is stated, and whether a result leads to the matching section.

| Metric | Value |
|---|---|
| allDocumentsSearchedMs | 1636 |
| queryMs | 60 |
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
| pdfMs | 46 |
| visibleChromeElements | 0 |

No findings.

## Print of a complete report (100)

The complete nine-document report printed to PDF by Chromium and read back with pdftotext: every document present once and in order, cover, contents, source register and page numbering present, nothing within 0.25 in of the page edge.

| Metric | Value |
|---|---|
| documents | 9 |
| pdfPages | 19 |
| pdfKiB | 293 |
| pdfMs | 176 |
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
