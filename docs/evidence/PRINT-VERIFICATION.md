# Print verification

Run by `tests/browser/print.spec.mjs` in CI (Chromium, the real WebAssembly build). Each test opens a print view, waits for "Ready to print", activates the print control, produces the PDF with the page's own print CSS, and then **reads the PDF back** with poppler (`pdfinfo`, `pdftotext -layout`, `pdftotext -bbox`, `pdfimages`). Nothing is concluded from the DOM alone. If poppler is absent the tests fail; they do not skip.

## Two fixtures

| Fixture | Purpose | Result |
|---|---|---|
| `examples/helix-note-synthetic` (a required exhibit is missing) | Formal print must be **blocked**, for the whole report and for any selection that references the missing asset | Blocked, with the missing path named (`reader.spec` S09; engine S08b) |
| `examples/ordinary-markdown-synthetic` (complete: 9 documents, 3 images, 1 PDF attachment) | Print must **succeed** and be complete | Verified, below |

## The complete report

`complete-report.json`: 9 documents, 19 pages, US Letter (612 × 792 pt), 3 embedded images, PDF produced in about 0.2 s.

| Check | How | Result |
|---|---|---|
| Branded title page | page 1 text: title, subtitle, brand name, organization; no "INCOMPLETE" | pass |
| Table of contents | "Contents" precedes the first document and lists all nine titles in order | pass |
| Every document, once, in order | one phrase unique to each body; positions strictly increasing; each occurs exactly once | pass |
| Headings and original text | six headings, German and CJK text | pass |
| Large table | all 80 numbered rows found; header repeats on each page (visual) | pass |
| Figures and captions | 3 images embedded; three caption texts | pass |
| Footnotes | three footnote texts including a two-paragraph footnote | pass |
| Source references | "Source register", five source paths, a 40-character commit | pass |
| Unsupported syntax stays visible | Mermaid source and `<details>` appear as text | pass |
| Page numbering | no number on the cover; "Page 2 of 19" … "Page 19 of 19" | pass |
| Clipped text | no word within 0.25 in of either page edge | pass |
| Blank pages | none | pass |

Several selected documents (3 documents, 8 pages, 2 images: only those documents, in order) and one document alone (4 pages, with its footnotes and source line) pass the same kinds of check.

## Long reports

Generated reports, each document carrying a unique marker so an omission is detectable:

| Documents | Pages | PDF time | Size | Markers missing | Pages ending in a heading |
|---:|---:|---:|---:|---:|---:|
| 12 | 51 | 0.2 s | 238 KiB | 0 | 0 |
| 25 | 104 | 0.4 s | 392 KiB | 0 | 0 |
| 50 | 205 | 0.7 s | 688 KiB | 0 | 0 |

## Visual inspection

Pages 1 to 8 of the complete report were rendered and looked at: [complete-report-pages-1-8.png](print/complete-report-pages-1-8.png). The cover, contents, document openers with "Document n of 9" and the source line, the repeating table header, and the figure with its caption are as intended; margins are even and nothing collides with the page number. One thing a person may want changed: the contents page lists titles without page numbers (see limits).

## Renderer limits, as measured

- Page numbers come from CSS page-margin boxes, which Chromium supports. Firefox and Safari do not; there the pages print without numbers and the print view says so. Not tested in those browsers.
- The contents page has no page numbers and there are no running headers: Folio 0.4.3 provides neither (U-002, U-006) and Textus does not implement a pagination engine (TXT-024).
- PDF output is the browser's and is not byte-for-byte deterministic (TXT-025).
- Printing was verified up to 205 pages. Loading time, not printing, limits larger reports (see [PERFORMANCE.md](PERFORMANCE.md)).
