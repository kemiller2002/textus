# Dependency inventory

Checked on 2026-12-14 against each upstream repository's release tags (`git ls-remote --tags`). "Loaded" is what the build actually uses, taken from `package.json`, `package-lock.json` and `tools/fetch-dotnet-deps.sh` (which verifies a SHA-256 for every NuGet package and fails the build on a mismatch).

## Echelon packages

| Package | Loaded | Latest release | How it is consumed | Note |
|---|---|---|---|---|
| Limen (`@echelon-foundry/limen`, `EchelonFoundry.Limen.*`) | 0.9.1 | 0.9.1 | npm and checksum-pinned NuGet | No nested rich-content projection, so the governed `textus.document` adapter stays (U-001). `limen.files` v1, clipboard and `limen.schedule` exist and are the route for file import/export and periodic refresh. |
| Forma (`@echelon-foundry/design-system`) | 1.6.0 | 1.6.0 | release tarball | **Not in `echelon-registry`**: `sets/echelon-current/1.45.0.json` registers Forma 1.3.1 (B-009). No Forma-to-Folio mapping, no search-results pattern (U-007). |
| Folio (`@echelon-foundry/print-components`) | 0.4.3 | 0.4.3 | release tarball | No page numbers, running headers or Forma token bridge (U-002, U-005, U-006). |
| Fides (`EchelonFoundry.Fides`, `.Hosting`) | 0.3.0 | 0.3.0 | checksum-pinned NuGet, server only | `Fides.Client` is not yet used by the shell (SR-002). No resource session (U-004). Only an AWS Lambda hosting adapter is shipped. |
| Echelon theme (`@echelon-foundry/echelon-theme`) | 1.1.3 | 1.1.3 | release tarball | Supplies the `echelon` Forma brand and the approved Echelon Foundry mark. |

No upgrade was available for any of them, so none was made.

## Other runtime and build dependencies

| Dependency | Version | Use |
|---|---|---|
| .NET SDK | 10.0.405 with `wasm-tools` | build (CI) |
| Markdig | 1.6.0 | CommonMark/GFM parsing in `Textus.Core` |
| YamlDotNet | 18.1.1 | configuration and front matter |
| Node | 22 | build and tests |
| Playwright | 1.63.0 | browser tests, evaluation |
| axe-core (`@axe-core/playwright`) | 4.13.0 | accessibility checks |
| poppler-utils | distribution package | reading PDFs in print tests |

## Reviewed, not consumed

| Repository | Finding |
|---|---|
| `echelon-registry` | Textus is in no registry or set. It has no `conditor.json`, `ros.json`, `AGENTS.md` or `PROJECT-CHARTER.md` (B-009). |
| `echelon-design-system` | `brand/logos/catalog.json` approves the `echelon-foundry` and `signal` marks only. No Helix Note mark or brand manifest (B-003). |
| `Helix-Note-Website` | Has `assets/helixnote-logo.png` (1024 px PNG) and CSS colour variables. Not approved artwork; not used. |
| `helix-note-application` | Produces PDF reports with Typst from its database; no Markdown output and no reference to Textus (see [HELIX-NOTE-INTEGRATION.md](../requirements/HELIX-NOTE-INTEGRATION.md)). |
| `ordo`, `praxis`, `echelon-knowledge-store` | No package Textus should consume was found. The Ordo/ROS engineering contracts that TXT-038 asks Textus to adopt are not adopted. |

## Upstream requests worth filing

1. Limen: a document projection capability (retires `web/tree-adapter.js`).
2. Folio: page numbers and running headers as components; a Forma token bridge.
3. Fides: a resource session for sub-resources; packaging of the acceptance simulator for browser tests; a hosting adapter other than AWS Lambda.
4. Forma: a search-results pattern with highlighted matches.
5. `echelon-registry`: register Forma 1.6.0 and Textus.
