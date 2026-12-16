# Making a report

For an author with a phone and a GitHub repository. No terminal, no build, no configuration file.

Textus is at **https://textus.echelonfoundry.com/**. The steps below are tested in CI at an iPhone 13 viewport (`tests/browser/directory.spec.mjs`) and were checked on that address against real GitHub (`tools/verify-real-github.mjs --site`). Public repositories need nothing. A private repository of your own can be read by entering a GitHub token (see below); private reports for other readers are not available yet.

## The short version

1. Put your Markdown files in a directory of a **public** GitHub repository. Images go beside them or in a subdirectory, and are referenced with ordinary relative links (`![Caption](images/plan.png)`).
2. In GitHub, open that directory and copy the address from the browser (for example `https://github.com/your-name/your-repository/tree/main/reports/site-visit`).
3. Open Textus, paste the address into **Repository or directory address**, choose a **Brand**, and press **Open as a report**.

That is the whole procedure. Every `.md` and `.markdown` file in the directory and its subdirectories is in the report.

## What you get

- **A cover** with the report title, a contents list, and the exact revision being shown.
- **Each document on its own page**, with its outline and previous/next navigation.
- **Complete report**: every document in one continuous page.
- **Search** across every document.
- **Print or save as PDF**: the complete report, the documents you select, or one document. On an iPhone, the print sheet's share button saves a PDF.
- **Report status**: what was found, what was left out and why, and anything that could not be loaded.

## Sharing it

The address in the browser *is* the report. Copy it and send it; whoever opens it sees the same documents under the same brand. Nothing is uploaded or stored by Textus.

Two kinds of address exist, and the footer of every page says which one you have:

| Kind | What it does | How to get it |
|---|---|---|
| Living | Follows the branch. Readers see new and changed files after **Get latest**, or automatically when they move between pages more than five minutes after the last check. | The default. |
| Fixed snapshot | Pinned to one commit. It never changes, even when the files do. | **Report status → Open this revision as a fixed snapshot**, then copy that address. |

## Changing the report

Edit, add or delete Markdown files in GitHub (the GitHub mobile app or website is enough) and commit. Then press **Get latest** in the report. No one has to rebuild or redeploy anything.

