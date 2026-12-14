# Independent implementation review

Review of the implementation at checkpoint `ba6251d` and of the evidence that claimed it was complete, followed by the remediation carried out in the same pass. Dates: 2026-12-13 to 2026-12-14.

**Verdict: not ready for production.** 59 of 113 P0 requirements are met. 32 have work outstanding in this repository and 22 wait on an owner action or an upstream release. (The owner added 18 styling requirements, TXT-099 to TXT-116, after the first pass; 4 are met. TXT-035 moved from met to not met when the owner asked for a token field for private repositories: a reader-supplied credential is now held in the browser, see D-024 and SR-011.) The per-requirement assessment is the [implementation register](IMPLEMENTATION-REGISTER.md), generated from [`readiness.json`](readiness.json), which is also what the evaluation reads; the two cannot disagree.

What works today, verified in CI and against real GitHub: a directory of ordinary Markdown in a public repository opens at runtime as a branded report, each document readable on its own, all together, searchable, and printable to a PDF whose text has been read back. What does not: nothing is deployed, and private reports cannot be read by anyone.

## How the review was done

| Method | What it covered |
|---|---|
| Read every source file and document | `src/`, `web/`, `tools/`, `tests/`, `docs/`, workflows |
| Re-ran the evidence rather than trusting it | CI is the compiler (this environment has no .NET SDK); every claim below is tied to a CI run or to a local Playwright run against CI's build artifact |
| Challenged the evaluator | read `tools/evaluate.mjs` check by check and asked what each could not detect |
| Added adversarial inputs | a nine-document "ordinary Markdown" corpus written without Textus in mind; long reports of 12, 25 and 50 documents; 10/60/250/1,000-document scale runs |
| Removed the double | `tools/verify-real-github.mjs` runs the built shell against real public directories |
| Security review of the server | [SECURITY-REVIEW.md](SECURITY-REVIEW.md) |
| Surveyed the consumer | read-only survey of `helix-note-application` |

## Findings

Severity is about the distance between what was claimed and what was true.

| ID | Severity | Finding | Outcome |
|---|---|---|---|
| R-01 | Critical | The evaluation reported an unqualified 100% while the site was not deployed and P0 requirements were unbuilt. It scored only what it measured. | **Fixed.** Nine category scores, each capped by the share of its P0 requirements that are met; a readiness verdict that cannot be "ready" while any P0 is unmet or blocked; a live deployment check (TXT-118). |
| R-02 | Critical | Full-text search (TXT-019, P0) did not exist; the register called the navigation filter "search". | **Fixed.** In-browser search over titles, headings, body and footnotes with snippets, highlights and coverage; seven browser tests. |
| R-03 | Critical | Print had been verified only in its *blocked* state. No complete report had ever been printed and inspected. | **Fixed.** Six print tests produce PDFs and read them back with poppler: document order, every table row, images, page geometry, no blank pages (TXT-117). [Evidence](../evidence/PRINT-VERIFICATION.md). |
| R-04 | High | The protected server served any file with a servable extension under the report root, listed or not. | **Fixed** (SR-001). |
| R-05 | High | No reader can sign in from the browser: the shell never sends a bearer token. "Protected mode" was server tests only. | **Open** (SR-002; blocked on B-007). Register corrected from "tested" to "blocked". |
| R-06 | High | An ordinary document that opens with a second-level heading took its title from a later first-level heading. Found by the print test reading the contents page. | **Fixed** in `Core/Markdown.fs`. |
| R-07 | High | A living report never revalidated on its own; the configured cache duration was parsed and ignored. | **Fixed.** Revalidation on navigation after the duration (scenario S05c). No periodic check while a page sits open (TXT-095, open). |
| R-08 | High | A report made on a phone could not be kept: no way to get its configuration out. | **Fixed.** "Copy configuration" emits YAML that round-trips through the parser (`ConfigTests.fs`). |
| R-09 | High | The register and README overstated status ("complete" for requirements that were partial or untestable). | **Fixed.** Register generated; CI fails if the readable register and the data diverge. |
| R-10 | High | Owner requirements TXT-068 to TXT-098 arrived during the review (directory publishing; publication operations). None were built. | **Partly built.** Runtime directory publishing works for public repositories (below). Registered mode needs server state and is blocked (B-012). |
| R-11 | High | Against real GitHub, a directory on a branch whose name contains a slash failed with "HTTP 422": GitHub answers 422, not 404, for an unknown ref, and both doubles answered 404. | **Fixed**; doubles corrected to answer as GitHub does. |
| R-12 | Medium | Every view recomputes over all loaded documents. 250 documents take 46 s to load fully and later views take tens of seconds; 1,000 does not complete. | **Measured, open.** [Performance](../evidence/PERFORMANCE.md). Stated as a limit in the author guide. |
| R-13 | Medium | Tests run in Chromium only. Firefox and WebKit, which is the iPhone's engine, are never exercised. | **Open** (TXT-037). iPhone evidence is Chromium at an iPhone viewport, and is labelled so. |
| R-14 | Medium | The evaluator's fidelity check compared `textContent`, which joins adjacent blocks and produced false failures; and it had no check that source words survive rendering. | **Fixed.** Word-level comparison of every source document against the rendered text. |
| R-15 | Medium | GitHub Pages had never served the site. The deploy workflow failed at the publish step. | **Resolved.** The owner enabled Pages; the shell is deployed at `https://textus.echelonfoundry.com/` and verified there against real GitHub ([DEPLOYMENT-VERIFICATION.md](../evidence/DEPLOYMENT-VERIFICATION.md)). |
| R-16 | Low | The manifest does not record asset hashes, so a snapshot's images are not verifiable (TXT-029). | Open. |
| R-17 | Info | Dependencies were already at their latest tags. Forma 1.6.0 is newer than the set registered in `echelon-registry`, and Textus is not registered there. | Recorded: [DEPENDENCIES.md](DEPENDENCIES.md), B-009. |
| R-18 | Info | Helix Note produces Typst PDFs from its database and no Markdown. There is nothing for Textus to read yet. | Contract proposed: [HELIX-NOTE-INTEGRATION.md](../requirements/HELIX-NOTE-INTEGRATION.md). |

