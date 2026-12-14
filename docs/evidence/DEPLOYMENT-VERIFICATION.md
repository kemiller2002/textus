# Deployment verification

Checked on 2026-12-14.

## Public shell on GitHub Pages: not deployed

| Check | Result |
|---|---|
| `https://kemiller2002.github.io/textus/` | **HTTP 404** (requested by `tools/evaluate.mjs` check `deployment`, from CI and from the review container) |
| Workflow "Deploy public shell to GitHub Pages" on `main` | Builds and passes every test, then fails at `actions/configure-pages`: "Create Pages site failed … Resource not accessible by integration" |
| Cause | GitHub Pages is not enabled for the repository, and a workflow token is not allowed to enable it |
| Pages API from this session | Not reachable (the session's proxy refuses the Pages endpoints), so the setting could not be read or changed from here |

**Exact owner action (B-004).** In the repository on GitHub: Settings → Pages → Build and deployment → Source: **GitHub Actions**. Then Actions → "Deploy public shell to GitHub Pages" → Run workflow on `main`. No other step, secret or cost is involved.

**After that, verify** (none of this has been possible yet):

1. `node tools/evaluate.mjs --only deployment` reports the shell is served.
2. Open `https://kemiller2002.github.io/textus/#/report?gh=kemiller2002/textus&dir=examples/ordinary-markdown-synthetic&brand=example-harbor` on a phone; reload; open a document; print.
3. Confirm real GitHub behaviour that the doubles only imitate: CORS on `api.github.com` and `raw.githubusercontent.com`, the unauthenticated rate limit (60 API calls per hour per address; opening a report uses 2), and `HEAD` resolving to the default branch.
4. Edit a document on `main`, use "Get latest", and confirm the change appears with no deployment.

## Protected backend: not deployed, and not deployable as a product yet

Built and tested in CI (`tests/Textus.Server.Tests`). It cannot serve a reader today because the shell cannot sign in (SR-002) and protected images cannot be authenticated (SR-003). Deployment additionally needs an approved host (B-001), a read-only GitHub App (B-002) and a Fides exchange (B-007). No infrastructure was created and no credential exists. [PROTECTED-MODE.md](../deployment/PROTECTED-MODE.md) describes the intended deployment.

## What "works" means until then

Every statement about behaviour in this repository is about the built shell under `/textus/` on a local static server, talking to a GitHub double. That is strong evidence for the engine and weak evidence for the deployment.

## Real GitHub, without a deployment

The shell does not need Pages to be checked against the real provider. `node tools/verify-real-github.mjs` serves the CI build locally under `/textus/` and lets the browser read `api.github.com` and `raw.githubusercontent.com` directly, with no double. The latest run and its checks are in [real-github/result.md](real-github/result.md): three public directories of this repository (the default branch by pasted address, a branch whose name contains a slash, and a link that names no branch) were discovered, read together, searched and printed, and compared with GitHub's own listing. Only GET requests were issued.

This is evidence that the built reader works against GitHub. It is not evidence of deployment: the origin was `127.0.0.1`, not `kemiller2002.github.io`.
