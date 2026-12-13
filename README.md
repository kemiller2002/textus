# Textus

Textus is the Echelon runtime knowledge publishing engine. Point a reusable website at Markdown documents in GitHub and render them into a navigable, searchable publication without rebuilding the site when documents change.

**Status:** requirements and architecture baseline; implementation and deployment not yet verified.

## Start here

- [Product requirements](docs/requirements/TEXTUS-REQUIREMENTS.md) — 46 foundational requirements, P0/P1 priorities.
- [Helix Note report publishing](docs/requirements/HELIX-NOTE-REPORT-PUBLISHING.md) — 21 additional P0 requirements for the first report use case: individual/combined views, shared Forma/Folio branding and print.
- [Architecture](docs/architecture/ARCHITECTURE.md) — F# WASM runtime, shared document model, security and deployment boundaries.
- [Release plan](docs/implementation/RELEASE-PLAN.md) — milestones, acceptance tests, decision register and open choices.

## Design principles

Markdown and Git remain canonical. Textus reads but does not edit sources. Limen mediates browser effects, Forma provides semantic screen presentation, Folio provides print composition, and Fides integrates identity in protected deployments. Textus owns the typed document model, navigation, indexing, revision handling and publication composition.

The first public preview must render a real public repository at runtime, not a batch-generated substitute. Private publications require server authorization and read-only repository credentials; no private documents or secrets may be included in this public repository or Pages artifacts.

## Next action

Implement M0 and M1 in the release plan with the Helix Note report vertical slice as the first visible deliverable. Verify pinned dependency contracts, run the first end-to-end runtime test and deploy a public synthetic fixture. Do not claim private publication support before protected-mode tests pass.