## Directory publishing (owner P0, TXT-068 to TXT-088)

Built in this pass, in the existing architecture: discovery is a pure function in `Core/Discovery.fs` from a listing to a report configuration, so every later stage (navigation, combined view, search, print, validation) is unchanged.

| Capability | State | Evidence |
|---|---|---|
| Paste a GitHub directory address; open in one step on a phone | Done | `directory.spec.mjs`; real GitHub |
| No configuration file, front matter or manifest needed | Done | same; `DiscoveryTests.fs` |
| `.md` and `.markdown`, any case; recursive or top level only | Done | `DiscoveryTests.fs` |
| Hidden, tooling and governance files left out, each with a reason shown | Done | `DiscoveryTests.fs`; report status view |
| Natural numeric order; README/index first; stable identities from full paths | Done | `DiscoveryTests.fs` |
| Branch names with slashes; default branch when none is given | Done | `DiscoveryTests.fs`; real GitHub |
| New and removed files appear on "Get latest" and on revalidation, with no deployment | Done | `directory.spec.mjs` |
| Fixed snapshot link from a living report; snapshots do not offer "Get latest" | Done | `DiscoveryTests.fs` |
| Empty directory, missing directory, unknown ref, rate limit, truncated listing | Handled and stated | `DiscoveryTests.fs`, `directory.spec.mjs` |
| Glob filters and per-document overrides without a configuration file | Not built | TXT-070 |
| Per-file "Get latest file" | Not built | TXT-085 |
| Report keys, registry, administration, roles | Not built; needs server state | TXT-082, TXT-089 to TXT-093; B-012 |
| Two independent external content repositories | Not available | B-011 |

Real-GitHub result: [`docs/evidence/real-github/result.md`](../evidence/real-github/result.md).

## Variable-driven styling (owner P0, TXT-099 to TXT-116)

Added by the owner on 2026-12-13. The requirements document itself observed that the existing "brand hygiene 100/100" check looked only at colours and fonts. That was correct: the review found 185 literal visual values in Textus-owned rules, most of them in the print stylesheet.

