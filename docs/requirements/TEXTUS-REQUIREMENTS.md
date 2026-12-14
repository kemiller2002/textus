# Textus requirements

Status: initial implementation baseline, 2026-12-13; TXT-068 to TXT-074 added by the independent review of 2026-12-14. Requirements are normative unless marked proposed or deferred. Preserve identifiers when revising. P0 = required for initial production release; P1 = subsequent expansion. Milestones may deliver subsets of P0 but must not claim full release compliance.

## First use case

The [Helix Note report publishing requirements](HELIX-NOTE-REPORT-PUBLISHING.md), TXT-047–067, supplement this baseline and govern the first report slice. Where explicitly stated, their P0 priorities supersede earlier P1 deferrals for footnotes and basic report cover/TOC. Full release gates remain in force. [Directory publishing](DIRECTORY-PUBLISHING.md), TXT-068–088, adds P0 requirements for directories in independent content repositories, automatic discovery, stable report registration keys, direct links and explicit Get latest actions for an entire report or a specific file; explicit ordered file lists remain supported. [Publication operations](PUBLICATION-OPERATIONS.md), TXT-089–098, formalizes runtime registration, administration, durable mappings, authorization, cache boundaries, periodic refresh, snapshots and producer integration.

## Purpose and boundaries

Textus is the Echelon runtime knowledge publishing engine. Markdown remains canonical; the engine discovers and retrieves documents from existing repositories, interprets them without modifying them, and produces a coherent navigable HTML publication through Forma and print publications through Folio. Changes to source Markdown must not require rebuilding or redeploying Textus. Textus is read-only, not a CMS, document editor, AI summarizer or replacement for the Echelon Knowledge Store. Use one typed F# intermediate representation for both presentations. Public documentation and authorized private evidence are distinct publication audiences.

## Acquisition
- TXT-001 P0: Read GitHub repositories at runtime through a read-only provider contract.
- TXT-002 P0: Support public and authorized private GitHub repositories; private access requires a protected deployment.
- TXT-003 P0: Select owner, repository, branch/tag/commit, root directory or individual file.
- TXT-004 P0: Recursively discover Markdown and assets, with include/exclude filters; handle pagination, truncated trees, case sensitivity and provider limits. Never claim complete discovery when incomplete.
- TXT-005 P1: Compose multiple repositories into one publication with unique source IDs.
- TXT-006 P1: Support user-selected local files and explicitly allowed remote sources via provider adapters.

## Runtime processing
- TXT-007 P0: Render at request/navigation time, without source-specific builds or deployment. Provide initial loading, progress and failure states rather than a blank page.
- TXT-008 P0: Retrieve the tree/manifest first and document bodies and assets on demand; background indexing is bounded, cancellable and separate from first render.
- TXT-009 P0: Cache by source, revision, path and parser version; revalidate moving refs on navigation after configurable TTL and manual refresh. Deduplicate concurrent work, honor provider rate limits and label stale results. Purge private caches on logout or authorization loss.
- TXT-010 P0: Support CommonMark, GFM tables/task lists/strikethrough/autolinks/fenced code and bounded YAML front matter. Preserve unknown metadata; invalid front matter produces diagnostics rather than silently dropping content.
- TXT-011 P0: Resolve relative document links, headings, image and attachment URLs against the originating path and resolved revision, preserving fragments and handling percent encoding. Distinguish external links, missing targets and excluded documents; reject traversal outside permitted roots.
- TXT-012 P0: Parse to a typed, renderer-independent F# document model preserving source order, metadata, headings, paragraphs, lists, code, tables, quotes, links, images, source provenance and diagnostics. No AI required.
- TXT-013 P0: Isolate malformed documents, missing assets and fetch failures; expose actionable diagnostics with source identity and never substitute invented content.
- TXT-014 P1: Add Mermaid, math, footnotes and richer citation extensions with explicit safe rendering and print fallback. P0 preserves unsupported syntax visibly.

