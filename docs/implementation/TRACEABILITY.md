# Requirement and scenario traceability

Unit and integration tests: `tests/Textus.Tests` (run with
`dotnet test tests/Textus.Tests`). The engine scenario tests drive the real
`Update.update` loop against a pure GitHub double, so they cover the full
state machine without a browser.

Browser tests: `tests/browser/reader.spec.mjs`, `print.spec.mjs`, `search.spec.mjs` and `directory.spec.mjs` (run with
`npx playwright test --trace off` after `tools/build-site.sh`). They load the
published WebAssembly site under `/textus/` and answer GitHub requests from
`tests/browser/support/github-double.mjs`, which serves the synthetic
fixtures in `examples/helix-note-synthetic` (deliberately incomplete) and
`examples/ordinary-markdown-synthetic` (complete).

## Acceptance scenarios

| # | Scenario | F# test (EngineScenarioTests unless noted) | Browser test | Evidence |
|---|---|---|---|---|
| S01 | Open each document | `S01 every document opens individually` | `S01 every document opens from the contents` | screenshot 02 |
| S02 | Combined view | `S02 combined view shows every document in order with boundaries` | `S02 the combined view is continuous, ordered and complete` | screenshot 03 |
| S03 | Reorder | `S03 reordering the configuration reorders the report without redeploying` | `S03/S04 reorder and exclude through configuration only` | — |
| S04 | Exclude | `S04 excluding a document removes it from every view` | same as S03 | — |
| S05 | Refresh after a source change, no redeploy | `S05 …at a new revision`, `S05b refresh with no change keeps the session` | `S05 a source change appears on refresh with no redeploy` | — |
| S05c | Revalidate after the cache duration | `S05c navigating after the cache duration revalidates a living report, and not before` | — | — |
| S06 | Direct URLs | `S06 a direct document URL loads the document on first open (reload)` | `S06 direct URLs, reload and browser history` | — |
| S07 | Rapid navigation | `S07 rapid navigation between reports ignores stale answers` | `S07 rapid navigation settles on the last choice` | — |
| S08 | Print one | `S08 printing one document is ready when it is loaded` | `S08 print one document through Folio, chrome excluded` | PDF in `test-results/` |
| S08b | Print one or several, gated | `S08b printing one or several documents is blocked by a missing asset they reference` | — | — |
| S09 | Print all (gated) | `S09 printing the complete report is blocked while a required asset is missing` | `S09 printing the complete report is gated on missing content` | screenshot 05 |
| S10 | Second brand | `S10 a second brand changes the projected brand only` | `S10/S11 a second brand changes Forma and Folio together` | screenshots 01, 04 |
| S11 | Forma and Folio both change | — | same as S10 (computed `--ef-print-*` and screen styles) | — |
| S12 | Mobile | — | `S12 <device>: readable with no horizontal scrolling` (iPhone, 320px, tablet) | screenshots 06–08 |
| S13 | Keyboard | — | `S13 keyboard: skip link, contents and focus on navigation` | — |
| S14 | Reload | `S06 …(reload)` | `S06 direct URLs, reload and browser history` | — |
| S15 | Individual/combined switch keeps report identity | `RouteTests: routes round-trip through the hash` | `S02` (switch from document) | — |
| S16 | Incomplete retrieval | `S16 incomplete retrieval is never presented as complete`, `S16b …reported missing` | `S16 incomplete retrieval is shown, never presented as complete` | — |
| S17 | Malicious Markdown | `SecurityTests: malicious markdown renders inert`, `hostile nesting is bounded…` | `S17 malicious Markdown stays inert` | — |
| S18 | Unauthorized access | `S18 an unauthorized protected report fails closed`; `Textus.Server.Tests` ApiTests and AccessTests (deny by default per resource kind) | — (no browser sign-in, SR-002; not deployed, B-001) | — |
| S19 | Cache isolation | `S19 public documents are cached by blob, protected ones never` | — | — |
| S20 | Immutable behaviour | `S20 an immutable report pins its commit and never re-resolves the ref` | — | — |

