# Requirement and scenario traceability

Unit and integration tests: `tests/Textus.Tests` (run with
`dotnet test tests/Textus.Tests`). The engine scenario tests drive the real
`Update.update` loop against a pure GitHub double, so they cover the full
state machine without a browser.

Browser tests: `tests/browser/reader.spec.mjs` (run with
`npx playwright test --trace off` after `tools/build-site.sh`). They load the
published WebAssembly site under `/textus/` and answer GitHub requests from
`tests/browser/support/github-double.mjs`, which serves the synthetic
fixture in `examples/helix-note-synthetic`.

## Acceptance scenarios

| # | Scenario | F# test (EngineScenarioTests unless noted) | Browser test | Evidence |
|---|---|---|---|---|
| S01 | Open each document | `S01 every document opens individually` | `S01 every document opens from the contents` | screenshot 02 |
| S02 | Combined view | `S02 combined view shows every document in order with boundaries` | `S02 the combined view is continuous, ordered and complete` | screenshot 03 |
| S03 | Reorder | `S03 reordering the configuration reorders the report without redeploying` | `S03/S04 reorder and exclude through configuration only` | — |
| S04 | Exclude | `S04 excluding a document removes it from every view` | same as S03 | — |
| S05 | Refresh after a source change, no redeploy | `S05 …at a new revision`, `S05b refresh with no change keeps the session` | `S05 a source change appears on refresh with no redeploy` | — |
| S06 | Direct URLs | `S06 a direct document URL loads the document on first open (reload)` | `S06 direct URLs, reload and browser history` | — |
| S07 | Rapid navigation | `S07 rapid navigation between reports ignores stale answers` | `S07 rapid navigation settles on the last choice` | — |
| S08 | Print one | `S08 printing one document is ready when it is loaded` | `S08 print one document through Folio, chrome excluded` | PDF in `test-results/` |
| S09 | Print all (gated) | `S09 printing the complete report is blocked while a required asset is missing` | `S09 printing the complete report is gated on missing content` | screenshot 05 |
| S10 | Second brand | `S10 a second brand changes the projected brand only` | `S10/S11 a second brand changes Forma and Folio together` | screenshots 01, 04 |
| S11 | Forma and Folio both change | — | same as S10 (computed `--ef-print-*` and screen styles) | — |
| S12 | Mobile | — | `S12 <device>: readable with no horizontal scrolling` (iPhone, 320px, tablet) | screenshots 06–08 |
| S13 | Keyboard | — | `S13 keyboard: skip link, contents and focus on navigation` | — |
| S14 | Reload | `S06 …(reload)` | `S06 direct URLs, reload and browser history` | — |
| S15 | Individual/combined switch keeps report identity | `RouteTests: routes round-trip through the hash` | `S02` (switch from document) | — |
| S16 | Incomplete retrieval | `S16 incomplete retrieval is never presented as complete`, `S16b …reported missing` | `S16 incomplete retrieval is shown, never presented as complete` | — |
| S17 | Malicious Markdown | `SecurityTests: malicious markdown renders inert`, `hostile nesting is bounded…` | `S17 malicious Markdown stays inert` | — |
| S18 | Unauthorized access | `S18 an unauthorized protected report fails closed` | — (protected server not deployed, B-001) | — |
| S19 | Cache isolation | `S19 public documents are cached by blob, protected ones never` | — | — |
| S20 | Immutable behaviour | `S20 an immutable report pins its commit and never re-resolves the ref` | — | — |

Additional browser checks: startup is never blank (screenshot 00), rate
limiting is explained, axe has no serious violations on cover and document,
and repository selection works on a phone without a terminal
(screenshot 09).

S18 currently proves only the client half: the shell refuses to render a
private report without an authorized backend. Server-side deny-by-default per
resource kind remains open until the protected backend exists.

## Requirements

The per-requirement map, with status, is the evidence column of
[IMPLEMENTATION-REGISTER.md](IMPLEMENTATION-REGISTER.md).