## Website
- TXT-015 P0: Use pinned Forma semantic HTML, CSS, tokens and canonical patterns; consume rather than fork. Forma is zero-runtime.
- TXT-016 P0: Generate a stable navigation tree from directories, index/README files and configured ordering. Provide breadcrumbs, landing page and previous/next where appropriate. Do not infer editorial hierarchy from filenames if an explicit order exists.
- TXT-017 P0: Generate per-document heading table of contents and stable, disambiguated anchors.
- TXT-018 P0: Stable shareable document URLs, browser back/forward, direct loading on GitHub Pages (hash routes or equivalent validated fallback), and source-link access.
- TXT-019 P0: Search authorized full text and titles with snippets and links. Show indexing coverage, progress and partial results; never label a partially indexed publication complete.
- TXT-020 P0: Accessible semantic HTML, keyboard navigation, visible focus, usable contrast, responsive navigation, readable tables/code and mobile layouts; target WCAG 2.2 AA with automated and manual checks.
- TXT-021 P0: Display origin, path, commit SHA and revision timestamps when available. Distinguish fetch time from commit time and unknown values.
- TXT-022 P0: Support publication-specific themes and identity via Forma brand manifests, independent of app defaults. Initial Textus theme is balanced charcoal/bronze with own identity, not mandatory for consumers.
- TXT-023 P1: Derive backlinks and related documents from explicit links and metadata, not invented connections.

## Print and publication
- TXT-024 P0: Compose print output using pinned Folio components from the same typed model as Forma. Do not implement a separate pagination engine.
- TXT-025 P0: Print and save PDF using supported browser print capabilities; report renderer limitations without claiming deterministic PDF.
- TXT-026 P0: Compose an explicitly ordered set of documents into one publication, without modifying sources; handle missing selections visibly.
- TXT-027 P1: Rich cover pages, running headers/footers, page counters and print TOC using Folio capabilities; basic headings and section breaks in P0.
- TXT-028 P0: Preserve evidence, captions, tables, figures, links, citations and provenance; retain unsupported material visibly. Do not silently omit content.
- TXT-029 P0: Support immutable snapshots: pin every source to a commit, use consistent revision for discovery, bodies and assets, and record ordered document identities, configuration, engine/parser and dependency versions. A commit reference alone does not guarantee permanent external asset availability; flag unpinned assets.
- TXT-030 P1: Export standalone HTML and deterministic PDF with a controlled renderer; include snapshot manifest and report asset/export omissions.

## Architecture and security
- TXT-031 P0: F# domain logic and WASM-first engine with Limen browser boundary; browser effects go through Limen, no browser APIs in engine. Only minimal required interop glue; no second application state authority in JavaScript.
- TXT-032 P0: Deploy reusable public shell on GitHub Pages. No source-specific build. Validate base paths, direct navigation, reload and browser fetch/CORS behavior.
- TXT-033 P0: Fides authentication for protected mode; separately enforce authorization to publication, repository, path, search, asset and print/export endpoints on server for every request. Authentication alone is insufficient. No private bytes in public artifacts.
- TXT-034 P0: Treat Markdown, metadata and assets as untrusted. Disable or sanitize raw HTML, block scripts, event handlers and unsafe URL schemes, restrict SVG/embeds, use safe rendering and CSP. Protect backend from SSRF, traversal, oversized documents, parser exhaustion, redirects to unauthorized hosts and decompression abuse.
- TXT-035 P0: Never ship repository credentials to browser, source, configuration, URLs, cache keys or logs. Private mode uses server-held least-privilege read-only credentials, preferably installation-scoped GitHub App tokens; Fides authorization and GitHub permissions both apply.
- TXT-036 P0: Never alter or commit source documents from Textus; no write permissions needed.
- TXT-037 P0: Automated unit, integration, security, browser, accessibility and print regression tests plus deployment smoke test.
- TXT-038 P0: Pin verified compatible releases of Forma, Folio, Limen and Fides; adopt applicable Ordo/ROS engineering contracts. Record actual loaded versions and verify compatibility.

