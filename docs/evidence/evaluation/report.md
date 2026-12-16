# Textus evaluation

Generated 2026-12-16T13:25:38.465Z by `tools/evaluate.mjs` against `site-dist` (Chromium 158.0.8127.88).

## Readiness: NOT READY FOR PRODUCTION

59 of 131 P0 requirements are met. 50 have work outstanding in this repository (TXT-004, TXT-020, TXT-029, TXT-035, TXT-037, TXT-038, TXT-070, TXT-071, TXT-074, TXT-075, TXT-076, TXT-077, TXT-081, TXT-084, TXT-085, TXT-086, TXT-089, TXT-094, TXT-095, TXT-096, TXT-097, TXT-102, TXT-103, TXT-104, TXT-105, TXT-106, TXT-108, TXT-110, TXT-111, TXT-112, TXT-113, TXT-115, TXT-120, TXT-121, TXT-122, TXT-123, TXT-124, TXT-125, TXT-126, TXT-127, TXT-128, TXT-129, TXT-130, TXT-131, TXT-132, TXT-133, TXT-134, TXT-135, TXT-136, TXT-137); 22 wait on an owner action or an upstream release (TXT-002, TXT-033, TXT-044, TXT-045, TXT-059, TXT-064, TXT-067, TXT-078, TXT-079, TXT-080, TXT-082, TXT-083, TXT-088, TXT-090, TXT-091, TXT-092, TXT-093, TXT-098, TXT-109, TXT-114, TXT-116, TXT-119).

A category's score is the lower of what was measured and the share of its P0 requirements that are met (a requirement that is partly built and tested but not accepted counts half; a planned or wholly blocked one counts nothing). Requirement status comes from [`readiness.json`](../../implementation/readiness.json).

| Category | Status | Score | Measured | P0 met | Open |
|---|---|---:|---:|---:|---|
| Functional completeness | incomplete | 60 | 100 | 25/56 | TXT-004, TXT-029, TXT-037, TXT-038, TXT-070, TXT-076, TXT-077, TXT-080, TXT-082, TXT-084, TXT-085, TXT-086, TXT-089, TXT-092, TXT-093, TXT-097, TXT-098, TXT-109, TXT-110, TXT-112, TXT-113, TXT-114, TXT-115, TXT-125, TXT-126, TXT-127, TXT-128, TXT-129, TXT-130, TXT-131, TXT-132 |
| Document fidelity | incomplete | 91 | 100 | 9/11 | TXT-064, TXT-071 |
| Visual presentation | incomplete | 72 | 100 | 10/23 | TXT-059, TXT-096, TXT-102, TXT-103, TXT-104, TXT-108, TXT-120, TXT-121, TXT-122, TXT-123, TXT-124, TXT-133, TXT-134 |
| Print quality | incomplete | 83 | 100 | 4/6 | TXT-105, TXT-135 |
| Runtime performance | incomplete | 80 | 98 | 3/5 | TXT-094, TXT-095 |
| Accessibility | incomplete | 50 | 100 | 0/2 | TXT-020, TXT-106 |
| Security | incomplete | 57 | 100 | 4/14 | TXT-002, TXT-033, TXT-035, TXT-045, TXT-067, TXT-075, TXT-083, TXT-091, TXT-111, TXT-119 |
| Deployment readiness | incomplete | 56 | 100 | 2/8 | TXT-044, TXT-078, TXT-079, TXT-088, TXT-116, TXT-137 |
| Operational usability | incomplete | 50 | — | 2/6 | TXT-074, TXT-081, TXT-090, TXT-136 |

### Open P0 requirements

