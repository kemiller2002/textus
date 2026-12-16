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
| SR-011 | Medium | A reader's own GitHub token can be held in the browser (owner-directed stopgap, D-024) | Accepted by the owner; limits below |
| SR-012 | Low | The report directory no longer limits what a document may reference in its repository (owner direction, TXT-126) | Accepted by the owner for public and reader-token reading; protected server unchanged |
| SR-013 | Low | A report's own repository can supply its styling (owner direction, TXT-127) | Accepted by design; variables only, limits below |
| SR-014 | Low | A report's own repository can supply the cover logo and footer line (owner direction, TXT-129) | Accepted by design; limits below |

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

## SR-011 Reader-supplied GitHub token in the browser

The owner asked for a token field so that a private repository can be read before the protected deployment exists (D-024). This departs from TXT-035, which is therefore recorded as not met.

**What is enforced, and tested.**

- The token is accepted only if it has the shape of a GitHub personal access token (`github_pat_` or `ghp_` and a restricted alphabet), so nothing pasted there can form a second header.
- It is held in one field of the engine's model, in memory. It is not written to `localStorage`, `sessionStorage`, IndexedDB, the Cache API, a cookie, the address, the rendered page, the copied configuration or the console. Closing or reloading the tab forgets it. "Forget token" drops it together with every document read with it and cancels requests in flight.
- It is sent only as `Authorization: Bearer` to `https://api.github.com/`, only for the report's own source, without cookies. The approved theme source is read without it. No request to the raw host, to the Textus origin or to any other host carries it; host matching is by full `https://api.github.com/` prefix.
- After it is accepted the input is removed from the page; the value is never projected back.
- The content security policy is unchanged: `connect-src` already limits the page to its own origin and the two GitHub hosts, so the page cannot send the token anywhere else even if told to.

Evidence: `tests/Textus.Tests/TokenTests.fs` (13 tests) and `tests/browser/token.spec.mjs` (2 tests, with a private-repository double that answers only requests bearing the token). No test uses a real token and none was created.

**What is not protected.**

- Script running in the page could read the token. The defences are the ones the shell already has (no inline script, an allowlisted node tree, Markdown rendered inert), but a compromised deployment of the shell, or a browser extension with page access, could capture it. This is the reason to use a fine-grained token limited to one repository, read-only Contents, with a short expiry.
- The address of a report names the repository and path. With a private repository that identity is in the address bar and browser history. It is in the fragment, so it is not sent to the Textus host, but anyone the address is shared with sees it.
- Private documents are rendered by the public shell and held in memory until the tab closes or the token is forgotten. Printing produces a PDF like any other report.
- Attachments in a private repository are not offered. Images are read with the token (SR-015).
- Textus cannot check what the token permits. A broader token than recommended works, and exposes more if it leaks.
- Checked only against a double. Use with a real token and a real private repository has not been exercised by this project.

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

## SR-012 The report directory is not a limit on referenced files

The owner directed that a document may reference files anywhere in its repository, and that the opened directory is not to be used as a security limit (TXT-126).

- **What changed.** `Paths.resolve` no longer refuses a relative path that leaves the report's directory. The address of such a file is the same raw GitHub address as any other, at the resolved revision.
- **What still holds.** A path cannot climb above the repository: `normalize` refuses it, and the address is always built for the report's own owner and repository. Link schemes, SVG and HTML handling are unchanged. Nothing new is fetched by Textus itself for an image; the reader's browser requests it, with no credential.
- **Why the exposure is unchanged in public reading.** Everything in a public repository is already readable by anyone; the directory limit hid nothing.
- **Not changed: the protected server.** It still admits only assets a publication lists or that lie under its declared asset directories (SR-001, D-011), and the client gives a file outside the report directory no address in that mode. Widening the server would let a document author expose any file of a private repository to every reader of the report; that needs the owner's explicit decision and its own design (serve only paths the publication's documents actually reference, never a path the reader supplies).

## SR-013 A report's repository can supply its styling

The owner directed that a project file can name a styling file so each report can have its own branding (TXT-127). Until now styling came only from the one approved theme source.

