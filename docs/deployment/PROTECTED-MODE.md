# Protected mode

Private reports are served by `Textus.Server`, a single F# ASP.NET Core
process. It has no database and stores no content. Git stays the only
persistent store. Nothing is deployed yet; see blockers B-001 and B-002 in
[BLOCKERS.md](../implementation/BLOCKERS.md).

## How a request is decided

Each `GET /api/reports/{id}/{manifest | documents/{path} | assets/{path}}` goes
through these steps in order. Any step that fails stops the request.

| Step | Failure response |
|---|---|
| 1. Policy loaded at startup | 503 for everything if the policy or the App key is missing or invalid |
| 2. Bearer token present and well-formed | 401 |
| 3. Fides identifies the person from their GitHub user-to-server token | 401 if the token is rejected, 503 if GitHub is unavailable |
| 4. The policy lists the person for this publication **and this resource kind** (`manifest`, `document`, `asset`) | 403. An unknown publication also returns 403. |
| 5. Fides mints a read-only installation token scoped to **this one repository** (`contents: read`, `metadata: read`) | 503 |
| 6. Revision resolved: the pinned commit, or the ref's head. A `rev` query that does not match returns 409. | 409 / 503 |
| 7. The report configuration at that revision is read, and its source must be the policy's repository | 503 |
| 8. Path admitted: a configured, included document, or a served asset type under the report root | 404 |
| 9. Content returned with `Cache-Control: no-store, private` and `X-Robots-Tag: noindex`. Assets also get a sandbox CSP. | — |

No GitHub read happens before step 5, and denied requests read nothing. The
tests call each enforcement point directly in
`tests/Textus.Server.Tests/ApiTests.fs`.

The manifest lists only the files the publication exposes, never the rest of
the directory. Combined and print views are composed in the reader from
document and asset requests, so each of those requests is authorized
separately.

## Configuration

| Variable | Meaning |
|---|---|
| `TEXTUS_POLICY_FILE` | Path to the policy JSON (format below). Not secret, but deployment-specific. Keep it out of this repository. |
| `TEXTUS_GITHUB_APP_KEY_FILE` | Path to the GitHub App private key (PEM), mounted from the host's secret store. Never in an environment variable value, image or repository. |
| `TEXTUS_SHELL_DIR` | Optional. A `site-dist` built by `tools/build-site.sh`, served same-origin so the reader's `api/` calls reach this server. |

```json
{
  "version": 1,
  "githubApp": { "appId": "<app id>", "installationId": 0, "owner": "<org or user>" },
  "publications": [
    {
      "id": "case-1",
      "repository": "<owner>/<private repo>",
      "ref": "main",
      "configuration": "reports/case-1/textus.report.yaml",
      "readers": [ { "principal": "github:<numeric user id>", "resources": ["manifest", "document", "asset"] } ]
    }
  ]
}
```

The policy is parsed strictly: an unknown key, a service principal as a
reader, a repository outside the installation owner, a path escaping the
repository or a duplicate id refuses the whole policy. The server then
denies every request.

## GitHub App

Create the App with only **Repository contents: Read** and **Metadata: Read**,
with no webhooks and no user permissions beyond identity. Install it only on
the repositories that hold protected reports. The same App can serve as the
Fides sign-in App (DF-FIDES-2026-0016), but its private key belongs to the
Textus host alone, never to the Fides exchange.

## Running

```sh
dotnet publish src/Textus.Server -c Release -o out/server
TEXTUS_POLICY_FILE=/etc/textus/policy.json \
TEXTUS_GITHUB_APP_KEY_FILE=/run/secrets/textus-app.pem \
TEXTUS_SHELL_DIR=/srv/textus/site-dist \
ASPNETCORE_URLS=http://0.0.0.0:8080 dotnet out/server/Textus.Server.dll
```

Terminate TLS in front of it. Logs are one JSON line per event: Fides audit
records for installation-token mints, and denials with reason, resource kind
and correlation id. Logs never contain tokens, paths or document text.

## Open items

- **Reader sign-in.** The browser shell does not yet sign in through
  `Fides.Client` or attach the bearer token to `api/` requests, so a private
  report URL currently shows "sign-in required". This needs a deployed Fides
  exchange (Fides 0.3.0 ships the exchange, but nothing is deployed) and a
  GitHub App. It is the next task once those exist.
- **Images and attachments.** `<img>` and attachment links cannot carry an
  `Authorization` header. Once sign-in exists, the server should exchange a
  verified Fides token for a short-lived `__Host-` cookie (`HttpOnly`,
  `Secure`, `SameSite=Strict`) sealed with Fides `CookieSeal`. `authenticate`
  would then accept either. Until then, protected assets need the bearer
  header, and the reader shows them as unavailable.
- **Hosting.** No approved environment (B-001).
