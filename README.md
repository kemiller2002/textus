# Textus

Textus is the Echelon runtime knowledge publishing engine. Point a reusable website at Markdown documents in GitHub and render them into a navigable, searchable publication without rebuilding the site when documents change.

**Status: not ready for production.** The public reader is built and tested in CI: F# engine in WebAssembly, Limen boundary, Forma screen, Folio print, full-text search, two brands, and print verified by reading the PDFs back. It is deployed at **https://textus.echelonfoundry.com/** and checked there against real GitHub. The protected backend for private reports is built and tested on the server side, but no reader can sign in from a browser yet and it is not hosted, so private reports fail closed. Directory publishing works for public repositories and is checked against real GitHub; report keys, the registry and administration are not built. Every visual value is a CSS custom property, checked in CI, and a report can take its styling from a theme file that is read at run time and refreshed separately from content. A reader can enter their own GitHub token to read a private repository of their own, held in the tab's memory only (an owner-directed stopgap that departs from TXT-035; see SR-011). 59 of 118 P0 requirements are met, 37 have work outstanding here and 22 wait on an owner action or an upstream release; the [evaluation](docs/evidence/evaluation/report.md) and the [independent review](docs/implementation/INDEPENDENT-REVIEW.md) say exactly which are not and why.

## Start here

- [Product requirements](docs/requirements/TEXTUS-REQUIREMENTS.md) — 46 foundational requirements, P0/P1 priorities.
- [Helix Note report publishing](docs/requirements/HELIX-NOTE-REPORT-PUBLISHING.md) — 21 additional P0 requirements for the first report use case: individual/combined views, shared Forma/Folio branding and print.
- [Directory publishing requirements](docs/requirements/DIRECTORY-PUBLISHING.md) — TXT-068–088, independent repository directories, stable report keys, and report/file Get latest actions without per-report builds or copied content.
- [Publication operations](docs/requirements/PUBLICATION-OPERATIONS.md) — TXT-089–098, registry lifecycle, roles, runtime cache, snapshots and Helix Note integration.
- [Variable-driven styling](docs/requirements/VARIABLE-DRIVEN-STYLING.md) — TXT-099–116 and TXT-120–124, complete Forma/Folio token contract, editable external theme sources, independent styling refresh, canonical Forma components, professional report theme, CSS hygiene and print verification.
- [Architecture](docs/architecture/ARCHITECTURE.md) — F# WASM runtime, shared document model, security and deployment boundaries.
- [Release plan](docs/implementation/RELEASE-PLAN.md) — milestones, acceptance tests, decision register and open choices.

- [Independent review](docs/implementation/INDEPENDENT-REVIEW.md) — what was checked, what was wrong, what was fixed, and the prioritized queue of what remains.
- [Making a report](docs/MAKING-A-REPORT.md) — for an author with a phone and no terminal. [Brands and themes](docs/BRANDING.md); [token contract](docs/architecture/TOKEN-CONTRACT.md) and [inventory](docs/architecture/TOKEN-INVENTORY.md). [Helix Note integration](docs/requirements/HELIX-NOTE-INTEGRATION.md).
- [Security review](docs/implementation/SECURITY-REVIEW.md), [dependency inventory](docs/implementation/DEPENDENCIES.md), and evidence: [print](docs/evidence/PRINT-VERIFICATION.md), [performance](docs/evidence/PERFORMANCE.md), [visual design](docs/evidence/VISUAL-REVIEW.md), [deployment](docs/evidence/DEPLOYMENT-VERIFICATION.md).
- [Implementation register](docs/implementation/IMPLEMENTATION-REGISTER.md) — status and evidence per requirement; [traceability](docs/implementation/TRACEABILITY.md), [decisions](docs/implementation/DECISIONS.md), [blockers](docs/implementation/BLOCKERS.md).

## Build and test

Requires .NET SDK 10 with the `wasm-tools` workload and Node 22.

```sh
npm ci
tools/fetch-dotnet-deps.sh          # pinned Limen packages, checksum-verified
dotnet test tests/Textus.Tests      # F# unit and engine scenario tests
tools/build-site.sh                 # publishes WASM and assembles site-dist/
npx playwright test --trace off     # browser tests against site-dist under /textus/
node tools/evaluate.mjs             # evaluation of the built site and readiness verdict
node tools/measure-scale.mjs        # 10, 60, 250 and 1000 documents
node tools/register.mjs             # regenerate the register from readiness.json
```

The print tests and the evaluation read PDFs with poppler (`pdfinfo`, `pdftotext`, `pdfimages`, `pdftoppm`).

`tools/evaluate.mjs` drives the real WebAssembly build in Chromium against the synthetic reports. It reports two things that must not be confused. **Readiness** is nine category results (functional completeness, document fidelity, visual presentation, print quality, runtime performance, accessibility, security, deployment readiness, operational usability) and a verdict; a category cannot score above the share of its P0 requirements that are met in [`readiness.json`](docs/implementation/readiness.json), and the verdict is "not ready" while any P0 requirement is unmet or blocked. **Measured quality** is what the checks observed in what is built:

- startup, under four network profiles;
- payload size;
- GitHub request budget;
- accessibility (axe, WCAG 2.2 AA, including the dark scheme and error states);
- responsive layout and touch targets at five widths;
- navigation speed;
- a 60-document scale test;
- content integrity;
- runtime errors and CSP violations;
- full-text search (coverage, speed, nothing left in browser storage);
- document fidelity (every source word of nine ordinary Markdown documents appears in the rendered report);
- print, with PDF margins measured using `pdftotext`, and a complete nine-document report printed and read back;
- whether the live Pages address actually serves the shell;
- keyboard access;
- brand-token hygiene.

It writes `docs/evidence/evaluation/report.md` and `report.json`. With `--strict` it exits non-zero on any failing finding, and CI runs it that way. `--only startup,scale` runs a subset.

There are two synthetic reports. [`examples/helix-note-synthetic`](examples/helix-note-synthetic) is deliberately incomplete (a required exhibit is missing) and proves that formal print is blocked. [`examples/ordinary-markdown-synthetic`](examples/ordinary-markdown-synthetic) is complete and made of Markdown that was not written for Textus; it proves that a report prints. All content in both is fictional. The first report's configuration (`textus.report.yaml`) is read at runtime from GitHub; editing it or the documents on `main` changes the live report without rebuilding the site.

## Design principles

Markdown and Git remain canonical. Textus reads but does not edit sources. Limen mediates browser effects, Forma provides semantic screen presentation, Folio provides print composition, and Fides integrates identity in protected deployments. Textus owns the typed document model, navigation, indexing, revision handling and publication composition.

The first public preview must render a real public repository at runtime, not a batch-generated substitute. Private publications require server authorization and read-only repository credentials; no private documents or secrets may be included in this public repository or Pages artifacts.

## Next action

For the owner: enable GitHub Pages (Settings → Pages → Source: **GitHub Actions**) and re-run "Deploy public shell to GitHub Pages"; nothing else can make the public reader live. For the implementation: the [remediation queue](docs/implementation/INDEPENDENT-REVIEW.md#remediation-queue) in priority order, starting with reader sign-in through `Fides.Client`. Do not claim private publication support before a reader has signed in through a browser against a deployed backend.
