# Making a report

For an author with a phone and a GitHub repository. No terminal, no build, no configuration file.

Until the owner enables GitHub Pages (blocker B-004) there is no public address to open. The steps below are exercised in CI against the built site at an iPhone 13 viewport (`tests/browser/directory.spec.mjs`), and against real GitHub by `tools/verify-real-github.mjs`. When Pages is enabled the address will be `https://kemiller2002.github.io/textus/`.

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
- To control the order, number the file names (`01-summary.md`, `02-findings.md`).
- A document's title is its `title:` front matter if it has one, otherwise its first heading, otherwise its file name.
- The report title is the directory name. To set a different one, add `&title=Your%20title` to the address, or use a configuration file (below).

## What is left out

Hidden files and directories (names starting with a dot), tooling and build directories (`node_modules`, `bin`, `obj`, `dist`, `build`, `target`, `vendor`), and files written for contributors rather than readers (`AGENTS.md`, `CLAUDE.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `LICENSE.md`) are not treated as report documents. **Report status** lists every file left out and the reason. Leaving a file out is a presentation choice, not a security control: in a public repository everything is public.

## Choosing individual files instead

Press **Choose documents** instead of **Open as a report** to tick the files you want and put them in order. The resulting address carries the selection.

## Keeping a configuration (optional)

**Report status → Keep this report → Copy configuration** gives a `textus.report.yaml` that reproduces the report. Commit it to the directory to fix the title, subtitle, order, required images and brand for everyone; the report then opens from the configuration instead of discovery. The configuration never contains a password, token or key, and Textus refuses a configuration that tries to.

## Limits you should know

- **Public repositories only**, until a protected server is hosted and sign-in is deployed (blockers B-001, B-002, B-007). Do not put private, medical, legal or client material in a public repository to make it readable.
- **GitHub allows 60 anonymous requests an hour** from one network address. Opening a report costs two; documents and images do not count. A busy shared network can still run out, and Textus says so when it does.
- **About 250 documents** is the practical ceiling today. A 60-document report is fully loaded in about six seconds; 250 takes about 46 seconds; 1,000 does not finish (see [performance](evidence/PERFORMANCE.md)).
- **Mermaid diagrams and mathematics** are shown as their source text, not drawn.
- **Page numbers in the PDF** appear in Chromium-based browsers. Safari and Firefox print the same content without the running page number, and the print view says so.
