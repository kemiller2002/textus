# Performance measurements

All figures are from Chromium on the CI runner or the review container, with GitHub replaced by a double on the same machine. Network time is therefore close to zero except where the evaluation throttles it; real GitHub will be slower. Reproduce with `node tools/evaluate.mjs` and `node tools/measure-scale.mjs`.

## Six-document report (evaluation, CI run of 2026-12-14)

| Measure | Value |
|---|---:|
| First contentful paint | 0.25 s |
| Engine ready (10 Mbit/s, 40 ms, gzip) | 2.5 s |
| Cover readable | 2.9 s |
| All six documents loaded | 3.6 s |
| Cover with no compression | 5.8 s |
| Download, gzip | 2.4 MiB (2.1 MiB is the .NET runtime) |
| GitHub API calls to open a report | 2 (commit, tree); documents come from `raw.githubusercontent.com` |
| Median document switch once loaded | 33 ms |
| Search: nine documents searched from a cold start | 1.2 s |
| Search: new query once loaded | 66 ms |

The earlier claims (cover under 3 s on a 10 Mbit/s link, switches under 100 ms, 2 API calls) were reproduced.

## Scale (`docs/evidence/performance/scale.md`)

Generated documents of about 13 KiB each (8 sections, a 30-row table per section).

| Measure | 10 | 60 | 250 | 1000 |
|---|---:|---:|---:|---:|
| First document readable | 1.4 s | 1.6 s | 2.1 s | not completed |
| Switch to another document while the rest load | 0.25 s | 0.9 s | 1.1 s | — |
| Every document loaded and searched | 1.7 s | 5.6 s | 46 s | did not finish in 10 minutes |
| New search once loaded | 0.17 s | 0.43 s | 1.3 s | — |
| Document switch once loaded | 60 ms | 78 ms | 143 ms | — |
| Combined view | 0.34 s | 2.0 s | 7.7 s | not attempted |
| Combined view DOM nodes | 10,808 | 64,408 | 268,088 | — |
| Requests | 13 | 63 | 253 | — |
| Peak concurrent document requests | 4 | 4 | 4 | — |

## What the numbers say

- **First render does not depend on report size.** The first document is readable in about two seconds at every size measured, and reading continues while the rest load (TXT-008).
- **Loading everything is slower than linear.** Each arriving document costs roughly 115 ms (parse in the interpreter-mode WebAssembly runtime, plus re-rendering the current view), and the search and status views recompute over every loaded document on each arrival: 250 documents take 29 s on a document view and 44 to 48 s on the search or status view.
- **Practical ceiling today: about 250 documents** of this size. A 1000-document report is not usable. This is a recorded limit, not a pass (TXT-076).
- The combined view of 250 documents is a 268,000-node page; it renders but is heavy on a phone.

## Cache behaviour

- Public sessions cache parsed documents by blob SHA and parser version, in memory; a refresh that changes one file re-fetches one file (S05, S19). Protected sessions never cache in the browser.
- A living report re-resolves its ref when the reader navigates after `refresh.cacheDurationSeconds` (default 300) and whenever "Get latest" is used (S05c). There is no periodic check while a page is simply open (TXT-095).
- The cache has no bound or eviction (TXT-094).

## Remediation, in order of value

1. Make search and validation incremental (search only the newly arrived document; keep per-document results), removing the quadratic term.
2. Skip re-rendering when a background arrival does not change the current view.
3. Ahead-of-time compilation of the WebAssembly build, traded against download size (measure both).
4. Virtualize or paginate the combined view above a size threshold.
