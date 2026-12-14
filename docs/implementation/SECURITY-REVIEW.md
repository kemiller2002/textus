# Security review

Independent review of `src/Textus.Server` (975 lines: `Policy.fs`, `Access.fs`, `Api.fs`, `GitHubPorts.fs`, `Host.fs`, `Program.fs`), the browser boundary (`src/Textus.Engine/Bridge.fs`, `web/tree-adapter.js`, the CSP in `web/index.html`) and the public shell, on 2026-12-14. The server has never been deployed, so every finding is from reading the code and running its tests; nothing here was observed on a live system.

Severity: **high** exposes protected content or makes a protected function unusable; **medium** degrades availability or weakens a defence; **low** is hardening.

| ID | Severity | Finding | Status |
|---|---|---|---|
| SR-001 | High | Any file with a servable type under the report root was served as an asset | **Fixed** |
| SR-002 | High | The browser shell cannot authenticate to the server | Open |
| SR-003 | High | Images and attachments of a protected report cannot be authenticated | Open, blocked upstream |
| SR-004 | Medium | No rate or concurrency limit on the API | Open |
| SR-005 | Medium | `assetRoots` admits by declared directory, not by reference | Open |
| SR-006 | Low | No transport-security header from the application | Open |
| SR-007 | Low | The shell's parsed-document cache is unbounded | Open |
| SR-008 | Info | A symbolic link in a directory is treated as a document | Open |
| SR-009 | Low | A reader can select any approved theme for a public directory report by address | Open, by design until the registry exists |
| SR-010 | Info | A theme cannot be pinned to a commit taken from a link without proving the commit belongs to the approved source | Open; pinning not built |

## SR-001 Unrelated files under the report root were served (fixed)

**What was wrong.** `Access.admit` allowed an asset request when the file's extension was one of png, jpg, gif, webp, avif, pdf, csv or txt and the path was under the report root. The manifest listed the same set. A report rooted at a directory that also held other material therefore offered that material to every reader with asset permission.

**Reproduction (before the fix).** With a publication rooted at `reports/case`, place `reports/case/payroll-ledger.csv` and `reports/case/scans/other-case-scan.png` in the repository; neither is mentioned in `textus.report.yaml`. As an authorized reader, `GET /api/reports/<id>/manifest` listed both, and `GET /api/reports/<id>/assets/payroll-ledger.csv` returned 200 with the file.

**Remediation.** An asset is admitted only if the configuration lists it under `assets`, or it has a servable type **and** lies under a directory the configuration declares in `assetRoots` (D-011). With no `assetRoots`, only listed assets are served. The manifest applies the same rule.

**Evidence.** `tests/Textus.Server.Tests/AccessTests.fs` (three tests) and `ApiTests.fs` "unrelated files under the report root are not served as assets", which also tries `..`, `%2e%2e` and `%252e%252e` forms; the fixture now carries decoy files whose content begins `SECRET-UNRELATED`. All pass in CI.

## SR-002 The browser cannot authenticate

`Server/Api.fs` accepts only `Authorization: Bearer <token>` and answers 401 otherwise. `Engine/Bridge.fs` sends same-origin requests with `credentials: same-origin` and never sets an `Authorization` header; nothing in the shell uses `EchelonFoundry.Fides.Client`. The two halves were each tested against doubles and have never met. The failure is closed (no private content is shown), so this is not a leak, but protected mode cannot work in any browser today, and the earlier register entry "implemented with 37 tests" hid that.

**Remediation.** Add reader sign-in with `Fides.Client` (PKCE through the Fides exchange: `SignIn`, `CompleteCallback`, `Restore`, `TokenProvider`, `ReportUnauthorized`, `SignOut`), attach the access token to protected requests in the Bridge, purge the session on 401 and on sign-out, and add a browser test that signs in against the Fides acceptance simulator. Requires B-007 for a real deployment; the wiring and a double-backed browser test do not.

## SR-003 Protected images and attachments

An `<img>` or a link cannot carry a bearer token, and Fides 0.3.0 has no resource session (its only cookie carries the sealed refresh token on `/v2`). Putting a token in the URL would violate TXT-035. Two designs are possible: an upstream Fides resource-session cookie scoped to the API path (U-004), or the shell fetching each asset with the bearer token and showing it from an in-memory object URL (no upstream change; needs `blob:` in the CSP `img-src`, a size bound, and revocation on navigation). This is the owner's decision (B-008, TXT-119).

## SR-004 No rate or concurrency limit