## Operational acceptance
- TXT-039 P0: A public shell can open an arbitrary permitted public repository/root at runtime with defaults, no per-repository deploy or manual index file.
- TXT-040 P0: A living publication resolves a moving ref to one commit for each view/index session; refresh adopts a new revision coherently. A snapshot never changes due to branch movement.
- TXT-041 P0: Explicit configuration is versioned and validated; unknown or unsupported settings produce diagnostics. Defaults are conservative, especially access and file scope. No credentials in configuration.
- TXT-042 P0: Provide source loading, empty, partial, offline/stale, not found, forbidden and rate-limited states with recovery options. Avoid showing private cached content when authorization cannot be confirmed.
- TXT-043 P0: Instrument fetch count, latency, cache hit, index coverage and failures without logging document text or secrets. Establish performance baselines with small and large fixtures; initial proposed budgets are first useful document within 5 seconds on a representative mobile network (warm shell, responsive provider) and warm cached navigation within 1 second; record conditions, misses and remediation. These are targets, not measured results.
- TXT-044 P0: Keep public and protected modes explicit. No database needed initially; Git is persistent source, cache is disposable. A small F# backend monolith handles private retrieval, auth and protected caching when needed.
- TXT-045 P0: Confirm no private documents/assets/search snippets leak via direct links, browser history, local storage, cache, logs, public deployment or cross-user requests; respect authorization changes. Downloads already saved by a user cannot be revoked.
- TXT-046 P0: Public repository examples must be synthetic or explicitly public; construction, personal, legal, medical and client evidence must not be included in this public repository or demo without explicit authorization.

## Added by the independent review (2026-12-14)

Each was added because the review found a failure the existing requirements did not name. Rationale and evidence are in the [independent review](../implementation/INDEPENDENT-REVIEW.md).

- TXT-068 P0: Prove successful print, not only blocked print. For a complete report, the PDF the browser produces is read back and must contain every selected document once and in the configured order, the cover, the contents, every row of a multi-page table, figure captions, footnotes and source references; no page is blank and no text lies within 0.25 in of the page edge. One document, several selected documents and the whole report are each verified, as are generated reports of at least 25, 50 and 100 pages. *Acceptance:* `tests/browser/print.spec.mjs` passes in CI with poppler installed; a missing PDF tool is a failure, not a skip.
- TXT-069 P0: A document's identity and address do not depend on which other documents are listed. Files with the same name in different folders get path-qualified identities; an explicit id is never changed. *Acceptance:* adding, removing or reordering one same-named file leaves the others' ids and URLs unchanged.
- TXT-070 P0: A protected deployment serves a non-document file only if the report configuration lists it under `assets` or it lies under a directory listed in `assetRoots`. Being under the report root with a servable file type is not sufficient. *Acceptance:* an unrelated CSV, image and PDF under the report root are absent from the manifest and return 404 to a reader who holds asset permission, including through encoded and double-encoded traversal.
- TXT-071 P0: A report assembled in the browser can be kept and reopened without a database: its complete definition is available as text that reads back to the identical report, contains no credential, and is never placed in an address. Download to a file and import from the device are part of this requirement. *Acceptance:* round-trip equality for every example configuration and for an interactively assembled one; a browser test of copy, download and import.
- TXT-072 P0 (protected mode): Images and attachments of a protected report are retrieved with the reader's authorization, without placing a token in any URL, without a public or long-lived link, and without persistent browser storage. *Acceptance:* in a protected deployment an authorized reader sees inline images and can open attachments; the same URLs return 401 without authorization and 403 for a reader of a different publication.
- TXT-073 P0: The evaluation never reports unqualified readiness while a P0 requirement is unmet or blocked. It reports functional completeness, document fidelity, visual presentation, print quality, runtime performance, accessibility, security, deployment readiness and operational usability separately, and a category cannot score above the share of its P0 requirements that are met. *Acceptance:* `docs/evidence/evaluation/report.md` shows the nine categories and a verdict derived from `docs/implementation/readiness.json`.
- TXT-074 P1: A documented F# contract lets another application supply documents and assets directly (no Git repository), producing the same publication model, views and print output. *Acceptance:* a worked example and a test that builds a report from in-memory documents.

## Release gate
Public preview can ship before protected mode with private functionality disabled and clearly marked. Full initial release requires all P0 acceptance evidence or explicit owner-approved exceptions. Demonstrate live source edit without redeployment, direct link reload, complete/partial search, revision pinning, source/asset fidelity, mobile accessibility, print fidelity and private access denial. Do not present a batch-generated mockup as a runtime implementation.