| What was found | What was done | Evidence |
|---|---|---|
| 185 literals at points of use, and literal `var()` fallbacks that had drifted apart | One token layer, `web/styles/tokens.css` (84 tokens). Every other rule consumes tokens. Screenshots and PDF facts were compared before and after and did not change. | `tools/token-hygiene.mjs`: 0 findings, empty exception list |
| The hygiene check was a colour and font grep | A PostCSS-based check over CSS, HTML, the browser adapter and F#, with a self-test that injects each kind of violation. It gates CI and the evaluation. | CI step "Token hygiene" |
| Brands were compiled in; styling could not change without a build | Runtime themes: a file of token definitions in an approved source, validated as data in F#, applied through one governed capability under the unchanged CSP. Get latest styling and Get latest all. | `ThemeTests` (22), `theme.spec` (6) |
| The first theme test would have passed on token text alone | It now asserts what the browser laid out and what the PDF measures. That exposed two upstream limits (U-010, U-011) and one defect of mine: a screen type-size rule that leaked into print, found by the page count changing and corrected. | `docs/evidence/theme/` |
| The validator inferred token types from names and misjudged rule widths as colours | The inference was checked against the shipped default of all 614 tokens and corrected. | `ThemeTests` "a rule or border accent is a width" |
| Reflection-based JSON in the theme encoder passed the F# tests and failed in the trimmed WebAssembly build | Explicit encoding. This is the kind of defect only the browser tests catch. | `theme.spec` |

What remains is in the register: no registry, so the theme source is one approved directory rather than a per-report setting (B-012, B-013); no theme manifests, logos or fonts; snapshots do not pin a theme; nothing stops a theme choosing low-contrast colours; no demonstration with a separate theme repository (B-013).

## Cross-browser result

The Firefox and WebKit job does not gate yet (D-019: it becomes required after two consecutive green runs; it has had one).

| Engine | Passed | Skipped (PDF tests, Chromium only) | Failed |
|---|---:|---:|---:|
| Firefox | 35 | 7 | 0 |
| WebKit | 35 | 7 | 0 |

Theme tests pass in both engines with the same computed values as Chromium (`docs/evidence/theme/screen.firefox.json`, `screen.webkit.json`).

The first completed runs had WebKit failures, and one was a real finding:

- **R-19, medium, fixed.** On wide screens the contents and outline rails were the content of a closed `<details>`, forced visible with `::details-content { content-visibility: visible }`. WebKit painted them correctly but reported the links as not visible, and whether assistive technology was given them was unverified. The layout now only hides the summary, and the adapter really opens the disclosure when it is presented as a rail, closing it again when the layout collapses unless the reader opened it. Screenshots are pixel-identical apart from timestamps. Test: "the contents rail is a really open disclosure on wide screens and a collapsed one on a phone".
- **Startup test** was a harness difference (WebKit holds the load event and screenshots while the test withholds the engine module), adjusted in the test.

## Second requirements review

The register was re-read requirement by requirement after remediation. Three requirements were added because the review found failures no existing requirement named; identifiers continue after the owner's.

| ID | Requirement | Acceptance |
|---|---|---|
| TXT-117 | A complete report must be printed and the output inspected, not only the blocked state. | A PDF of the complete fixture contains every document once and in order, the cover and contents, every table row and every image; no page is blank or clipped; a report of at least 100 pages completes. |
| TXT-118 | Evaluation must report readiness separately from measurement. | Category scores are capped by requirement completion; the verdict is "not ready" while any P0 is unmet or blocked, or the deployment check fails. |
| TXT-119 | Images and attachments of a protected report must be retrievable by an authorized reader and by no one else. | An `<img>` in a protected report loads for an authorized reader, and the same address returns 404 without the session. Blocked on B-008. |

Ambiguities found in the requirements and how they were resolved are in [DECISIONS.md](DECISIONS.md) (D-009 to D-016), with the upstream gaps found in Folio, Fides and Forma (U-002, U-004 to U-007). The two that matter most:

- **"Stable report keys" without a database** (TXT-082 against the no-database principle). Direct public links need no key. Keys for registered reports need durable state somewhere; the server's policy file is the only store today. This is the owner's decision (B-012).
- **"Never expose protected search results"** (TXT-019 with TXT-045). Search for protected reports is built in memory in the reader's tab from documents that reader was authorized to load, and is never persisted or shared. No server-side or public index exists.