Styling is separate from content. If the report uses a theme (see [Branding](BRANDING.md#themes-changing-styling-without-a-deployment)), editing the theme file and pressing **Get latest styling** on the Status page changes how the report looks without fetching any document; **Get latest all** checks both.

## Order and titles

- Documents are ordered by path, with numbers read as numbers: `2-site.md` comes before `10-summary.md`. A `README.md` or `index.md` comes first within its directory.
- To control the order, number the file names (`01-summary.md`, `02-findings.md`), or list the documents in a project file (below).
- A document's title is its `title:` front matter if it has one, otherwise its first heading, otherwise its file name.
- The report title is the directory name. To set a different one, add `&title=Your%20title` to the address, or use a project file (below).

## Images and files elsewhere in the repository

A document can point at an image, attachment or another document anywhere in the same repository, not only inside the directory you opened: `![Photo](../../photos/site.png)` works. Textus cannot confirm from the directory listing that such a file exists, so its "open original" link says "(unverified)". A path cannot leave the repository.

## Tables

A table does not need blank lines around it. It may start on the line straight after a paragraph, heading or list item, sit inside a list item or a block quote, and be followed directly by a line of text. Textus shows it as a table in each case.

One difference from GitHub: a line of text straight after the last row is shown as a paragraph under the table. GitHub would put it in the table as a one-cell row.

A table inside an indented or fenced code block stays code. A table whose rows are all on one line of the file is not a table, here or on GitHub: each row needs its own line.

## What is left out

Hidden files and directories (names starting with a dot), tooling and build directories (`node_modules`, `bin`, `obj`, `dist`, `build`, `target`, `vendor`), and files written for contributors rather than readers (`AGENTS.md`, `CLAUDE.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `LICENSE.md`) are not treated as report documents. **Report status** lists every file left out and the reason. Leaving a file out is a presentation choice, not a security control: in a public repository everything is public.

## Choosing individual files instead

Press **Choose documents** instead of **Open as a report** to tick the files you want and put them in order. The resulting address carries the selection.

## A project file: saying which files, in which order

Put a file named `textus.report.yaml` directly in the directory. When Textus opens that directory it reads the file and shows exactly the documents it lists, in the order it lists them, instead of working the list out from file names. This is the way to set the order explicitly.

```yaml
version: 1
report:
  id: lot-14
  title: Damp Investigation, Lot 14
  brand: helix-note
  visibility: public
source:
  provider: github
  owner: your-name
  repository: your-repository
  ref: main
  root: reports/lot-14
documents:
  - path: summary.md
  - path: site/notes.md
    title: Site notes
  - path: appendix.md
```

- `documents` is the order readers see. A `title` is optional; without one the document's own title is used. A Markdown file that is not listed is not part of the report.
- You do not have to write the file by hand: open the directory, then **Report status → Keep this report → Copy configuration** gives a file that reproduces what you see. Reorder the `documents` lines and commit it.
- The file says what the report contains. Where it is read from is always the address that was opened, so a project file cannot point a report at a different repository, branch or directory. A brand or title given in the address still applies.
- Only a file directly in the opened directory counts; one in a subdirectory is ignored unless that subdirectory is what you open.
- The file never contains a password, token or key, and Textus refuses one that tries to.
- A directory without the file works as before: every Markdown document, in file-name order.

### What print includes

A printed report is the report alone: cover, contents and the documents. It does not print the "Document 4 of 9" counter shown on screen, the name of each source file, a source register, the repository revision or software versions. Those stay available on screen under **Report status and sources**.

To have them printed as well (a "Source:" line under each document, the revision on the cover and a source register at the end), add this to the project file:

```yaml
print:
  preserveSourceReferences: true
```

### White-label reports: your logo and footer, no Textus name

The PDF is the client's document. To put a logo on the cover and a line at the foot of the pages, add to the project file:

```yaml
report:
  title: Orchard Lane Drainage Review
  organization: Example Fieldworks
  logo: branding/logo.png
  theme: branding/variables.css
print:
  footer: Example Fieldworks · Prepared for the residents' group · Confidential
```

- `logo` is a PNG, JPEG, GIF, WebP or AVIF image in the same repository, relative to the report's directory (`../shared/logo.png` works). SVG is not accepted. Use an image at least 300 pixels tall so it prints sharply; it is printed 0.75 inch high.
- `footer` is one line of plain text, up to 200 characters. It is printed at the foot of every page after the cover, on the left, opposite the page number. The cover does not carry it unless you add `footerOnCover: true` under `print`. Page-margin text is printed by Chromium-based browsers (Chrome, Edge); Firefox and Safari print neither the footer line nor page numbers.
- Leave `brand` out. With no brand, the cover shows your logo (or, without a logo, the `organization` name) and nothing else identifies the software. The word "Textus" does not appear in the PDF or in the report's pages; it stays only in the application's header.
- With a logo, the logo stands alone on the cover, so the image should include the organization's name if you want it shown there.
- A report read from a private repository with a token shows its logo and images too: they are read with the token and kept in the tab's memory. Each image may be up to 8 MB; large reports with many photographs use correspondingly more memory.
- Not yet available: fonts loaded from a file, a running header at the top of every page, and SVG logos.
- [`examples/own-styling-synthetic`](../examples/own-styling-synthetic) has all three: logo, styling file and footer.

### Giving a report its own styling

A project file can name a styling file, so each report can carry its own colours, typefaces, reading width and print page:

```yaml
report:
  title: Damp Investigation, Lot 14
  theme: branding/variables.css
```

- The path is relative to the report's directory. It may point elsewhere in the same repository, for example `../shared/brand.css`, so several reports share one file. It cannot name a web address or another repository.
- The file contains variable definitions and nothing else. The format, with an example, is in [Branding a report](BRANDING.md#a-report-with-its-own-styling-file). If anything in it is not allowed, none of it is applied, the report shows in the built-in styling, and **Report status → Styling** lists what is wrong.
- After editing the styling file, press **Get latest styling** on the Status page; documents are not read again.
- If the address names an approved theme (`&brand=helix-note@clinic-warm`), that theme is used instead of the project's file.
- A complete example to copy is in [`examples/own-styling-synthetic`](../examples/own-styling-synthetic).

## Reading a private repository of your own

This is a stopgap for the person who owns the repository, until sign-in exists. It does not let you share a private report with anyone else.

1. On GitHub: **Settings → Developer settings → Personal access tokens → Fine-grained tokens → Generate new token**. Choose **Only select repositories** and pick the one repository. Under **Repository permissions** set **Contents** to **Read-only**. Give it a short expiry. Grant nothing else.
2. On the Textus opening page, under **Private repositories**, paste the token and press **Use token in this tab**.
3. Paste the repository or directory address above it and press **Open as a report**.

What to expect:

- The token stays in that tab's memory. It is not stored, not put in the address, and sent only to `api.github.com`. Reloading or closing the tab forgets it, and you enter it again. **Forget token** removes it at once, with everything read with it.
- An address you copy does not contain the token. Someone else opening it sees "not found" unless they enter a token of their own that can read the repository. The address does name the repository and path.
- Images and attachments in a private repository are not shown.
- Do not use a token with wider access than one repository, read-only. If a token may have leaked, revoke it on GitHub.

This was tested against a stand-in for GitHub (`tests/browser/token.spec.mjs`), not with a real token. The security limits are in [SECURITY-REVIEW.md](implementation/SECURITY-REVIEW.md) (SR-011).

## Limits you should know

- **Private reports for other readers are not available**, until a protected server is hosted and sign-in is deployed (blockers B-001, B-002, B-007). Do not put private, medical, legal or client material in a public repository to make it readable.
- **GitHub allows 60 anonymous requests an hour** from one network address. Opening a report costs two; documents and images do not count. A busy shared network can still run out, and Textus says so when it does.
- **About 250 documents** is the practical ceiling today. A 60-document report is fully loaded in about six seconds; 250 takes about 46 seconds; 1,000 does not finish (see [performance](evidence/PERFORMANCE.md)).
- **Mermaid diagrams and mathematics** are shown as their source text, not drawn.
- **Page numbers in the PDF** appear in Chromium-based browsers. Safari and Firefox print the same content without the running page number, and the print view says so.


### An index that is the report

A Markdown file can be the authority for what a report contains. Open it by putting its path in the address:

```
#/report?gh=OWNER/REPO&ref=main&index=reports/case/INDEX.md
```

- The report is the Markdown files the index links, in the order it links them. Nothing else in the directory is included: not the index, not a draft, not an exhibit page the index leaves out.
- Links are read relative to the index's own directory, at the same revision as the index. A link written twice counts once, at its first position.
- A link outside the index's directory, or one that cannot be read as a path, is left out and reported on the Status page. A linked file that does not exist is shown as missing in the report and blocks complete print output.
- The report's title is the index's first heading.
- A project file can name the index instead of listing documents: put `index: INDEX.md` at the top level of `textus.report.yaml` and leave `documents` out. The project file then gives the title, logo, styling file and footer line, and the index gives the documents and their order. Open the directory as usual.
- File names in the index that are not links are not read.
- [`examples/indexed-report-synthetic`](../examples/indexed-report-synthetic) is a worked example with a cover, two section dividers and an exhibit.

### Authored page layouts

Optional front matter:

```yaml
---
page_type: section_divider
section: "B"
title: Executive Summary
branding: helixnote
---
```

For a narrative immediately after that divider, use page_type: narrative and show_title: false. Mark the first authored cover as page_type: cover. Textus reads metadata separately from document content, retains the original heading and uses metadata in its screen and Folio print projections. Set the ordered document list explicitly in the report configuration to avoid including indexes, retired drafts and unrelated files. Presentation variables use the normal Textus token contract.

## Tables and exhibit registers in print

Long text in a table cell wraps instead of running off the sheet. A page whose
front matter says `page_type: exhibit_register` prints its three-column table
with fixed column widths (20% / 52% / 28%), set by the tokens
`--tx-register-col-1`, `-2` and `-3`. Any other three-column table can be given
widths through `--tx-table-three-col-1`, `-2` and `-3` in a report stylesheet;
they default to `auto`. Figures on `photographic_exhibit` and
`document_exhibit` pages are not split across pages.

## Two columns per page

A page prints its text in two columns when its front matter says so:

```markdown
---
columns: 2
---
# Findings
```

To set every ordinary (narrative) page of a report in two columns, add
`columns: 2` under `print` in `textus.report.yaml`; a page can go back to one
with `columns: 1`. Covers, section dividers, exhibit pages, registers,
contents and back pages are always one column. The document's title, tables,
figures, code blocks and notes keep the full page width; the text between them
flows in the columns. The space between columns is `--tx-print-column-gap`.
Chromium-based browsers (Chrome, Edge) are the checked route for the PDF.
