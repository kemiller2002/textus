# Textus implementation register

Status vocabulary: **planned** (not started), **implemented** (code exists),
**tested** (automated tests pass locally), **verified** (tests plus captured
evidence such as screenshots or PDFs), **deployed** (verified on the live
public shell), **blocked** (cannot proceed without an owner decision or
external access; see [BLOCKERS.md](BLOCKERS.md)).

A requirement is only marked verified when the evidence column names a test
or artifact. Test names refer to
[`tests/Textus.Tests`](../../tests/Textus.Tests) (F#, xunit) and
[`tests/browser/reader.spec.mjs`](../../tests/browser/reader.spec.mjs)
(Playwright, real WASM build). Screenshots live in
[`docs/evidence/screenshots`](../evidence/screenshots). The full
requirement-to-test map is in [TRACEABILITY.md](TRACEABILITY.md); decisions
are in [DECISIONS.md](DECISIONS.md).

Live deployment status is recorded in the "Deployment" section at the end;
until that section says otherwise, nothing here is **deployed**.

## Core requirements (TXT-001 – TXT-046)

| ID | Status | Files | Evidence | Defects / notes | Next |
|---|---|---|---|---|---|
| TXT-001 | verified | `Core/Provider.fs`, `App/Update.fs` | EngineScenario S01, S05; browser S01, S05 | Read-only: only GET requests are issued (`Bridge.httpEffect`) | — |
| TXT-002 | tested (public, server) / blocked (live private) | `Core/ReportConfig.fs`, `App/Update.fs` (`apiBase`), `src/Textus.Server` | S18; server ApiTests | Needs hosting, App, sign-in (B-001, B-002, B-007) | Deploy |
| TXT-003 | tested | `Core/ReportConfig.fs`, `App/Views.fs` (picker), `App/Route.fs` | Config tests; browser "repository selection works without a terminal"; screenshot 09 | Branch/tag/commit via `ref`; single file via picker selection | — |
| TXT-004 | implemented | `Core/Provider.fs` (recursive tree, `Truncated`) | S16 never claims complete; unit tests on listing | Include/exclude filters are per-document; glob filters not yet | Glob include/exclude |
| TXT-005 | planned | — | — | One source per report | Multi-source config |
| TXT-006 | partial | `ReportConfig.SourceConfig.Supplied` | — | Supplied source type modelled; no local-file adapter in the shell | Local file adapter via Limen |
| TXT-007 | verified | `web/index.html` startup, `App/Views.fs` states | browser "startup is never blank"; screenshot 00 | — | — |
| TXT-008 | tested | `App/Update.fs` | S01/S02 (tree first, bodies on demand) | Background fetch of remaining documents is bounded by the configured list | — |
| TXT-009 | tested | `App/State.fs` cache, `App/Update.fs` | S19 (blob + parser key, public only); S05b | TTL `cacheDurationSeconds` parsed; revalidation is on refresh/route | — |
| TXT-010 | tested | `Core/Markdown.fs`, `Core/Yaml.fs` | Markdown tests (tables, tasks, front matter, malformed front matter) | — | — |
| TXT-011 | tested | `Core/Paths.fs`, `Core/Composition.fs` | Path tests; "cross-document links resolve"; "missing heading anchor is unresolved" | — | — |
| TXT-012 | tested | `Core/Model.fs`, `Core/Markdown.fs` | Markdown tests; "every synthetic fixture document parses" | — | — |
| TXT-013 | verified | `Core/Validation.fs`, `App/Views.fs` | S16, S16b; screenshot 05 | — | — |
| TXT-014 | partial | `Core/Markdown.fs` | footnotes test (P0 via TXT-054) | Mermaid/math preserved visibly as code, not rendered | Upstream renderer decision |
| TXT-015 | verified | `web/styles/textus.css` (Forma tokens only), `tools/build-site.sh` | Brand test S10/S11; screenshots 01–04 | Forma 1.6.0 consumed from release, not copied | — |
| TXT-016 | tested | `App/Views.fs` (report nav, pager) | S01 | Navigation follows configured order, not directories | — |
| TXT-017 | tested | `Core/Markdown.fs` anchors, `Views` outline | "headings get GitHub-style unique anchors" | — | — |
| TXT-018 | verified | `App/Route.fs`, `Engine/Dispatch.fs` | Route tests; browser S06 (direct URL, reload, back/forward) | Hash routes on Pages (D-004) | Verify live |
| TXT-019 | planned | — | — | Search not implemented | Bounded in-browser index |
| TXT-020 | tested | `web/styles/textus.css`, `Views.fs` | browser axe test; S13 keyboard; screenshots 06–08 | Automated axe only; no manual screen-reader pass recorded | Manual AT review |
| TXT-021 | tested | `Views.fs` revision panel | S05, S20 | Fetch time vs commit time shown separately; unknown labelled | — |
| TXT-022 | verified | `Core/Brand.fs`, `web/vendor/forma/brands` | S10/S11; screenshots 01 vs 04 | Textus app identity uses Echelon; HelixNote mark is B-003 | — |
| TXT-023 | planned | — | — | P1 | — |
| TXT-024 | verified | `Views.printView`, `web/styles/folio-theme-adapter.css` | browser S08, S09 (PDF in test-results) | Folio 0.4.3 custom elements | — |
| TXT-025 | verified | `web/tree-adapter.js` (print counter) | browser S08 | Native browser print; renderer limits documented in print view | — |
| TXT-026 | verified | `Core/Composition.fs` | S02, S03/S04; screenshot 03 | — | — |
| TXT-027 | partial | `web/styles/print.css` | S08 PDF | Cover + TOC via Folio; page numbers via `@page` margin boxes (Chromium); Folio has no P1 adapter (U-002) | Upstream Folio |
| TXT-028 | tested | `Render.fs`, `Composition.fs` | "malicious markdown renders inert", "raw HTML is preserved as visible source" | — | — |
| TXT-029 | tested | `Core/Snapshot.fs` | "snapshot manifest records revisions, blobs and versions"; S20 | — | — |
| TXT-030 | planned | — | — | P1 | — |
| TXT-031 | verified | `Engine/*`, `Wasm/Program.cs`, `web/main.js`, `web/tree-adapter.js` | LimenBridge tests; all browser tests run the real WASM | JS is kernel wiring plus one governed adapter (D-002) | — |
| TXT-032 | implemented | `.github/workflows/pages.yml`, `tools/build-site.sh` | Local `/textus/` base-path server in browser tests | Pages not enabled (B-004) | Deploy + live check |
| TXT-033 | tested (server) / blocked (deploy, sign-in) | `src/Textus.Server/*` (Fides 0.3.0 identity, `Access.decide`) | `Textus.Server.Tests` ApiTests: every route 401/403/503 called directly; per-kind authorization; no reads before authorization | Reader sign-in via Fides.Client not wired (B-007); not deployed (B-001) | Fides.Client in shell |
| TXT-034 | tested | `Core/Html.fs`, `web/tree-adapter.js`, CSP in `web/index.html` | Security tests; browser S17 | — | — |
| TXT-035 | tested | `Engine/Bridge.fs` (`Credentials Omit`); `Server/GitHubPorts.fs` (Fides `ServiceToken.mint`, one repository, `contents`/`metadata` read) | "a report route requests GitHub without credentials"; server "logs never carry tokens" | App key read from a mounted file only; real App not created (B-002) | — |
| TXT-036 | verified | `Engine/Bridge.fs` (GET only) | LimenBridge tests | — | — |
| TXT-037 | tested | `tests/**`, `.github/workflows/ci.yml` | 71 F# + 19 browser tests pass locally | Deployment smoke test pending deploy | Live smoke |
| TXT-038 | tested | `tools/fetch-dotnet-deps.sh` (sha256 pins: Limen 0.9.1, Fides 0.3.0, Fides.Hosting 0.3.0), `package.json`, `package-lock.json` | Build fails on checksum mismatch | — | — |
| TXT-039 | verified | `Views.fs` picker, `Update.fs` | browser phone selection test; screenshot 09 | — | — |
| TXT-040 | tested | `Update.fs` session generations | S05, S05b, S07, S20 | — | — |
| TXT-041 | tested | `Core/ReportConfig.fs` | Config tests (version, unknown keys, defaults private) | — | — |
| TXT-042 | tested | `Views.fs` states | S16, S18, rate-limit tests (unit + browser) | Offline/stale shown as fetch failure | — |
| TXT-043 | partial | `App/State.fs` counters | — | Fetch/cache counters exist; no baseline numbers recorded | Perf baseline |
| TXT-044 | implemented | `src/Textus.Server` (single ASP.NET Core process) | Host test; no database | Not deployed (B-001) | Host |
| TXT-045 | tested | `Update.fs` cache policy; `Server/Api.fs` headers | S18, S19; server: no-store/noindex on every response, manifest hides unlisted files, traversal 404, cross-publication 403 | Live verification pending deploy | — |
| TXT-046 | verified | `examples/helix-note-synthetic` | Fixture is fictional; Pages guard rejects .md/.yaml in site | — | — |

## HelixNote report publishing (TXT-047 – TXT-067)

| ID | Status | Files | Evidence | Defects / notes | Next |
|---|---|---|---|---|---|
| TXT-047 | verified | `Core/ReportConfig.fs`, fixture `textus.report.yaml` | "the fixture configuration is valid and ordered"; S01 | — | — |
| TXT-048 | verified | `Views.fs` picker, `Route.fs` | browser phone selection test; screenshot 09 | — | — |
| TXT-049 | verified | `Views.fs` (individual, combined, print) | S01, S02, S08, S09 | One model, three projections | — |
| TXT-050 | tested | `Route.fs`, `Views.fs` view switch | S06; route round-trip | — | — |
| TXT-051 | verified | `Composition.fs`, picker reorder | S03/S04 (unit + browser) | — | — |
| TXT-052 | tested | `Views.fs` cover/contents | S02 | Only configured/source metadata shown | — |
| TXT-053 | tested | `Composition.fs` | "combined view namespaces every id uniquely" | — | — |
| TXT-054 | tested | `Markdown.fs` | footnotes, alerts tests | — | — |
| TXT-055 | verified | `Views.fs` coverage | S02, S16; screenshot 03 | — | — |
| TXT-056 | verified | `Update.fs` | S05 browser (source change, no redeploy), S20 | — | Live check on main |
| TXT-057 | verified | `web/index.html`, `build-site.sh` | screenshots 01–05 | Forma 1.6.0, Folio 0.4.3 pinned | — |
| TXT-058 | verified | `Core/Brand.fs`, `folio-theme-adapter.css` | S10/S11 (screen + `--ef-print-*` differ) | — | — |
| TXT-059 | partial | `vendor/echelon` | Echelon theme 1.1.3 verified checksum | No approved HelixNote mark (B-003) | Owner asset |
| TXT-060 | verified | `Views.fs` | screenshots 01 vs 04 | — | — |
| TXT-061 | verified | `Views.fs`, `textus.css` | screenshots 01–03, 06–08 | — | — |
| TXT-062 | verified | browser S10/S11 | computed style assertions across screen and print | — | — |
| TXT-063 | tested | `Render.fs` | no inferred relationships; content rendered as authored | — | — |
| TXT-064 | tested | `Render.fs`, `Validation.fs` | S09 (missing asset blocks), screenshot 05 | Originals linked; previews labelled | — |
| TXT-065 | verified | `Views.printView`, `print.css` | S08/S09 PDFs | Page numbers renderer-dependent (U-002) | — |
| TXT-066 | verified | `Validation.fs`, `Views.fs` | "validation reports what the fixture is missing and blocks formal print"; screenshot 05 | — | — |
| TXT-067 | tested (server) / blocked (deploy) | `Update.fs`, `ReportConfig` (private default), `src/Textus.Server` | S18, S19; server ApiTests | B-001, B-002, B-007 | Deploy |

## Deployment

| Target | Status | Evidence | Blocker |
|---|---|---|---|
| Public shell, GitHub Pages (`/textus/`) | blocked | Merged to `main` as 544bfb3. Deploy run 49152451194 built and passed all tests, then `configure-pages` failed: "Create Pages site failed … Resource not accessible by integration". | B-004: the owner must set Settings → Pages → Source: GitHub Actions, then re-run the workflow |
| Protected backend | built and tested, not deployed | `tests/Textus.Server.Tests` (37 tests); [PROTECTED-MODE.md](../deployment/PROTECTED-MODE.md) | B-001, B-002, B-007 |