- **What changed.** `report.theme` in `textus.report.yaml` gives a path to a `.css` file. Textus resolves it against the report directory, reads it from the report's own owner, repository and ref, and applies it through the same route as an approved theme.
- **What a report author gains.** The ability to set the values of published Forma, Folio and Textus tokens for their own report. Nothing else: `Theme.parse` is unchanged and refuses selectors, rules, at-rules other than `@media print`, imports, URLs, unknown tokens and oversized files, and refuses the whole file if any line fails. The adapter still writes only validated custom properties into one constructed stylesheet; no report text reaches a `style` attribute or element.
- **What still holds.** The project file gives a path, never a repository: the configuration refuses a value with a scheme, query, fragment or backslash, a path that climbs above the repository is refused before any request, and the request is always built for the repository the report itself is read from. The Textus name and mark are not themeable. The address still cannot supply CSS; an approved theme named in the address overrides the project's file.
- **Token.** In reader-token mode the styling file is read with the reader's token, because it is in the same private repository as the documents the reader asked for. The approved theme source is still read without it. Covered by TokenTests.
- **Residual risk.** A report author can make their own report hard to read (for example low-contrast colours within the permitted value forms), as they can with an approved theme that an approver accepted. It affects only that report, and the reader can see the cause on the Status page. No contrast check is made on project styling.
- **Not changed: the protected server.** A report served through it does not read a project styling file; the Status page says so.

## SR-014 A report's repository can supply its logo and footer line

The owner directed white-label PDF output (TXT-129): a project file may name a logo and a footer line.

- **Logo.** `report.logo` is a path, never an address: the configuration refuses a scheme, query, fragment or backslash, and only PNG, JPEG, GIF, WebP and AVIF names are accepted (SVG is refused, as for images in documents). The path is resolved inside the report's repository; one that climbs above it yields no logo. The image is shown with an `img` element from the same raw GitHub host and revision as the report's other images, which the existing content security policy already allows; nothing new is fetched by Textus itself and no credential is sent.
- **Footer.** `print.footer` is plain text of at most 200 characters, written as a text node.
- **Identity.** A report author can now make the cover carry any logo. That is the purpose of white-labelling; it means a printed report's cover is not evidence of who published it. The application header still says Textus on screen.
- **Footer placement (TXT-130).** The line is printed in the page margin of every page after the cover; the cover carries it only with `print.footerOnCover: true`. The adapter writes the line as one CSS string in one custom property of a constructed stylesheet; every character other than a letter, digit or space is written as a CSS escape, so the line cannot close the string or add a declaration. No style attribute or style element is written.
- **Not available.** Through the protected server the logo is not shown (images are not served there yet). For reader-token mode see SR-015.

## SR-016 A report's index is a file in its own repository

An index (TXT-132) is Markdown read from the report's repository at the session's revision, with the reader's existing access. Its links are data: only links to Markdown files inside the index's directory become documents; a link outside it, one with a refused scheme and one that cannot be decoded are left out and reported. A project file's `index` is a relative path, refused if it has a scheme, query, fragment, backslash or leading slash, and must resolve inside the report's directory. The index cannot point the report at another repository or revision.

## SR-015 Images of a private repository are read with the reader's token

The owner directed that logos and images work for a private repository opened with a token (TXT-131). An `img` element cannot send the token, so the engine reads each image itself.

- **Where the token goes.** Unchanged: only to `api.github.com`, as a bearer header, for the repository the reader opened. An image is read from the same contents endpoint as a document, at the same commit.
- **What is read.** Only the report's logo and the raster images its loaded documents reference (PNG, JPEG, GIF, WebP, AVIF) that resolve inside the repository. SVG and external images are still never fetched.
- **How it is shown.** The host returns the bytes as base64; the engine accepts a body only if it is base64 and nothing else, and places it in a `data:image/...;base64,` address. The adapter accepts such an address for an image's `src` only, with one of the five raster types, never for a link. The content security policy already allowed `data:` for images and nothing else.
- **Where it is kept.** In the application state, in memory, by repository, commit and path. It is dropped when the token is forgotten or replaced and when the tab is reloaded. Nothing is written to storage.
- **What is exposed.** A private image is now in the page, as private text already was. Printing puts it in the PDF. Script running in the page could read it, as it could read the documents.
- **Limits.** One image may be at most 8 MB (the host's limit for one response); a larger one is not shown. Images travel with every rendered tree, so a report with many large photographs is slower in this mode than a public one.
- **Not changed.** Without a token nothing is read this way: the browser loads images by address as before. The protected server still serves no images.
- **Checked only against a double.** No real token was created or used.

