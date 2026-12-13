# Blockers

Each blocker needs an owner decision, credentials or access that the
implementation agent must not create on its own.

| ID | Blocker | Needed from owner | Effect until resolved |
|---|---|---|---|
| B-001 | No approved hosting environment for the protected F# backend. | Choose a host (any single-container host that can run ASP.NET Core) and approve its cost. | Protected (private) reports cannot be served. The public shell fails closed for private reports (S18). |
| B-002 | No GitHub App for private repository access. | Create a GitHub App with read-only **Contents** and **Metadata** permissions, install it only on the repositories to publish, and store its private key in the backend host's secret store. | Private repositories cannot be read. No credentials are ever placed in this repository or the browser. |
| B-003 | No approved HelixNote logo/mark asset was found. | Provide the approved HelixNote SVG mark. | The Echelon Foundry mark from the pinned Echelon theme is used; nothing is invented. |
| B-004 | GitHub Pages is not enabled for `kemiller2002/textus`, and the session's token cannot enable it. | Settings → Pages → Build and deployment → Source: **GitHub Actions**. | The `pages.yml` workflow cannot deploy; the live site is unverified. |
| B-005 | Unauthenticated GitHub API access is limited to 60 requests per hour per reader IP. | None required for small reports. For larger use, route public reads through the protected backend once it exists. | The shell reports rate limiting explicitly with the reset time. |
| B-006 | The live demo reads the synthetic fixture from `main`. | Merge this work to `main`. | The live demo report has no content to show until the fixture is on `main`. |
| B-007 | No deployed Fides exchange for reader sign-in. Fides 0.3.0 ships the exchange (AWS Lambda first) but nothing is deployed. | Deploy the Fides exchange per Fides `docs/hosting/AWS.md`, or approve another host, and register the Textus origin as an application. | The protected server works and is tested, but browsers cannot yet obtain a token to send it. |
