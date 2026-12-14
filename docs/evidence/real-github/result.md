# Real-GitHub verification

Run 2026-12-14T03:04:38.430Z by `tools/verify-real-github.mjs` against the built shell, with no provider double:
the browser read api.github.com and raw.githubusercontent.com directly and anonymously.

## owner-documents

A directory of ordinary project documents on the default branch, pasted as a GitHub address.

- Source: `kemiller2002/textus`, ref `main`, directory `docs/requirements`
- Commit GitHub reported: `2c3b3c8fd6dbef35c406e551c0a333467bec35fe`; Markdown files GitHub lists: 5
- Report visible after 1683 ms; 7 requests to GitHub in the whole run, 2 of them to the rate-limited API
- PDF: 26 pages, 8078 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 5 listed, 5 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002%2Ftextus&ref=main&dir=docs%2Frequirements&brand=textus |
| the commit shown is the one GitHub reports | pass | Revision 2c3b3c8 (latest on main) |
| the combined view holds every document once | pass | 5 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "directory" finds matches in the real documents | pass | 13 matches shown; All 5 documents were searched. |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 5 document(s), all content loaded. |
| the PDF has pages and text | pass | 26 pages, 8078 words |
| only GET requests reached GitHub | pass | 7 requests, 0 not GET |

## branch-with-slash

A nested synthetic corpus on a branch whose name contains a slash, so the address is ambiguous until GitHub is asked.

- Source: `kemiller2002/textus`, ref `claude/dreamy-bohr-0vv1ib`, directory `examples/ordinary-markdown-synthetic`
- Commit GitHub reported: `2d4e897e5f16f104d874dd349c094a2e43cf8aaf`; Markdown files GitHub lists: 9
- Report visible after 1935 ms; 15 requests to GitHub in the whole run, 3 of them to the rate-limited API
- PDF: 19 pages, 3452 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 9 listed, 9 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002%2Ftextus&ref=claude%2Fdreamy-bohr-0vv1ib&dir=examples%2Fordinary-markdown-synthetic&brand=example-harbor |
| the commit shown is the one GitHub reports | pass | Revision 2d4e897 (latest on claude/dreamy-bohr-0vv1ib) |
| the combined view holds every document once | pass | 9 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "gateway" finds matches in the real documents | pass | 5 matches shown; All 9 documents were searched. |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 9 document(s), all content loaded. |
| the PDF has pages and text | pass | 19 pages, 3452 words |
| only GET requests reached GitHub | pass | 15 requests, 0 not GET |

## default-branch-link

A report link that names no branch, so the provider's default branch is used.

- Source: `kemiller2002/textus`, ref `(default branch)`, directory `docs/implementation`
- Commit GitHub reported: `2c3b3c8fd6dbef35c406e551c0a333467bec35fe`; Markdown files GitHub lists: 5
- Report visible after 1407 ms; 7 requests to GitHub in the whole run, 2 of them to the rate-limited API
- PDF: 21 pages, 4251 words

| Check | Result | Detail |
|---|---|---|
| every Markdown file GitHub lists is in the report | pass | 5 listed, 5 expected |
| the address names the directory and nothing private | pass | #/report?gh=kemiller2002/textus&dir=docs%2Fimplementation&brand=textus |
| the commit shown is the one GitHub reports | pass | Revision 2c3b3c8 (latest on the default branch) |
| the combined view holds every document once | pass | 5 sections |
| the combined view does not scroll sideways | pass | 0px |
| search for "blocker" finds matches in the real documents | pass | 5 matches shown; All 5 documents were searched. |
| the print view reaches a stated outcome for the whole report | pass | Ready to print: 5 document(s), all content loaded. |
| the PDF has pages and text | pass | 21 pages, 4251 words |
| only GET requests reached GitHub | pass | 7 requests, 0 not GET |

