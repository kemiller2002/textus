# Textus architecture

Status: initial design baseline. Follow the normative TXT requirements. Verify actual installed library contracts before implementation.

## Components and ownership

- Textus.Core (F#): source identity, resolved revisions, typed document AST, diagnostics, navigation, links, search, publication composition, configuration validation, state transitions and renderer projections. No browser APIs or network calls.
- Textus.Web (F#/.NET WASM): application engine hosted behind Limen. Limen owns browser capabilities (fetch, history, DOM, storage); engine owns decisions and state. Minimal interop only. Forma owns screen presentation and brand-neutral styles. Folio owns print components and native print layout.
- Textus.Server (F# monolith, protected mode): Fides session integration, publication authorization, GitHub read-only credential handling, provider proxy, cache partitioning, optional controlled PDF service later. No mandatory database, Kubernetes or Terraform.
- Textus.Tests: pure unit fixtures, provider contract fakes, integration, browser/accessibility and print tests. Do not require private credentials for routine CI.

## Publication operations

The [publication operations requirements](../requirements/PUBLICATION-OPERATIONS.md) govern two deployment modes: direct public directory access without a registry, and registered publications with a durable runtime-managed registry in the approved backend. Keep registry configuration generation, resolved source revision, parsed content and brand projection independent. Enforce management roles and source grants before protected metadata retrieval. Separate manifest, parsed-document and composition caches; reuse only verified compatible data within the authorized scope. Support periodic active-view revalidation, explicit Get latest operations, immutable snapshots and an authorized producer contract for Helix Note. The registry store and endpoint shapes remain implementation decisions. No source repository writes or per-report deployments.

## Runtime flow

1. Validate publication configuration or derive defaults from user-selected source.
2. Resolve branch/tag to a commit SHA (or validate supplied SHA). Discover allowed tree paths and metadata with pagination and completeness tracking.
3. Build navigation and route mapping from the tree. First document is fetched lazily. Show meaningful shell, progress and recovery states.
4. Fetch bytes at resolved commit, verify size/type, parse into normalized document nodes with provenance; resolve references and produce diagnostics.
5. Project same model into Forma semantic HTML or ordered Folio print composition. Never trust source HTML directly.
6. Build search index in bounded background work across authorized files. Index completeness is explicit. Navigation must not wait for full corpus indexing.
7. Revalidate moving refs after TTL or manual refresh. Resolve fresh tree and atomically switch view/index revision; do not combine inconsistent commits. Invalidate derived indexes and changed content by immutable source identities. Preserve old public view with stale indicator when appropriate; private content requires current authorization.

## Typed contracts (initial design, not fixed API)

SourceSpec = provider + owner/repository + requested ref + allowed root + filters + source ID.
ResolvedSource = SourceSpec + commit SHA + completeness + provider capabilities.
DocumentIdentity = source ID + commit SHA + normalized relative path.
Document = identity + metadata + blocks + diagnostics + optional source ranges.
Block/Inline = discriminated unions for headings, text, lists, tables, quotes, code, links, images, thematic breaks, unsupported nodes.
Publication = identity + title + ordered sources + navigation policy + branding + feature policy + access policy.
Snapshot = normalized publication configuration + resolved revisions + ordered document identities + asset manifest + engine/parser/renderer versions + creation time and explicit incompleteness.
Provider results distinguish not found, unauthorized, forbidden, rate limited, incomplete, unavailable and invalid data. Never encode failure as an empty successful collection.

## Routing and link resolution

Use an explicit stable route scheme, initially hash routes for Pages unless a tested alternative is preferable. Use source IDs to avoid multi-source path collisions. Decode and normalize once, reject traversal outside configured roots, preserve exact case, and encode paths/anchors separately. Stable duplicate-heading suffixes; support document deep links, anchors, back/forward and reload. Distinguish README index route from source path without rewriting source. Resolve assets at the pinned revision. External references are not implicitly fetched or proxied.

## Deployment and threat boundary

Public shell may fetch only allowed public GitHub resources and use public cache. No secret, private configuration, private path listing, body or asset may enter the GitHub Pages artifact. Protected shell uses authenticated server routes and never directly requests private GitHub data with a browser-held repository token. Authorization applies to every document, list, search and asset request and print/export. Deny by default. Server restricts upstream to validated providers/paths; no generic URL proxy. Cache keys must include permission scope where applicable and be invalidated on revocation. Avoid persistent browser storage for private content by default. Disable raw HTML or sanitize to a strict allowlist; block active SVG/HTML and unsafe schemes. Apply CSP and resource limits. Use synthetic fixtures in public tests.

## Configuration and default behavior

Versioned textus.yaml is optional; source can be supplied interactively or as an explicit permitted public route. No source configuration can grant authority. Default to read-only, automatic navigation, on-demand body retrieval, safe Markdown subset, no external active embeds, public access only for explicitly public sources, conservative limits and 300s moving-ref revalidation (proposed default). Explicit order and labels override automatic discovery. Unknown configuration keys cause clear diagnostics. Private configurations are stored/served only on authorized server.

## Relationship with other Echelon systems

Forma: consume published semantic patterns, CSS, tokens and themes; no cloned design system. Folio: shared model to print semantics, native pagination and capability tiers; no custom pagination engine. Limen: use installed compatible runtime boundary and verify engine isolation. Fides: identity/session, not a substitute for source-level authorization. Echelon Knowledge Store: align with Markdown+front matter findings and reuse stable compatible contracts only; do not require an unreleased compiler. Ordo/ROS: install applicable verified governance baselines. No new business rules in browser glue.

References: https://github.com/kemiller2002/forma ; https://github.com/kemiller2002/folio ; https://github.com/kemiller2002/limen ; https://github.com/kemiller2002/echelon-knowledge-store .
