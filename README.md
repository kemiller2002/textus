# Textus

Textus is the Echelon runtime knowledge publishing engine. Point a reusable website at Markdown documents in GitHub and render them into a navigable, searchable publication without rebuilding the site when documents change.

**Status:** public reader implemented and tested locally (F# engine in WebAssembly, Limen boundary, Forma screen, Folio print, two brands). Not yet deployed: GitHub Pages must be enabled (see [blockers](docs/implementation/BLOCKERS.md)). Protected (private) publishing is not implemented; private reports fail closed.

## Start here

- [Product requirements](docs/requirements/TEXTUS-REQUIREMENTS.md) — 46 foundational requirements, P0/P1 priorities.
- [Helix Note report publishing](docs/requirements/HELIX-NOTE-REPORT-PUBLISHING.md) — 21 additional P0 requirements for the first report use case: individual/combined views, shared Forma/Folio branding and print.
- [Directory publishing requirements](docs/requirements/DIRECTORY-PUBLISHING.md) — TXT-068–088, independent repository directories, stable report keys, and report/file Get latest actions without per-report builds or copied content.
- [Publication operations](docs/requirements/PUBLICATION-OPERATIONS.md) — TXT-089–098, registry lifecycle, roles, runtime cache, snapshots and Helix Note integration.
- [Variable-driven styling](docs/requirements/VARIABLE-DRIVEN-STYLING.md) — TXT-099–116, complete Forma/Folio token contract, editable external theme sources, independent styling refresh, CSS hygiene and print verification.
- [Architecture](docs/architecture/ARCHITECTURE.md) — F# WASM runtime, shared document model, security and deployment boundaries.
- [Release plan](docs/implementation/RELEASE-PLAN.md) — milestones, acceptance tests, decision register and open choices.

- [Implementation register](docs/implementation/IMPLEMENTATION-REGISTER.md) — status and evidence per requirement; [traceability](docs/implementation/TRACEABILITY.md), [decisions](docs/implementation/DECISIONS.md), [blockers](docs/implementation/BLOCKERS.md).

## Build and test

Requires .NET SDK 10 with the `wasm-tools` workload and Node 22.

```sh
npm ci
tools/fetch-dotnet-deps.sh          # pinned Limen packages, checksum-verified
dotnet test tests/Textus.Tests      # F# unit and engine scenario tests
tools/build-site.sh                 # publishes WASM and assembles site-dist/
npx playwright test --trace off     # browser tests against site-dist under /textus/
node tools/evaluate.mjs             # scored evaluation of the built site
```

`tools/evaluate.mjs` drives the real WebAssembly build in Chromium against the synthetic report and scores it on:

- startup, under four network profiles;
- payload size;
- GitHub request budget;
- accessibility (axe, WCAG 2.2 AA, including the dark scheme and error states);
- responsive layout and touch targets at five widths;
- navigation speed;
- a 60-document scale test;
- content integrity;
- runtime errors and CSP violations;
- print, with PDF margins measured using `pdftotext`;
- keyboard access;
- brand-token hygiene.

It writes `docs/evidence/evaluation/report.md` and `report.json`. With `--strict` it exits non-zero on any failing finding, and CI runs it that way. `--only startup,scale` runs a subset.

The synthetic report lives in [`examples/helix-note-synthetic`](examples/helix-note-synthetic). Its configuration (`textus.report.yaml`) is read at runtime from GitHub; editing it or the documents on `main` changes the live report without rebuilding the site.

## Design principles

Markdown and Git remain canonical. Textus reads but does not edit sources. Limen mediates browser effects, Forma provides semantic screen presentation, Folio provides print composition, and Fides integrates identity in protected deployments. Textus owns the typed document model, navigation, indexing, revision handling and publication composition.

The first public preview must render a real public repository at runtime, not a batch-generated substitute. Private publications require server authorization and read-only repository credentials; no private documents or secrets may be included in this public repository or Pages artifacts.

## Next action

Enable GitHub Pages (Source: GitHub Actions), merge to `main`, and verify the live shell. Then build the protected backend once hosting and a read-only GitHub App are approved. Do not claim private publication support before protected-mode tests pass.
