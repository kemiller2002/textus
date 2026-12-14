# Rapid implementation plan

Goal: deliver a real runtime public preview quickly and progress to protected production release. All stages produce working code and tests, not just research. P0 requirements remain full release gates; stage sequencing is not a waiver.

## Immediate owner-directed priority: Helix Note report slice

Follow [Helix Note report publishing](../requirements/HELIX-NOTE-REPORT-PUBLISHING.md), TXT-047–067. Deliver a synthetic branded six-file report as the first visible acceptance case, not a generic file browser. Within M1/M2 implement explicit runtime file selection and ordering, individual and combined views, shared source revision, Forma/Folio CSS token brand mapping, and Folio print for one or all sections. Exercise two brand configurations and mobile usage. Advance a protected report vertical slice immediately after the public synthetic report works; do not wait for advanced search, generalized publishing profiles or editorial tools. Full production gates remain in force. Do not use real sensitive data before protected authorization is verified.

## Immediate external directory workflow

Implement [TXT-068–088](../requirements/DIRECTORY-PUBLISHING.md) as part of M1/M2 remediation: paste a directory URL from a separate content repository, discover documents without a manifest, render individual/combined/print views, open a direct publication link, and re-discover changes on refresh. Provide runtime registration by key/repository/ref/directory, persistent resolution across devices, and explicit Get latest (report) and Get latest file controls. A file refresh prioritizes the selected file while reconciling publication revision; do not mix revisions. Test immutable snapshot behavior, real provider failures, and credential separation. Explicit selection remains optional. Do not copy content into Textus or require installation or a build in the content repository. Verify two independent external public sources and protected synthetic scope. Local directory import must not delay GitHub directory support.

## Publication lifecycle gate

Implement [TXT-089–098](../requirements/PUBLICATION-OPERATIONS.md) alongside directory publishing. Direct public mode ships independently of backend approvals; registered mode must demonstrate durable key resolution across devices and restarts, authorized administration, cache reuse, periodic and manual refresh, consistent snapshots and the Helix Note producer contract. Keep portable archived exports subsequent. Do not defer successful complete report printing or protected retrieval for general-purpose publishing expansion.

## Mandatory styling gate

Implement [TXT-099–116](../requirements/VARIABLE-DRIVEN-STYLING.md) as part of the immediate Helix Note report remediation. Audit current CSS and generated markup, migrate hardcoded appearance values (including numeric print and layout values) to canonical Forma/Folio or documented semantic tokens, establish a trusted brand contract, and prove runtime theme changes with screenshots, computed styles and actual complete-report PDFs. Implement editable theme source alongside Markdown source, runtime retrieval of approved compatible variable definitions and assets, independent Get latest styling and Get latest all, revision reporting, and pinned snapshot styling. Prove no content reparse or shell deployment is required for theme-only updates. CI must enforce the expanded token contract; no report-specific code, copied CSS or content changes for branding.

## Canonical Forma remediation

Implement [TXT-120–124](../requirements/VARIABLE-DRIVEN-STYLING.md#canonical-forma-and-professional-report-acceptance-txt-120124) as part of the immediate styling gate. Audit all screen components and local tokens, migrate equivalent custom implementations to Forma, track remaining reusable gaps upstream, preserve Folio for print, and verify the professional-report theme on the actual running application and complete PDFs. Add canonical component conformance to CI. The theme file is committed; acceptance remains unmet until the audit and runtime evidence are complete.

## M0: establish foundations
- Inspect current Echelon releases and governing instructions; pin compatible versions and record evidence. Install applicable ROS/Ordo, build F# solution and WASM/Limen boundary, CI build/test and Pages deployment. Use synthetic test repository content. Verify actual deployed shell and nonblank startup.
- Avoid inventing unsupported Forma/Folio APIs. Document blockers with exact version and repro; implement minimal standards-based fallback only where explicit and tracked.

## M1: first end-to-end slice
- Given public GitHub repo/ref/path, resolve SHA, fetch Markdown at runtime, parse to F# AST, render accessible Forma content and Folio print view. Browser print/save PDF.
- Tests: edit synthetic source after shell deployment and see new content after refresh without any shell build or deploy. Same AST renders both modes. Verify real device-sized viewport, navigation reload, safe URLs and escaped malicious source. No mock-only completion.
- Acceptance: TXT-001,003,007,010,012,015,020,024,025,031,032,034,036,038 in first vertical slice scope.

## M2: repository as a publication
- Discover recursive tree with completeness, build hierarchy, resolve README, deep links, anchors, assets, relative paths and metadata. Add bounded lazy loading, cache/revalidation, diagnostics and validated optional configuration. Deploy public preview.
- Tests: nested folders, duplicate headings, spaces/unicode/case paths, relative image and attachment links, missing targets, large/truncated tree, rate-limit response, branch movement, stable source SHA, browser back/forward, mobile navigation. Ensure first document renders before downloading corpus.
- Acceptance: TXT-004,008,009,011,013,016–018,021,022,039–042,043 performance instrumentation.

## M3: searchable and reproducible publications
- Full text index with coverage, ordered multi-document composition, revision-pinned snapshots, source/caption/citation fidelity, print tests. Public preview supports all public P0 functionality.
- Tests: search known term in unloaded document; show partial index until complete; refresh removes stale results; snapshot remains unchanged after branch edit; all selected print sections, figures and provenance present, no clipped content without diagnostic.
- Acceptance: TXT-019,026,028,029 plus complete applicable public requirements.

## M4: protected publications
- Fides auth and separately authorized read-only GitHub access through minimal F# backend. Restrict per-publication/root/path, assets and search. No browser repo token. Partition cache, fail closed, logout/revocation behavior, audit without source content.
- Negative tests: unauthenticated requests, unauthorized user, direct document/asset routes, source/path tampering, cache cross-user access, stale auth, log/build inspection, private content in public search or service-worker storage. Validate no sensitive content in fixtures or public deploy.
- Acceptance: TXT-002,033,035,044–046. Do not enable real private sources until tests pass and owner authorizes access.

## M5: full production release
- Trace all TXT-001–116 P0 requirements to test/evidence or explicit owner exception; leave P1 tracked. Verify performance budgets under documented conditions, keyboard/manual accessibility, print renderer limitations, CI, public Pages and protected deployment smoke tests.
- Choose approved real public corpus first. Private construction evidence is a proposed acceptance corpus only, not authorized for public publication or fixture copying.
- Deliver README quickstart, deployment instructions, example config, diagnostics and release notes. Report exact tested versions and known limitations. Release status distinguishes implemented, verified, deployed and blocked.

## Priority after baseline
P1: multi-source repositories, additional provider adapters, Mermaid/math/footnotes, backlinks, richer Folio reports, standalone HTML and deterministic PDF. Do not block M1 on these.

## Decision register (initial)
D-001: Runtime rendering, never per-publication build required (owner direction).
D-002: F# WASM-first with Limen, Forma and Folio shared model (Echelon direction).
D-003: Git canonical; no mandatory database (proposed).
D-004: Public preview precedes private deployment; deny private data until Fides and server authorization verified (security constraint).
D-005: Browser PDF first; deterministic server PDF deferred P1 (proposed).
D-006: Proposed TTL and performance budgets are starting points to validate, not measured results.
D-007: Repository is public; do not include actual private report or evidence details (security constraint).
Open: exact parser dependency, supported version pins, route scheme, GitHub App credential provisioning, protected host and Fides deployment contracts. Resolve technical choices with tests; owner input required only for credentials, authorization, hosting/account decisions or requirement exceptions.