Every authorized request makes GitHub API calls with the installation token and nothing is cached server-side. A single authenticated reader, or a faulty client, can exhaust the installation's GitHub rate limit for every report served by that installation. Requests are bounded individually (20-second read timeout, size limit on responses) but not in number. **Remediation:** ASP.NET Core's rate limiter partitioned by principal, plus a short per-revision cache of the manifest and blobs scoped to the publication.

## SR-005 Declared asset directories

`assetRoots` closes SR-001 but still admits every servable file under a declared directory. The owner's TXT-075 asks for more: only assets explicitly declared or resolved from references in included documents. **Remediation:** have the server parse the included documents at the request's revision and admit the assets they reference, keeping `assets` for originals that are linked rather than embedded.

## SR-006, SR-007, SR-008

- **SR-006.** The host sets `X-Robots-Tag`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, and on API responses `Cache-Control: no-store, private`, `X-Content-Type-Options: nosniff`, `Vary: Authorization`; assets add `Content-Security-Policy: default-src 'none'; sandbox`. It does not set `Strict-Transport-Security`; the deployment guide should require it at the host or proxy.
- **SR-007.** Public sessions cache parsed documents in memory by blob and parser version with no bound (TXT-094). Memory only, public content only, discarded with the tab.
- **SR-008.** Git reports a symbolic link as a blob; directory discovery would show the link's target path as a one-line document. No traversal results (GitHub serves the link text, not the target), but it is wrong (TXT-076).

## SR-009, SR-010 Runtime themes

A theme is styling retrieved at run time, so it was reviewed as its own trust boundary (TXT-111).

- **What a theme can do.** Set values of the 614 known custom properties. It cannot add a selector, a rule, an import, a font face or a URL: `Theme.parse` accepts only `:root` blocks of known tokens with restricted characters and functions, and refuses the whole file on any error. Only (token, value, medium) triples reach the browser, where each is set with `setProperty` on one constructed stylesheet, so a value cannot close the rule or open another. The CSP is unchanged (`style-src 'self'`). Tested in F# with selectors, `@import`, `@font-face`, `url()`, `</style><script>`, `expression()`, `attr()`, unbalanced parentheses, unknown tokens, cycles and oversized files, and in the browser with a foreign rule and an `@import` beside valid definitions.
- **What a theme can still do.** Choose poor colours, including low contrast or text the colour of its background, and very large or small sizes within bounds. That is a legibility risk, not an injection risk; contrast checking is outstanding (TXT-106).
- **Where a theme can come from.** One approved source, compiled in. The address supplies a key matching `[a-z0-9-]`, never a path, repository or URL; `..`, encoded separators and full URLs are refused before any request.
- **SR-009.** With no registry there are no managers, so the theme key of a public directory report is part of its address and a reader may change it to another approved theme. They cannot leave the approved set. TXT-111 asks that only managers choose; that needs the registry (B-012).
- **SR-010.** GitHub serves a commit from any fork through the parent repository's address. Content pinning is unaffected (the reader already chooses the content source), but a theme pinned by commit from a link could name a fork's commit and so leave the approved source while appearing to stay in it. Snapshot theme pinning (TXT-115) must verify ancestry before it is built; it is not built.

## What was checked and found sound

- **Deny by default.** With no policy file or no GitHub App key the server builds "closed ports" and answers 503 to everything; an unknown publication, kind or principal is denied in `Access.decide` before any read (`ApiTests`: no reads before authorization).
- **Traversal and encoding.** Path segments are decoded once and validated; `..`, encoded and double-encoded forms return 404.
- **Token handling.** Bearer tokens are length- and character-checked, wrapped in a Fides `Secret`, and never logged ("logs never carry tokens"). The GitHub App private key is read from a mounted file, never from the repository or environment values.
- **Revision coherence.** A request names the revision it expects (`?rev=`); a moved ref answers "revision changed" rather than mixing revisions.
- **Untrusted Markdown.** Raw HTML is shown as text, script and event-handler attributes cannot be produced by the allowlisted node tree, unsafe URL schemes are refused, nesting is bounded (D-005), and the CSP forbids inline script. The search view was checked for the same: a query and matched text are rendered as text nodes and `<mark>` only (`search.spec` "matched text is inert").
- **Search and storage.** The search index is in memory; the evaluation asserts `localStorage` and `sessionStorage` are empty after searching. Nothing protected can reach a public index because there is no index outside the page.
- **Public artifact.** The Pages workflow rejects `.md` and `.yaml` in `site-dist`; the shell contains no report content.
- **Configuration.** `ReportConfig` has no field that can hold a credential; unknown keys are diagnosed; visibility defaults to private.

## Not verified

No penetration test, no deployed-system test, no review of the Fides exchange itself, and no test with a real GitHub App. Server identity is a double in the server tests.
