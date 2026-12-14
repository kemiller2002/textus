# Implementation decisions

| ID | Decision | Reason | Revisit when |
|---|---|---|---|
| D-001 | Routing is a small pure F# module (`App/Route.fs`) using hash routes. | GitHub Pages has no server rewrites; hash routes make direct links and reload work without a 404 fallback. | Limen ships a routing contract suited to hash routes. |
| D-002 | The view is projected as an allowlisted node tree to one governed Limen adapter, `textus.document` v1 (`web/tree-adapter.js`). | Limen 0.9.1 has no nested rich-content projection primitive (U-001). The adapter only materializes nodes from a fixed tag/attribute allowlist and reports clicks, submits and changes back as data; all decisions stay in F#. | Limen adds a document projection capability; the adapter is then deleted. |
| D-003 | Running page numbers come from `@page` margin boxes in `web/styles/print.css`. | Folio 0.4.3 marks page numbers as a renderer capability with no shipped P1 adapter (U-002). Chromium supports margin boxes; other browsers omit them and the print view says so. | Folio ships a page-number adapter. |
| D-004 | Assets listed in the report configuration are required unless `required: false`. | Failing safe: a missing exhibit must block formal print rather than pass silently. | — |
| D-005 | Markdown nesting is bounded (inline 12, block 10); deeper content is shown as text with a diagnostic. | Hostile input caused a stack overflow in WASM. Content is never dropped, only flattened and flagged. | — |
| D-006 | Brand is selected by id from a trusted registry (`Core/Brand.fs`) and applied through `data-forma-brand`; Folio reads Forma tokens through `folio-theme-adapter.css`. | One brand definition drives screen and print; no colours, fonts or spacing appear in generated markup. | Folio publishes its own Forma token bridge. |
| D-007 | Public sessions cache parsed documents by blob SHA plus parser version in memory only; protected sessions never cache. | Cross-user and persistent-storage leaks are impossible by construction. | Protected backend adds per-user server cache. |
| D-008 | Report visibility defaults to private. | Conservative defaults (TXT-041). A public report must say so. | — |
| D-009 | Search is an in-memory index built in the browser from the documents the session has loaded (`Core/Search.fs`). Nothing is written to storage, no index is published, and no external service is used. | Meets TXT-019 with no infrastructure and no way for protected text to reach a public index. Bounded: 200-character queries, 8 terms, 50 results. | A report is too large to load in full (see PERFORMANCE.md). |
| D-010 | Derived document ids that collide across different paths are qualified by their folders (`construction-site-a-notes`); explicit ids are never altered. | A positional suffix (`notes-2`) changed when the list was reordered, breaking shared links (TXT-071). | — |
| D-011 | `assetRoots` in the report configuration declares which directories hold the report's images and attachments. With none declared, only files listed under `assets` are served by a protected deployment. | Closes SR-001: file type and location under the report root are not evidence that a file belongs to the report. | — |
| D-012 | The evaluation separates measured quality from readiness, and readiness is computed from `readiness.json`. `IMPLEMENTATION-REGISTER.md` is generated from the same file and CI fails if they differ. | A single mean of twelve checks produced "100/100" while P0 requirements were unbuilt and nothing was deployed. | — |
| D-013 | A report is kept as its configuration text (`ReportConfig.toYaml`), committed beside the documents or stored anywhere the author likes. | No database (TXT-044); the configuration carries no credential and round-trips exactly. | Limen file download/import is wired (TXT-074). |
| D-014 | A document that opens with a heading is titled by that heading whatever its level; otherwise by its first level-1 heading. | Ordinary notes often start at `##`; a later `#` deep in the text was being taken as the title. | — |
| D-015 | A living report revalidates its source when the reader navigates after `refresh.cacheDurationSeconds` (default 300; 0 disables). | TXT-009 required it; only manual refresh existed. | — |
| D-016 | The .NET SDK was not installed in the review environment; GitHub Actions compiled and ran every F# and server test, and the built site was downloaded from CI for local browser work. | The environment's policy refused the SDK install; it was not worked around. | — |
| D-017 | Revision lookup treats GitHub's 422 ("No commit found for SHA") as "not found", and both provider doubles answer 422 for an unknown ref. | Real GitHub does not answer 404 there. With 404 assumed, a directory address on a branch whose name contains a slash failed against the real provider while every test passed. | — |
| D-018 | Directory discovery is a pure function from a listing to a report configuration (`Core/Discovery.fs`); a directory report is an ordinary report from that point on. | Navigation, combined view, search, print and validation need no second implementation, and discovery is testable without a provider. | A registry (TXT-082) names such reports by key. |
| D-019 | Firefox and WebKit run in a separate CI job that reports and does not gate. PDF-reading tests are skipped there and shown as skipped. | A gating job that had never been green would block every change; a hidden one would be forgotten. TXT-037 stays unmet until the job is green and required. | The cross-browser job passes on two consecutive runs. |

## Upstream gaps

| ID | Package | Gap | Textus workaround |
|---|---|---|---|
| U-001 | Limen 0.9.1 | No nested/rich content projection | Governed adapter (D-002) |
| U-002 | Folio 0.4.3 | No P1 page-number adapter | `@page` margin boxes (D-003) |
| ~~U-003~~ | Folio 0.4.3 | **Withdrawn.** This row said `@page { size: var(--ef-print-page-size) }` is ignored by browsers. Measured with `tools/evaluate.mjs` and `pdfinfo`, Chromium applies both `size` and `margin` from custom properties (Letter, 0.7 in). Other engines are untested. | — |
| U-004 | Fides 0.3.0 | No resource session for sub-resources (`<img>`, downloads); bearer token only | None yet; protected assets are blocked (B-008, TXT-101) |
| U-005 | Folio 0.4.3 | No Forma token bridge: 117 `--ef-print-*` properties, none derived from Forma | `web/styles/folio-theme-adapter.css` maps the 11 Textus needs (D-006) |
| U-006 | Folio 0.4.3 | No running headers or footers | Page counter only (D-003); running headers are not provided |
| U-007 | Forma 1.6.0 | No search-results or highlighted-match pattern | `.tx-search__*` in `web/styles/textus.css`, tokens only; the search field itself is Forma's `forma-search` |

The upstream repositories were re-checked on 2026-12-14: Limen 0.9.1, Forma 1.6.0, Folio 0.4.3, Fides 0.3.0 and the Echelon theme 1.1.3 are each the latest release tag, so no upgrade was available and U-001, U-002 and D-002, D-003, D-006 stand.