| ID | Gate | What is missing | Next action |
|---|---|---|---|
| TXT-004 | unmet | Recursive discovery and truncated-tree honesty are tested. Glob include/exclude filters do not exist; filtering is per document. | Add include/exclude globs to the configuration, or revise the requirement. |
| TXT-029 | unmet | Manifest records revision, blobs, configuration and versions. It does not record asset hashes, required/optional status or omissions, and there is no validation of a manifest against a later view. | Add asset digests and omissions to the manifest; add manifest validation. |
| TXT-037 | unmet | Unit, scenario, server, browser, accessibility and print tests gate CI on Chromium. A separate job runs the browser tests in Firefox and WebKit: 35 pass in each, 7 PDF tests skipped in each. It has been green once and does not gate yet. No deployment smoke test because nothing is deployed. | Make the cross-browser job required after a second green run (D-019); smoke test after B-004. |
| TXT-038 | unmet | Limen 0.9.1, Forma 1.6.0, Folio 0.4.3, Fides 0.3.0 pinned by checksum. Forma 1.6.0 is not in the echelon-registry set (which registers 1.3.1), and Textus has no conditor.json, ros.json or registry entry. | Register Textus and Forma 1.6.0 in echelon-registry, or record an owner exception. |
| TXT-070 | unmet | Automatic recursive discovery, a top-level-only option, .md/.markdown in any case, and default exclusions (hidden paths, tooling directories, agent and contributor files) with the reason for each shown in report status. Explicit lists exist separately. Missing: hybrid discovery with overrides, glob filters, per-document overrides, and a way to re-include an excluded file. | Add a `discover:` section to the configuration (globs, depth, overrides). |
| TXT-076 | unmet | Empty directories, unknown refs, missing directories, truncated listings (warned) and rate limits are handled and tested; work is bounded to four requests in flight. Missing: symbolic links are treated as documents, submodules are silently absent, a truncated listing does not block formal print, and directories beyond about 250 documents load too slowly (see PERFORMANCE.md). | Carry file mode in the listing; block formal print on a truncated listing; make search and status incremental. |
| TXT-077 | unmet | Discovery is a pure function of a listing, independent of GitHub. There is no local directory import and no documented provider contract. | Local directory selection through limen.files; document the provider contract. |
| TXT-080 | blocked | A public directory report opens directly from its link, with brand and view preserved, with no deployment in either repository. Opaque identifiers for protected directories do not exist. | Protected deployment (B-001, B-002, B-007). |
| TXT-082 | blocked | No registry exists. Keys need durable server-side state, which needs the approved host. | Owner chooses the durable store and host (B-001). |
| TXT-084 | unmet | "Get latest" re-resolves the moving ref regardless of cache age, re-reads the configuration or re-discovers the directory, and switches coherently; unchanged documents are reused from the blob cache; nothing is redeployed or written. It sits in the page footer of every report view, which is not prominent. | Move the action into the report header. |
| TXT-085 | unmet | No per-file "Get latest file". "Try again" retries failed retrieval at the pinned revision. | Implement targeted refresh and its result states. |
| TXT-086 | unmet | The resolved commit and last-checked time are shown, and a refresh reports changed, unchanged or failed; outdated answers are ignored. Missing: last successful refresh as a separate time, per-file blob information, cancel, and a stale warning that persists after a failed check. | Extend the revision panel. |
| TXT-089 | unmet | Direct public mode works with no registry and no database, and no report needs a rebuild. Registered mode does not exist. | Design and build the registry once a durable store is approved. |
| TXT-092 | blocked | No registry record or store. | Owner chooses the durable store. |
| TXT-093 | blocked | The direct-mode equivalent exists (resolve commit, discover, build navigation, load the requested document first). Nothing resolves a key. | Registry. |
| TXT-097 | unmet | A living report offers "Open this revision as a fixed snapshot": a separate address pinned to the commit shown, which keeps its documents and order when the source moves. The manifest records commit, configuration, ordered documents and versions but not asset hashes, and no registry configuration version exists. | Asset digests in the manifest; registry version when the registry exists. |
| TXT-098 | blocked | No programmatic contract. Helix Note today produces Typst PDFs from its database and no Markdown (see HELIX-NOTE-INTEGRATION.md). | Registry and host; Helix Note Markdown export. |
| TXT-109 | blocked | A report's configuration or address names an approved theme key next to its content source, and changing it needs no build. Choosing a theme repository, ref and path in report settings needs the registry, which does not exist. | Registry and a protected host (B-012, B-001). |
| TXT-110 | unmet | A standalone variables.css is retrieved at run time at a resolved commit of the approved theme source and checked against the installed Forma and Folio token inventory. A new theme needs no F# change and no rebuild. No manifest form, no separate screen and print files, no theme assets. | Theme manifest and assets. |
| TXT-112 | unmet | Get latest (content only), Get latest styling (theme only, no document fetched or parsed, unchanged revision reuses the applied theme) and Get latest all (both, reported separately) exist and are tested. Get latest file does not exist. | Get latest file (TXT-085). |
| TXT-113 | unmet | Styling revision, check time and status are shown separately from content. Changed, unchanged, invalid and unavailable are distinguished; the last valid theme is kept on failure; a theme is never applied in part. Print waits for the first theme check and states when it prints without the named theme or with the last valid one. Unauthorized is not distinguished (public sources only), and there are no theme fonts or assets to wait for. | Unauthorized status with protected mode; theme assets (TXT-110). |
| TXT-114 | blocked | No persisted configuration. Theme state is held per session and keyed by theme key and revision. | Registry (B-012). |
| TXT-115 | unmet | A fixed snapshot pins content. Its theme still follows the theme source, and Get latest styling is offered on a snapshot. | Pin theme commit and file hash in the snapshot address and manifest, verifying that the commit belongs to the approved source (fork commits are reachable through the parent repository). |
| TXT-125 | unmet | Opening a directory that has `textus.report.yaml` directly in it reads that file for the documents and their order. Verified in the engine tests, in the browser suite on three engines, and once on the deployed site against real GitHub (title and order from the file). Unlisted Markdown files are left out and are not yet named as such in report status. | List unlisted files in report status; then review for acceptance. |
| TXT-126 | unmet | In the public and reader-token modes a document may reference files anywhere in its repository. Not changed: the protected server still serves only assets a publication declares (SR-012), so there a file outside the report directory is not shown. Checked on the deployed site in Chromium on 2026-12-14; not in Firefox or WebKit, and there is no browser test of it in the suite. | Add a browser test; owner decision on the protected server (SR-012). |
| TXT-127 | unmet | A project file can name a styling file for its report, read from the report's own repository and held to the approved-theme rules (SR-013). Not built: project styling for reports served by the protected server; a contrast check on project styling; styling-supplied logos or fonts. Checked on the deployed site in Chromium on 2026-12-14 (applied on load); Get latest styling and print were not exercised there. | Owner decision on project styling for the protected server. |
| TXT-128 | unmet | Owner direction changes the default of TXT-065 and TXT-117: source file names, the source register, the revision and versions print only when the project file asks. A project file that already says `preserveSourceReferences: true` (for example one made with Copy configuration before this change) keeps printing them. The "Document n of N" counter is not printed either (owner direction); a document whose source has no title then prints with no title line. Source details were checked absent on the deployed print view in Chromium on 2026-12-14. | Decide whether a document without a title of its own should print its file-name title. |
| TXT-129 | unmet | White-label PDF output: logo and footer line from the project file, application name removed from report output (SR-014). Checked on the deployed site in Chromium on 2026-12-15 with `examples/own-styling-synthetic` (`docs/evidence/live/white-label.json`): logo loaded, footer line present, no application name in the PDF text. Not built: fonts loaded from a file, a running header, a logo through the protected server, SVG logos. The browser tab title still says Textus on screen. | Decide on font files and a running header. |
| TXT-130 | unmet | The footer line prints in the page margin of every page after the cover, left of the page number, and on the cover only with `print.footerOnCover: true`. Page-margin text prints in Chromium-based browsers only; Firefox and WebKit print neither it nor page numbers. Not yet checked on the deployed site. | Live check with `examples/own-styling-synthetic`. |
| TXT-131 | unmet | With a reader's token, a private repository's raster images and logo are read through the GitHub API and held in memory (SR-015). One image may be at most 8 MB. Images travel with each rendered tree, so many large photographs make this mode slow. SVG and attachments stay out. Checked only against a test double: no real token or private repository was used. | Owner check with a real private repository; if slow with many photographs, hand images to the adapter once rather than with every tree. |
| TXT-132 | unmet | A Markdown index is the report: the Markdown files it links, in the order it links them, resolved against the index's directory at the session's revision. It is named in the address (`index=<path>`) or by a project file (`index: INDEX.md`), which then supplies title, logo, styling and footer (SR-016). Checked as a PDF from the CI build on 2026-12-16 with a test double; the deployed site refused the check (rate limit). Not built: plain file names that are not links. No browser test in the suite. | Browser test; live check. |
| TXT-064 | blocked | Public and reader-token reports (TXT-131): images, captions, labelled originals, missing assets visible. Protected reports: an <img> cannot carry a bearer token and Fides 0.3.0 has no resource session, so authenticated images cannot load. | Decide the authenticated-asset design (TXT-119); upstream Fides request U-004. |
| TXT-071 | unmet | Natural numeric path order, README/index first in its directory, a total stable order, and identities from full relative paths. Explicit order works through a configuration file. Missing: order overrides from document metadata. | Decide which metadata key orders documents; implement and test. |
| TXT-059 | blocked | No approved Helix Note mark exists: the design-system logo catalog approves only echelon-foundry and signal. The report shows the name as text. | Owner approves a mark and brand manifest (B-003). |
| TXT-096 | unmet | The same directory opens under different trusted brands by link, with no content copied, and brand does not leak between reports (S10/S11). Independent keys and access policies need the registry. | Registry. |
| TXT-102 | unmet | Token contract version 1 and a generated inventory (name, default, type, medium, owner) exist and CI keeps the inventory current. Cascade order is documented. No brand asset manifest: a brand or theme cannot yet supply a logo or font file. | Brand and theme asset manifest for logos and fonts (also needs an approved mark, B-003). |
| TXT-103 | unmet | A report names an approved theme after its brand (brand@theme-key); the theme is retrieved at run time, validated and applied to screen and print with no build and no change to Markdown or markup. There is no registry in which to register a publication, and a snapshot does not pin its theme. | Registry (B-012); snapshot theme pinning (TXT-115). |
| TXT-104 | unmet | Theme and brand tokens are scoped to the report root and mirrored to the document root so page margin boxes resolve them. Unknown brand, unknown theme, invalid theme and unreachable theme each have a tested fallback, and a theme does not leak to the next report. Dark colour scheme under a theme and dialogs are not verified. | Verify dark scheme and dialogs under both synthetic themes. |
| TXT-108 | unmet | Two synthetic themes differ in typography, spacing, reading width, colours, borders and print geometry. One unchanged report is asserted under both, on what the browser laid out: reading text size (18px and 15px), rendered reading width, spacing, rule width, colours and typeface on screen; page size (A4 and Letter), margins and printed type size in complete PDFs. Refusal of hostile CSS, switch without content fetch, fallback and isolation are tested. In CI the report and themes come from the GitHub double; snapshot theme pinning is unbuilt; WebKit evidence depends on the non-gating cross-browser job. | Real-GitHub theme run; snapshot pinning; WebKit result. |
| TXT-120 | unmet | Inventory done: 46 Forma classes in use, 76 local appearance classes of which 48 have a Forma equivalent and are not yet migrated and 28 are recorded gaps; 6 reviewed restyles. The report header is migrated to Forma's site header with its collapsible navigation and the local masthead and view-switch rules are removed. Upstream issues for the gaps have not been filed (needs access to the Forma repository). | Migrate the 48 listed components (root to forma-site, disclosures, index, pagination, footer, code); file upstream issues for the gaps. |
| TXT-121 | unmet | Local tokens are now a closed, checked list, so none can be added unreviewed. The token-by-token comparison against upstream Forma/Folio equivalents has not been done. | Audit each of the 81 tokens against upstream; replace equivalents; propose upstream additions for the rest. |
| TXT-122 | unmet | Theme renders as written on screen and in the Folio PDF, refreshes without reading documents and leaves other brands untouched, verified with a provider double on the external synthetic corpus. Separately, on the deployed site reading real GitHub, the screen values (17px, 1.65 leading, serif headings) and the one-row phone header were confirmed. The live PDF and live Get latest styling were not exercised. | Exercise the live PDF and live refresh; then review for acceptance. |
| TXT-123 | unmet | Phone header reduced from about 316px to 69px through Forma's collapsible navigation. Reviewed: cover, document, complete report, search, status, print preview. Not yet reviewed with this theme: error and loading states, source selection and settings; cover title size and narrow table columns not yet addressed; no before/after pairs kept beyond the header measurement. Browsers: Chromium, Firefox and WebKit engines in CI only; real Safari, iOS and Edge untested. | Review remaining views, address cover title and cramped columns through Forma patterns, keep before/after pairs. |
| TXT-124 | unmet | Conformance check in CI detects unknown Forma classes, competing frameworks, restyled Forma components, unregistered local components, unapproved tokens and stale register entries. It passes only because 48 outstanding migrations are registered; strict mode fails by design until they are done. Theme acceptance so far uses a provider double; live retrieval pending. | Complete migrations so strict mode passes; record live retrieval. |
| TXT-133 | unmet | Cover and section divider have their own templates; narrative honours `show_title: false`. Photographic exhibit, document exhibit, exhibit register, contents and back page are recognised but render as ordinary Markdown: they have no template yet. Not checked in a browser or as a PDF. Exhibit, register, contents and back pages now carry data-tx-page-type on their body so print styling can address them; the authored cover is vertically centred on its sheet. | Templates for the remaining page types; browser and PDF tests of the synthetic report. |
| TXT-134 | unmet | HelixNote reference fidelity: Use pool-litigation-v2/branding as the approved identity reference and the original evidence-packet divider and cover HTML/CSS as layout references. Match centered cover and logo, vertically centered divider group, section identifiers, typography, attribution and following content-page layout using approved CSS variables. Preserve report-specific wording; use Forma for screen and Folio for print. Do not copy private case material into public fixtures. | Compare actual rendered Letter PDFs and screen views using synthetic content against approved reference geometry, typography, logo and spacing; retain measurements and review evidence. No claim of parity from source inspection alone. |
| TXT-105 | unmet | Print uses Folio's components and tokens; Textus print rules hold no fixed size, margin, gap, rule width or image height. Page size, margins and text position are read back from real PDFs under two themes. Printing with backgrounds disabled and in grayscale is not tested. | Backgrounds-off and grayscale PDF checks. |
| TXT-135 | unmet | Exhibit and table fidelity: Implement page-safe photographic exhibits, original document/PDF exhibits, captions and standardized exhibit registers. Keep original evidence accessible at the pinned revision. Repeat table headers across pages, align headers left, wrap long text, and support report-defined column widths via variables, including 25/50/25 documented-condition tables and 20/52/28 exhibit registers. Do not silently omit or duplicate evidence. Print tables now wrap long cell text, three-column tables take their widths from --tx-table-three-col-N, and an exhibit register page (page_type: exhibit_register) uses fixed 20/52/28 columns from --tx-register-col-N; exhibit figures are kept whole across pages. Measured in a Chromium PDF of the synthetic indexed example. Document/PDF exhibits and PDF read-back tests remain. | PDF readback confirms all selected evidence, captions, rows and pages once, no clipped tables, unintended blank pages or unreadable images; verify missing assets and incomplete-output policy. |
| TXT-094 | unmet | Parsed documents are cached by blob and parser version in memory (public only), so changing brand or order does not re-fetch unchanged Markdown. Manifest and composition are not cached separately, the cache is unbounded with no eviction, and configuration and content revisions are not tracked separately. | Bound the cache; separate caches. |
| TXT-095 | unmet | Manual Get latest and revalidation on navigation after 300 seconds (configurable). No periodic check while a report is simply being read, no visibility or backoff handling, no per-file refresh. | Periodic check through limen.schedule. |
| TXT-020 | unmet | Automated axe and keyboard tests pass. No manual screen-reader or VoiceOver pass has been recorded, which WCAG 2.2 AA conformance requires. | Manual assistive-technology review on a real device. |
| TXT-106 | unmet | Reading width, rail dimensions, control sizes and touch targets are tokens; phone, tablet and desktop layouts and axe checks pass under the built-in brands. Nothing yet stops a theme from choosing low-contrast colours, and text zoom, reflow and reduced motion are not tested under a theme. | Contrast check on theme colour pairs; zoom and reduced-motion tests under a theme. |
| TXT-002 | blocked | Public repositories work. Private repositories: server tested, but the browser cannot sign in (B-007) and nothing is hosted (B-001, B-002). | Wire Fides.Client into the shell; owner provides host and GitHub App. |
| TXT-033 | blocked | Server authorization tested on every route. The browser shell sends no bearer token, so no reader can sign in (B-007). Not deployed. | Fides.Client sign-in in the shell; hosting (B-001). |
| TXT-035 | unmet | Textus ships no credential, and none appears in source, configuration, addresses, storage, cache keys or logs; server-side installation tokens are tested. By owner direction (D-024) a reader may enter their own GitHub personal access token to read a private repository: it is held in the tab's memory and sent only to api.github.com. That is a repository credential in the browser, so this requirement is not met as written while the stopgap exists (SR-011). | Owner amends TXT-035 to admit a reader-supplied token, or the stopgap is withdrawn once protected sign-in is deployed (B-001, B-002, B-007). |
| TXT-045 | blocked | Server-side leak tests pass, including the asset admission fix (SR-001, TXT-075). Cannot be confirmed end to end without a deployment. | After B-001/B-002/B-007. |
| TXT-067 | blocked | Server routes deny by default. Not usable end to end (B-001, B-002, B-007). | As TXT-033. |
| TXT-075 | unmet | The protected server authorizes every listing, document and asset request and no longer serves a file merely because it is under the report root (SR-001). It still admits any servable file under a declared `assetRoots` directory, which is a declared prefix rather than a resolved reference, and it has no directory discovery at all. | Server-side directory discovery; admit only assets declared or referenced by an included document. |
| TXT-083 | blocked | The server reads private repositories only through a GitHub App installation token minted server-side; no token is accepted from or sent to the browser, a URL, a configuration or a log. There is no registry to associate a credential with a report key. | B-002; registry. |
| TXT-091 | blocked | The server policy distinguishes readers per publication and resource kind. There are no manager or administrator roles and no management operations to authorize. | Registry and host. |
| TXT-111 | unmet | The theme is fetched separately from content and parsed in F# as data: only :root blocks of inventory tokens with typed, bounded values; selectors, rules, imports, URLs, unknown tokens and cycles refuse the whole file. Delivery is a constructed stylesheet under the unchanged CSP. A reader can select among approved themes by address for a public directory report; restricting that choice to managers needs the registry. | Registry-held theme choice (B-012). |
| TXT-119 | blocked | Authenticated retrieval of images and attachments in protected reports. | Design decision plus Fides resource session (U-004, B-008). |
| TXT-044 | blocked | One ASP.NET Core process, no database. No approved host exists for it. | Owner chooses a host (B-001). |
| TXT-078 | blocked | A one-step quickstart is documented (MAKING-A-REPORT.md), and it works on the deployed site at an iPhone viewport against real GitHub. There is no protected directory example. | Protected host and sign-in (B-001, B-007). |
| TXT-079 | blocked | Any public owner/repository/ref/directory is read at runtime and the shell artifact contains no report content (the Pages build rejects Markdown and YAML). Not demonstrated against a repository other than this one, because no separate synthetic content repository exists. | Owner creates or authorizes a public synthetic content repository (B-011). |
| TXT-088 | blocked | The built shell was run against real GitHub with no double (tools/verify-real-github.mjs): three public directories of this repository, including one on a branch whose name contains a slash and one on the default branch; discovery, combined view, search and a PDF were checked against GitHub's own listing. That run found and fixed a real defect (GitHub answers 422 for an unknown ref). The same checks pass on the deployed site (docs/evidence/live/result.md). Not done: two repositories independent of Textus (acceptance A, B, E), a private repository, and the deployed site. | Owner provides two synthetic content repositories (B-011) and enables Pages (B-004). |
| TXT-116 | blocked | On the deployed shell, against real GitHub, one unchanged report takes two themes from the theme source at a resolved commit; reading text, page size and margins follow the theme, and Get latest styling asks only for the theme revision. Not demonstrated: a separate theme repository, editing through mobile settings, theme assets. | Registry (B-012); approved theme repository (B-013). |
| TXT-137 | unmet | Replacement acceptance gate: Keep existing Python-generated HelixNote reports operational independently of Textus. Do not migrate an active report or retire its generator until owner explicitly approves after verified Textus acceptance. For Mister Quik, continue current Python/Markdown/CSS process and finish delivery independently; Textus is a separate development workstream. | Green CI, deployment smoke tests, actual screen and PDF comparison, evidence completeness and protected-source verification; explicit owner approval before any migration. No private report content in public deployment. |
| TXT-074 | unmet | Public directory reports have shareable, reloadable links, and the derived configuration can be copied and reads back identically. Missing: import of a saved configuration from the device, any remembered list of reports, and opaque identifiers for private reports (needs the protected deployment). | Download/import through limen.files; remembered reports in registered mode. |
| TXT-081 | unmet | The home form takes an address or repository, branch (default: the provider's default branch) and brand, and opens the report without code or deployment. There is no report key and nothing is saved. | Registered mode (TXT-089). |
| TXT-090 | blocked | No administration interface. | Registry and host (B-001). |
| TXT-136 | unmet | Runtime report and branding refresh: Open reports from repository, ref, directory and optional index or configuration, using existing authorized access. Refresh documents, individual files, and approved variable/branding sources at runtime without app rebuild. Maintain revision coherence, report navigation and explicit loading/error states. Render whole report and individual sections/documents without generating a separate static site. | Refresh source and styling independently, verify exact revision and document order, no stale output, stable section navigation and private access controls on actual deployment. |

## Measured quality of what is built

Mean of the check scores: 100/100 — 0 fail, 1 warn, 0 blocked, 3 info. This number describes the built shell reading synthetic reports in Chromium. It is not a readiness score.

| Check | Category | Score | Findings |
|---|---|---:|---|
| Startup and loading | performance | 92 | 1 |
| Payload | performance | 100 | — |
| GitHub request budget | performance | 100 | — |
| Accessibility (axe, WCAG 2.2 AA) | accessibility | 100 | — |
| Responsive layout | visual | 100 | — |
| Navigation responsiveness | performance | 100 | — |
| Scale (60 documents) | performance | 100 | — |
| Full-text search | functional | 100 | — |
| Content integrity | fidelity | 100 | — |
| Document fidelity (ordinary Markdown) | fidelity | 100 | — |
| Runtime hygiene | security | 100 | — |
| Print (Folio) | print | 100 | — |
| Print of a complete report | print | 100 | — |
| Keyboard | accessibility | 100 | — |
| Token hygiene (static) | visual | 100 | — |
| Live public deployment | deployment | 100 | — |

## Startup and loading (92)

Cold starts of the cover. Budgets apply to the realistic case: gzip in transit (as a CDN serves it) on a 10 Mbit/s, 40 ms connection. Also measured: the same connection with no compression (worst case), a 150 ms round-trip connection (exposes request waterfalls) and no throttling (runtime start-up cost alone).

| Metric | Value |
|---|---|
| firstContentfulPaintMs | 220 |
| engineReadyMs | 2627 |
| coverMs | 3034 |
| allDocumentsMs | 3898 |
| uncompressedCoverMs | 5729 |
| highLatencyCoverMs | 2457 |
| unthrottledEngineMs | 721 |
| startupPlaceholderShown | true |

- **warn** Time to cover (10 Mbit/s, 40 ms, gzip) is 3034 ms (target 3000 ms)

## Payload (100)

Bytes the site itself serves for a cold report open, raw and gzip-estimated (GitHub Pages compresses text), and the largest files.

| Metric | Value |
|---|---|
| requests | 62 |
| rawKiB | 6050 |
| gzipKiB | 2448 |
| frameworkGzipKiB | 2198 |
| cssGzipKiB | 94 |
| fontGzipKiB | 110 |
| largest | `["_framework/dotnet.native.z97xgd8in3.wasm 487 KiB gz","_framework/System.Private.CoreLib.909gj5hm84.wasm 480 KiB gz","_framework/Limen.Contract.yb4hkdleci.wasm 246 KiB gz","_framework/Textus.Core.8im5q6tf8d.wasm 181 KiB gz","_framework/FSharp.Core.lz4sf5thlk.wasm 150 KiB gz","_framework/System.Text.RegularExpressions.593ls83dcq.wasm 116 KiB gz"]` |

- **info** 62 requests; with HTTP/2 the waterfall depth matters more than the count (see startup at 150 ms round trips)

## GitHub request budget (100)

Requests to GitHub for opening a report, moving between views and refreshing. Unauthenticated readers get 60 API calls an hour, so API calls are the scarce resource.

| Metric | Value |
|---|---|
| openApiCalls | 2 |
| openRawFetches | 7 |
| viewSwitchApiCalls | 0 |
| viewSwitchRawFetches | 2 |
| reloadApiCalls | 2 |
| reloadRawFetches | 7 |

- **info** 2 images or attachments loaded when first shown — floor-plan.png; photo-ceiling-stain.png
- **info** Reload re-downloads 7 files: nothing persists across page loads (by design for privacy; public reports could use the HTTP cache)

## Accessibility (axe, WCAG 2.2 AA) (100)

axe-core with WCAG 2.0–2.2 A/AA rules on every view, plus best practices reported as warnings.

| Metric | Value |
|---|---|
| viewsChecked | 14 |
| wcagViolations | 0 |
| bestPracticeIssues | 0 |

No findings.

## Responsive layout (100)

Horizontal overflow and elements wider than the viewport at five widths, and WCAG 2.2 target size (24×24 CSS px) on touch widths.

| Metric | Value |
|---|---|
| combinations | 30 |
| overflowing | 0 |
| smallTargetViews | 0 |

No findings.

## Navigation responsiveness (100)

Time from activating a contents link or the next-document control to the new document heading being on screen, once the report is loaded.

| Metric | Value |
|---|---|
| documentSwitchP50Ms | 32 |
| documentSwitchMaxMs | 48 |
| combinedSwitchMs | 73 |
| samples | `[48,32,46,30,29,29]` |

No findings.

## Scale (60 documents) (100)

A generated report of 60 long documents (8 sections, a 30-row table each, about 1.7 MB of Markdown): time to load everything, to switch documents once loaded, and to open the combined view; and the size of the page it produces.

| Metric | Value |
|---|---|
| markdownKiB | 1414 |
| coverMs | 1377 |
| allDocumentsMs | 4758 |
| documentSwitchMedianMs | 62 |
| documentSwitchSamples | `[63,52,51,62]` |
| combinedViewMs | 1178 |
| combinedDomNodes | 14802 |
| combinedToDocumentMs | 85 |
| jsHeapMiB | 10 |

No findings.

## Full-text search (100)

Search across the whole report from a direct address: time until every document has been searched, time to answer a new query once loaded, whether coverage is stated, and whether a result leads to the matching section.

| Metric | Value |
|---|---|
| allDocumentsSearchedMs | 1811 |
| queryMs | 78 |
| hits | 3 |
| highlighted | 3 |
| landedOnMatchingDocument | true |
| localStorageKeys | 0 |
| sessionStorageKeys | 0 |

No findings.

## Content integrity (100)

In the combined view: unique ids, every in-page link has a target, images have text alternatives, new-window links are isolated, and the projection stays semantic (no inline styles).

| Metric | Value |
|---|---|
| elementsWithIds | 48 |
| inPageLinks | 1 |
| routeLinks | 64 |
| headingLevelSkips | 0 |

No findings.

## Document fidelity (ordinary Markdown) (100)

Nine documents that were not written for Textus (research notes, a clinical-style summary, API reference, legal summary, long table, Unicode names, legacy formatting), shown as one combined report. Every word of five letters or more in the Markdown sources must appear in the rendered report; every document must appear once; ids must be unique.

| Metric | Value |
|---|---|
| documents | 9 |
| sectionsRendered | 9 |
| sourceWordsChecked | 1033 |
| wordsMissing | 0 |
| duplicateIds | 0 |
| brokenImages | 0 |
| tableRows | 89 |

No findings.

## Runtime hygiene (100)

Console errors and warnings, uncaught exceptions, Content-Security-Policy violations and failed requests across every view.

| Metric | Value |
|---|---|
| consoleMessages | 0 |
| pageErrors | 0 |
| cspViolations | 0 |
| failedRequests | 0 |
| ownErrors | 0 |

No findings.

## Print (Folio) (100)

Formal print of the incomplete fixture report must be blocked. The Findings document printed to PDF by Chromium: interface chrome hidden, no text past the page margins (measured in the PDF with pdftotext), page count and time to produce.

| Metric | Value |
|---|---|
| completeReportBlocked | true |
| pdfPages | 4 |
| pageSizePt | 612×792 |
| leftMarginPt | 50 |
| rightMarginPt | 50 |
| pdfKiB | 294 |
| pdfMs | 59 |
| visibleChromeElements | 0 |

No findings.

## Print of a complete report (100)

The complete nine-document report printed to PDF by Chromium and read back with pdftotext: every document present once and in order, cover, contents, source register and page numbering present, nothing within 0.25 in of the page edge.

| Metric | Value |
|---|---|
| documents | 9 |
| pdfPages | 17 |
| pdfKiB | 271 |
| pdfMs | 166 |
| documentsMissing | 0 |
| inOrder | true |
| blankPages | 0 |

No findings.

## Keyboard (100)

The first Tab reaches a skip link that moves focus to the main content, and focus is visible.

| Metric | Value |
|---|---|
| firstFocus | Skip to content |
| focusIndicator | true |
| skipLandsInMain | true |

No findings.

## Token hygiene (static) (100)

Every appearance-affecting value in Textus-owned CSS resolves through a Forma, Folio or Textus custom property; literals exist only in the token layer. No inline styles, style elements, script-written appearance or styled F# output. A static scan is necessary, not sufficient: computed styles and printed output are checked by the browser tests.

| Metric | Value |
|---|---|
| stylesheets | 5 |
| scripts | 2 |
| fsharpFiles | 28 |
| findings | 0 |
| reviewedExceptions | 0 |
| staleExceptions | 0 |

No findings.

## Live public deployment (100)

Whether the public shell is actually being served at https://textus.echelonfoundry.com/. This check reads the live address; it does not deploy anything. If the address cannot be reached from where the evaluation runs, the result is recorded as not verified rather than as a pass.

| Metric | Value |
|---|---|
| url | https://textus.echelonfoundry.com/ |
| httpStatus | 200 |
| servesTextusShell | true |

No findings.
