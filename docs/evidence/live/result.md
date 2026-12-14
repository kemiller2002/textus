# Real-GitHub verification

Run 2026-12-14T12:44:39.662Z by `tools/verify-real-github.mjs` against the built shell, with no provider double:
the browser read api.github.com and raw.githubusercontent.com directly and anonymously.

## owner-documents

A directory of ordinary project documents on the default branch, pasted as a GitHub address.

- Source: `kemiller2002/textus`, ref `main`, directory `docs/requirements`
- Commit GitHub reported: `0ac9c40ad6d44838b1d31d4910da62f5cda9c187`; Markdown files GitHub lists: 6
- Report visible after 1823 ms; 8 requests to GitHub in the whole run, 2 of them to the rate-limited API
- PDF: 32 pages, 9647 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 6 listed, 6 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002%2Ftextus&ref=main&dir=docs%2Frequirements&brand=textus |
| the commit shown is the one GitHub reports | pass | Revision 0ac9c40 (latest on main) |
| the combined view holds every document once | pass | 6 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "directory" finds matches in the real documents | pass | 18 matches shown; All 6 documents were searched. |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 6 document(s), all content loaded. |
| the PDF has pages and text | pass | 32 pages, 9647 words |
| only GET requests reached GitHub | pass | 8 requests, 0 not GET |

## branch-with-slash

A nested synthetic corpus on a branch whose name contains a slash, so the address is ambiguous until GitHub is asked.

- Source: `kemiller2002/textus`, ref `claude/dreamy-bohr-0vv1ib`, directory `examples/ordinary-markdown-synthetic`
- Commit GitHub reported: `681e7fee38196eadfa3bcccb5c7e2863afd355db`; Markdown files GitHub lists: 9
- Report visible after 1813 ms; 15 requests to GitHub in the whole run, 3 of them to the rate-limited API
- PDF: 19 pages, 3452 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 9 listed, 9 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002%2Ftextus&ref=claude%2Fdreamy-bohr-0vv1ib&dir=examples%2Fordinary-markdown-synthetic&brand=example-harbor |
| the commit shown is the one GitHub reports | pass | Revision 681e7fe (latest on claude/dreamy-bohr-0vv1ib) |
| the combined view holds every document once | pass | 9 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "gateway" finds matches in the real documents | pass | 5 matches shown; All 9 documents were searched. |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 9 document(s), all content loaded. |
| the PDF has pages and text | pass | 19 pages, 3452 words |
| only GET requests reached GitHub | pass | 15 requests, 0 not GET |

## default-branch-link

A report link that names no branch, so the provider's default branch is used.

- Source: `kemiller2002/textus`, ref `(default branch)`, directory `docs/implementation`
- Commit GitHub reported: `0ac9c40ad6d44838b1d31d4910da62f5cda9c187`; Markdown files GitHub lists: 8
- Report visible after 1617 ms; 10 requests to GitHub in the whole run, 2 of them to the rate-limited API
- PDF: 61 pages, 16404 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 8 listed, 8 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002/textus&dir=docs%2Fimplementation&brand=textus |
| the commit shown is the one GitHub reports | pass | Revision 0ac9c40 (latest on the default branch) |
| the combined view holds every document once | pass | 8 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "blocker" finds matches in the real documents | pass | 5 matches shown; All 8 documents were searched. |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 8 document(s), all content loaded. |
| the PDF has pages and text | pass | 61 pages, 16404 words |
| only GET requests reached GitHub | pass | 10 requests, 0 not GET |

