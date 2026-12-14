# Visual design review

Reviewed 2026-12-14 from the screenshots the browser tests write on every CI run (`docs/evidence/screenshots/`), the PDF pages rendered by the print tests (`docs/evidence/print/complete-report-pages-1-8.png`), and the real-GitHub runs (`docs/evidence/real-github/`). All captures are Chromium; phone captures are Chromium at the iPhone 13 viewport, not Safari (see TXT-037).

The question asked of each screen: would a person handed this as a professional report accept it as one?

## Before and after

"Before" is the checkpoint the review started from; "after" is the current build.

| Screen | Before | After |
|---|---|---|
| Report cover, desktop | [before](screenshots/before/01-cover-helixnote.png) | [after](screenshots/01-cover-helixnote.png) |
| Document on a phone | [before](screenshots/before/06-iphone-findings.png) | [after](screenshots/06-iphone-findings.png) |

New screens with no earlier counterpart: [search results](screenshots/10-search-results.png), [search on a phone](screenshots/11-iphone-search.png), [directory report on a phone](screenshots/12-iphone-directory-report.png), and three covers rendered from real GitHub directories.

## Findings

| ID | Where | Finding | Outcome |
|---|---|---|---|
| V-01 | Cover | Organization and report date were a run of unstyled stacked lines: the markup used Forma's key-value list class without the row wrapper Forma's layout expects, so no layout applied. | **Fixed.** Rows use Forma's own key-value pattern: label column, value column, hairline rule. Visible in the after capture. |
| V-02 | Phone, tables | In a five-column findings table on a 390-pixel screen the narrow ID column wraps "F-1" onto two lines. The table scrolls sideways as intended and no content is lost. | **Open, minor.** The cure belongs in Forma's responsive table (a minimum width for short first columns), not in a Textus override. |
| V-03 | Tables with attachments | The "(PDF, original)" label after an attachment link sat raised beside a link whose own text had been squeezed onto two lines ("Exhibit" / "A"). | **Fixed.** In a narrow cell the label drops below the link text as one unit ("Exhibit A" / "(PDF, original)") instead of splitting it. |
| V-04 | Header, Helix Note brand | The Echelon Foundry parent mark sits directly beside the "HelixNote" wordmark and can be read as a Helix Note logo. | **Open, blocked** (B-003). No Helix Note mark is approved, and inventing one is not permitted. The accessible name of the mark is "Echelon Foundry", and the footer states the relationship in words. |
| V-05 | Phone, header | On a phone the header wraps to three rows (view switch, Search, Print, then the report title) and takes roughly a third of the first screen. | **Open.** Candidate: collapse Search and Print into the existing navigation disclosure below 30rem. Left unchanged in this pass because it alters the tested phone workflow. |
| V-06 | Search form, phone | The search field and button had lost the field's bottom border where a Textus rule overrode Forma's search layout. | **Fixed.** The override was removed; Forma's own layout applies. |
| V-07 | Footer | "Check for updates" appeared on pinned reports where it could never do anything. | **Fixed.** The button is "Get latest", shown only on reports that follow a branch; a pinned report says it is a fixed snapshot. |
| V-08 | Generated reports | A directory report's title is the bare directory name in lower case ("requirements"). It is honest, and labelled as generated, but plain. | **Open, by design.** The title can be set in the address or a configuration file; Textus does not invent one. |

## What holds up

- **Typography and measure.** Body text holds a readable measure on desktop, tablet and phone; headings use the brand's display face; nothing overflows horizontally at 320 pixels (tested).
- **Brand separation.** The same report under Helix Note and Example Harbor differs in palette and type and in nothing else ([Helix Note](screenshots/01-cover-helixnote.png), [Example Harbor](screenshots/04-cover-harbor.png)).
- **Print.** Cover, contents, numbered document openers, tables with repeated header rows, captioned figures and a source register; pages 1 to 8 of the complete report were inspected by eye as well as by text extraction.
- **States.** Loading, partial, blocked-print and failure states are designed, not default browser output ([print blocked](screenshots/05-print-blocked.png)).

## Not reviewed

Safari and Firefox rendering; dark mode (Textus ships one scheme per brand); and assistive-technology presentation, which needs a person (B-010).