| S21 | Print a complete report | `IngestionTests: the complete report is ready to print` | `print.spec`: complete report, several selected, one document; PDF text read back | `docs/evidence/print/`, [PRINT-VERIFICATION.md](../evidence/PRINT-VERIFICATION.md) |
| S22 | Long reports | — | `print.spec`: 12, 25 and 50 generated documents (51, 104, 205 pages) | `docs/evidence/print/long-*.json` |
| S23 | Full-text search | `SearchTests` (terms, phrases, footnotes, coverage, bounds, escaping) | `search.spec`: navigate to section, shareable address, partial coverage, refresh, inert matches, keyboard and axe, phone | screenshots 10, 11 |
| S24 | Ordinary Markdown not written for Textus | `IngestionTests` (9 documents: no source word lost, same-named files, Unicode names, links, unsupported syntax visible) | `print.spec`, `search.spec` phone test; evaluation check `fidelity` | — |
| S25 | Same-named files | `ConfigTests` path-qualified ids; `IngestionTests` distinct addresses | — | — |
| S26 | Unrelated files are not assets | `AccessTests` (3), `ApiTests: unrelated files under the report root are not served as assets` | — | [SECURITY-REVIEW.md](SECURITY-REVIEW.md) SR-001 |
| S27 | Keep and reopen a report | `ConfigTests`: written configuration reads back to the same report (5 cases) | — (not yet in a browser test) | — |
| S28 | A directory becomes a report with no configuration | `DiscoveryTests`: discovery rules, exclusions with reasons, natural order, README first, top level only, generated title | `directory.spec`: phone, pasted address, cover, combined, print | screenshot 12; `docs/evidence/real-github/` |
| S29 | Directory changes arrive without deployment | `DiscoveryTests`: added and removed files on refresh | `directory.spec`: a new file joins on "Get latest" | — |
| S30 | Refs as GitHub really answers them | `DiscoveryTests`: a branch name containing a slash; default branch; unknown ref (422) | `directory.spec`: default branch and empty directory | `docs/evidence/real-github/result.md` (branch with a slash) |
| S31 | Fixed snapshot of a living directory report | `DiscoveryTests`: a living directory report offers a fixed snapshot; a pinned report does not follow | — | — |
| S32 | Styling is a run-time input | `ThemeTests`: a report that names a theme has it retrieved from the approved source and applied; the shipped synthetic themes are valid and differ in every token | `theme.spec`: two themes, one unchanged report, computed styles differ; printed PDFs differ in page size and margins | `docs/evidence/theme/screen.json`, `print.json`; screenshots 13, 14 |
| S33 | Get latest styling, Get latest all | `ThemeTests`: applies a changed theme without fetching or parsing any document; unchanged; Get latest all checks content and styling independently | `theme.spec`: Get latest styling changes the styling without fetching any document | — |
| S34 | A theme is data, refused whole when unsafe | `ThemeTests`: 12 validator tests (selectors, imports, URLs, unknown tokens, types, cycles, size); invalid newer theme keeps the last valid one; an address cannot name a theme outside the approved source | `theme.spec`: hostile theme refused under the unchanged CSP; the address cannot supply CSS | — |
| S35 | No visual literal outside the token layer | — | — | CI "Token hygiene" self-test and check; `tools/token-inventory.mjs --check` |
| S36 | A reader's own token opens a private repository, goes only to the GitHub API, and is in no address, storage, markup or log (D-024) | TokenTests (12) | `token.spec` (2, private-repository double) | No real token used; SR-011 |

Additional browser checks: startup is never blank (screenshot 00), rate
limiting is explained, axe has no serious violations on cover and document,
and repository selection works on a phone without a terminal
(screenshot 09).

S18 is proved in two halves that have never met: the shell refuses to render
a private report without an authorized backend, and the server denies by
default per resource kind in its own tests. No test signs a reader in through
a browser, because the shell cannot yet send a token (SR-002) and nothing is
deployed.

What the tests do not cover, stated so that a pass is not over-read: all
browser tests run in Chromium only; GitHub is a double at the network
boundary in CI (the real API is exercised only by `tools/verify-real-github.mjs`, run by hand, against this repository's own public directories); Fides identity is a test
double in the server tests; no test runs against a deployed site.

## Requirements

The per-requirement map, with status, is the evidence column of
[IMPLEMENTATION-REGISTER.md](IMPLEMENTATION-REGISTER.md).
