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

## Upstream gaps

| ID | Package | Gap | Textus workaround |
|---|---|---|---|
| U-001 | Limen 0.9.1 | No nested/rich content projection | Governed adapter (D-002) |
| U-002 | Folio 0.4.3 | No P1 page-number adapter | `@page` margin boxes (D-003) |
| ~~U-003~~ | Folio 0.4.3 | **Withdrawn.** This row said `@page { size: var(--ef-print-page-size) }` is ignored by browsers. Measured with `tools/evaluate.mjs` and `pdfinfo`, Chromium applies both `size` and `margin` from custom properties (Letter, 0.7 in). Other engines are untested. | — |
