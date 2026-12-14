# Real-GitHub verification

Run 2026-12-14T02:57:57.342Z by `tools/verify-real-github.mjs` against the built shell, with no provider double:
the browser read api.github.com and raw.githubusercontent.com directly and anonymously.

## owner-documents

A directory of ordinary project documents on the default branch, pasted as a GitHub address.

- Source: `kemiller2002/textus`, ref `main`, directory `docs/requirements`
- Commit GitHub reported: `933bf1e87338059ddc145a94755efbd1dfdd8d47`; Markdown files GitHub lists: 5
- Report visible after 1478 ms; 7 requests to GitHub in the whole run, 2 of them to the rate-limited API
- PDF: 24 pages, 7160 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 5 listed, 5 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002%2Ftextus&ref=main&dir=docs%2Frequirements&brand=textus |
| the commit shown is the one GitHub reports | pass | Revision 933bf1e (latest on main) |
| the combined view holds every document once | pass | 5 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "directory" reads the real documents | pass | 0 result elements |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 5 document(s), all content loaded. |
| the PDF has pages and text | pass | 24 pages, 7160 words |
| only GET requests reached GitHub | pass | 7 requests, 0 not GET |

## branch-with-slash

A nested synthetic corpus on a branch whose name contains a slash, so the address is ambiguous until GitHub is asked.

- Source: `kemiller2002/textus`, ref `claude/dreamy-bohr-0vv1ib`, directory `examples/ordinary-markdown-synthetic`
- Commit GitHub reported: `286780a41e2a4aa1329ba7e9a9b6b677e6f11422`; Markdown files GitHub lists: 9

| Check | Result | Detail |
|---|---|---|
| the run completed | FAIL | locator.waitFor: Timeout 45000ms exceeded. |

## default-branch-link

A report link that names no branch, so the provider's default branch is used.

- Source: `kemiller2002/textus`, ref `(default branch)`, directory `docs/implementation`
- Commit GitHub reported: `933bf1e87338059ddc145a94755efbd1dfdd8d47`; Markdown files GitHub lists: 5
- Report visible after 1304 ms; 7 requests to GitHub in the whole run, 2 of them to the rate-limited API
- PDF: 21 pages, 4205 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 5 listed, 5 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002/textus&dir=docs%2Fimplementation&brand=textus |
| the commit shown is the one GitHub reports | pass | Revision 933bf1e (latest on HEAD) |
| the combined view holds every document once | pass | 5 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "blocker" reads the real documents | pass | 0 result elements |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 5 document(s), all content loaded. |
| the PDF has pages and text | pass | 21 pages, 4205 words |
| only GET requests reached GitHub | pass | 7 requests, 0 not GET |

