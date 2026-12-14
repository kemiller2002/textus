# Helix Note integration contract

Status: proposed by the independent review, 2026-12-14. It refines TXT-098 and the Helix Note requirements (TXT-047 to TXT-067). Nothing in Helix Note has been changed; this session had read access to `helix-note-application` only to survey it.

## Where Helix Note is today

| Fact | Evidence in `helix-note-application` |
|---|---|
| Reports are PDFs composed by Typst from the Postgres database | `api/HelixNote.Reporting.fs`; routes `/cases/{id}/reports/summary` and `/detailed`; `typst-service/templates/` |
| No Markdown report is produced | no writer, route or template emits Markdown |
| Textus is not referenced outside `research/` | repository search |
| No product logo is approved or shipped | no logo files; see blocker B-003 |
| The API is F# (Giraffe) on .NET 10 | project files |

So there is nothing for Textus to read yet. The integration is a new, small producer in Helix Note; the Textus side exists and is tested with synthetic reports.

One observation for the owner, outside this contract: `typst-service/templates/clinical-summary.typ` (line 61) contains what reads as a real person's name as sample text. It is worth confirming that it is synthetic.

## The contract

Helix Note publishes a report by writing a directory to a **private content repository** and nothing else. Textus reads that directory at a commit; it never writes to it and never calls Helix Note.

### 1. Directory

```
reports/<report-key>/
  textus.report.yaml        required for Helix Note reports
  01-summary.md
  02-observations.md
  03-timeline.md
  evidence/
    photo-0142.jpg
    lab-result-2026-03-02.pdf
```

`<report-key>` is an opaque random identifier of at least 128 bits (for example a UUID v4, lower case; Textus accepts lower-case letters, digits and hyphens, up to 64 characters). It must not be, contain, or be derivable from a case identifier, person identifier, name, date of birth, record number or title. It is the only part of a report that appears in a reader's address bar.

### 2. Configuration

```yaml
version: 1
report:
  id: 3f6c1c5e-9a55-4c1e-8f0b-7d2f4f0f6b1a
  title: Case review                # shown to authorized readers only
  subtitle: Prepared for clinical review
  brand: helix-note
  visibility: private
documents:
  - path: 01-summary.md
  - path: 02-observations.md
    title: Observations
  - path: 03-timeline.md
assets:
  - path: evidence/photo-0142.jpg
    title: Photograph 1
  - path: evidence/lab-result-2026-03-02.pdf
    required: false
assetRoots:
  - evidence
refresh:
  policy: living
  cacheDurationSeconds: 300
```

The complete schema is the one `src/Textus.Core/ReportConfig.fs` parses; `examples/helix-note-synthetic/textus.report.yaml` shows every section.

- `documents` is the authoritative order (TXT-051). A document not listed is not in the report.
- Every image or attachment a document refers to is listed under `assets`. A listed asset is required unless `required: false`; a missing required asset blocks formal print (TXT-066). The protected server serves only listed assets, or files under a declared `assetRoots` directory (security finding SR-001).
- No credential, token, connection string or reader list may appear. The configuration format has no field for one, and an unknown setting is ignored with a warning rather than used (TXT-041). Who may read a report is decided by the server's policy, never by the report.

### 3. Documents

Ordinary CommonMark with GitHub extensions: headings, tables, footnotes, alerts, reference links, relative links to sibling documents and to assets. Front matter is optional. `title` names the document; other keys are kept as the document's own metadata and are never interpreted as instructions. A title given in the configuration takes precedence.

Helix Note remains the authority for claims, observations, interpretations, dates, confidence and evidence relationships (TXT-063). Textus presents what the Markdown says. It does not infer, summarize, reorder or deduplicate. Where Helix Note distinguishes an observation from an interpretation, that distinction must be written into the Markdown (a heading, an alert, a table column), because Textus has no other way to know it.

### 4. Publishing and updating

A publication is one commit that adds or changes `reports/<report-key>/`. Textus resolves the branch to a commit and reads every file at that commit, so a reader never sees half of an update (TXT-040).

- **Living report:** readers follow the branch and receive changes on "Get latest" or after the cache duration.
- **Snapshot:** a link pinned to the commit SHA. It is immutable for as long as the commit exists.
- **Withdrawal:** remove the publication from the server's registry; the server then answers 404 for it. Deleting the directory alone leaves earlier commits readable by pinned links.

### 5. What Helix Note receives back

The reader link, of the form `https://<textus-host>/#/private/<report-key>`. It contains no repository, path, title or person. The mapping from key to repository, ref and configuration path lives only in the server's policy (see [protected mode](../deployment/PROTECTED-MODE.md)); today that policy is a file the operator edits, so registering a report is a manual step until a registry exists (TXT-082, TXT-092, B-012).

### 6. F# shape of the producer

A pure function from Helix Note's report model to files, and one effect that commits them:

```fsharp
type ReportFile = { Path: string; Bytes: byte[] }

/// Pure: the same case data always yields the same files.
val compose : reportKey: Guid -> report: CaseReport -> ReportFile list

/// The only effect: one commit to the content repository through a GitHub
/// App installation with Contents: write on that repository alone.
val publish : ContentRepository -> reportKey: Guid -> ReportFile list -> Async<Result<CommitSha, PublishError>>
```

The credential that writes the content repository belongs to Helix Note and is separate from the read-only credential Textus holds. Textus never has write access (TXT-036).

## Privacy rules

1. The content repository is private. Report directories are never copied to a public repository, to this repository, or to a Pages artifact. The Pages build fails if a Markdown or YAML source file is present in the artifact (TXT-046).
2. Nothing identifying appears in a URL, a log line, a cache key visible to the browser, or an error message shown before authorization. The protected server answers 404 identically for "does not exist" and "not allowed" (TXT-045).
3. Protected content is held in memory in the reader's browser for the session only. It is not written to local storage, IndexedDB or the service-worker cache, and the search index for a protected report is built in memory and discarded with the tab (TXT-019, TXT-045).
4. Fixtures and examples are synthetic. `examples/helix-note-synthetic/` in this repository is invented and says so.

## What is needed before this can run

| Need | Who | Blocker |
|---|---|---|
| A private content repository for reports | Owner | B-011 |
| A GitHub App with read-only Contents on it, installed for Textus | Owner | B-002 |
| A host for `Textus.Server` | Owner | B-001 |
| A deployed Fides exchange, and `Fides.Client` sign-in in the shell | Owner, then implementation | B-007, SR-002 |
| An authenticated way to load images and attachments | Fides or Textus design decision | B-008, TXT-119 |
| A store for report keys and their publications | Owner decision | B-012 |
| The Markdown producer in Helix Note | Helix Note | TXT-098 |
| An approved Helix Note mark | Owner | B-003 |

## Worked example

`examples/helix-note-synthetic/` is a complete report in this shape: a configuration whose order deliberately differs from file-name order, documents with tables, footnotes and alerts, images with captions, an attachment, an excluded draft, and one required asset that deliberately does not exist, to show formal print being blocked. A second configuration (`textus.report.harbor.yaml`) presents the same documents under another brand. It is the fixture behind the browser and print tests, and the model for what `compose` should emit.
