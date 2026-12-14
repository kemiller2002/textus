# Deployment verification

Checked on 2026-12-14.

## Public shell on GitHub Pages: deployed and verified

The owner enabled GitHub Pages on 2026-12-14 with a custom domain.

| Check | Result |
|---|---|
| Address | `https://textus.echelonfoundry.com/` — `https://kemiller2002.github.io/textus/` answers 301 to it |
| Workflow "Deploy public shell to GitHub Pages" on `main` | build and deploy succeed (first on the earlier `main`, then on the merge of pull request 4) |
| Base path | The shell uses relative addresses only, so it runs at the domain root as it does under `/textus/` in tests |
| Evaluation check `deployment` | reads the live address and finds the shell |
| Three real directories on the deployed site | all checks pass: [live/result.md](live/result.md) |
| Two runtime themes on the deployed site | all checks pass: [live/theme.md](live/theme.md) |

What was checked on the deployed origin, in Chromium, with no provider double:

- A GitHub directory address pasted at an iPhone 13 viewport opens a report holding every Markdown file GitHub lists; a branch whose name contains a slash resolves; a link with no branch uses the default branch.
- The combined report holds every document once and does not scroll sideways; search finds matches; print reaches a stated outcome and the PDF has pages and text.
- A report that names a theme fetches `themes/<key>/variables.css` from the theme source at a resolved commit. Reading text is 18px under one theme and 15px under the other; the PDFs are A4 with a one-inch margin and Letter with a half-inch margin.
- "Get latest styling" asks GitHub for the theme revision and fetches no document.
- Only GET requests leave the browser, to `api.github.com` and `raw.githubusercontent.com`.

Not checked on the deployed site: Firefox and Safari (they run in CI against the built shell), a real phone, and the anonymous rate limit under load. The first live run had one timeout on one target; the address was reproduced by hand, worked, and the rerun passed, so it is recorded as transient and unexplained.

Editing a theme or an example does not redeploy the shell (`themes/**`, `examples/**` and documentation are excluded from the deploy trigger).

## Protected backend: not deployed, and not deployable as a product yet

Built and tested in CI (`tests/Textus.Server.Tests`). It cannot serve a reader today because the shell cannot sign in (SR-002) and protected images cannot be authenticated (SR-003). Deployment additionally needs an approved host (B-001), a read-only GitHub App (B-002) and a Fides exchange (B-007). No infrastructure was created and no credential exists. [PROTECTED-MODE.md](../deployment/PROTECTED-MODE.md) describes the intended deployment.

## What the other evidence is

Apart from the live checks above, statements about behaviour in this repository are about the built shell under `/textus/` on a local static server, talking to a GitHub double. That is the evidence for the engine across browsers; the live checks are the evidence that the deployed site and the real provider behave the same way.

## Real GitHub, with the local build

The shell does not need Pages to be checked against the real provider. `node tools/verify-real-github.mjs` serves the CI build locally under `/textus/` and lets the browser read `api.github.com` and `raw.githubusercontent.com` directly, with no double. The latest run and its checks are in [real-github/result.md](real-github/result.md): three public directories of this repository (the default branch by pasted address, a branch whose name contains a slash, and a link that names no branch) were discovered, read together, searched and printed, and compared with GitHub's own listing. Only GET requests were issued.

That run used the origin `127.0.0.1`. The same tool with `--site https://textus.echelonfoundry.com/` runs against the deployment.