## Remediation queue

In the order the mission sets: operational first, then protected, then missing functions, then hardening. Each item names the first concrete step.

| # | Priority | Item | Requirements | Next executable action |
|---|---|---|---|---|
| 1 | P1 operational | Enable GitHub Pages | TXT-032, 018, 078 to 080, 088 | **Owner:** Settings → Pages → Source: GitHub Actions, then re-run "Deploy public shell to GitHub Pages". Then run `node tools/evaluate.mjs` and `node tools/verify-real-github.mjs` and record the result in `DEPLOYMENT-VERIFICATION.md`. |
| 2 | P1 operational | Two synthetic content repositories | TXT-079, 088; acceptance A, B, E | **Owner:** create or authorize two public repositories of synthetic Markdown (B-011). Then add them to `TARGETS` in `tools/verify-real-github.mjs`. |
| 3 | P2 protected | Reader sign-in in the shell | TXT-002, 033, 045, 067 | Wire `Fides.Client` into `Textus.Engine/Bridge.fs` so protected requests carry the bearer token; needs a deployed Fides exchange to test against (B-007). |
| 4 | P2 protected | Host the server; GitHub App | TXT-044, 083 | **Owner:** B-001, B-002. The server and its deployment notes are ready: [PROTECTED-MODE.md](../deployment/PROTECTED-MODE.md). |
| 5 | P2 protected | Authenticated assets | TXT-064, 101 | Decide between a Fides resource session and fetching assets as blobs through Limen (B-008, U-004). |
| 6 | P3 function | Registry, report keys, roles, administration | TXT-082, 089 to 093 | **Owner:** choose the store (B-012). Then: registry record type in `Core`, read path in `Server/Policy.fs`. |
| 7 | P3 function | Per-file "Get latest file" | TXT-085 | Add a per-occurrence refresh message in `App/Update.fs` that re-resolves one path at the moving ref. |
| 8 | P3 function | Glob filters and per-document overrides for discovered reports | TXT-004, 070 | Extend `Discovery.configure` with include/exclude patterns carried in the route. |
| 9 | P3 function | Periodic revalidation while a report is open; outdated-content notice | TXT-086, 095 | A Limen timer subscription that issues the existing revalidation message. |
| 10 | P4 hardening | Incremental search index and status counts | TXT-043, 076 | Maintain the index per document in the model instead of recomputing in the view; target 1,000 documents. |
| 11 | P4 hardening | Firefox and WebKit test projects | TXT-037 | Add projects in `playwright.config.mjs`; install browsers in CI; triage. |
| 12 | P4 hardening | Asset hashes in the manifest; block formal print on a truncated listing | TXT-029, 076 | Extend the manifest record; add the diagnostic to the print gate. |
| 13 | P4 hardening | Server rate limiting; transport-security header | SR-004, SR-006 | ASP.NET Core rate limiter per principal in `Server/Host.fs`. |
| 14 | P4 hardening | Manual assistive-technology pass | TXT-020 | **A person:** VoiceOver on an iPhone and one desktop screen reader (B-010). |
| 15 | P5 Echelon | Folio page-number component; Fides resource session; registry entry | TXT-027, 038 | Upstream proposals recorded in [DECISIONS.md](DECISIONS.md) (U-002, U-004 to U-007) and B-009. |
| 16 | P5 Helix | Markdown producer in Helix Note; approved mark | TXT-059, 098 | **Owner:** B-003; Helix Note work per the integration contract. |

## What was not done, and why

- **Deployment was not verified during the review itself**, because none existed. It has been since: the owner enabled Pages, and the deployed public shell is verified against real GitHub. The protected backend is still not deployed.
- **No private repository was read**, no GitHub App or credential was created, and no hosting was provisioned. Those need the owner's authorization.
- **No Helix Note artwork was created.** The report carries a text wordmark and the approved parent mark.
- **No real case material was used.** Every fixture is invented and labelled synthetic.
- **The .NET SDK could not be installed in the review environment.** F# changes were compiled and tested only by CI; each commit's CI run is the evidence for it.
