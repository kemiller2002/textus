/// Immutable snapshot manifests (TXT-029). A manifest records exactly what a
/// publication was built from and states what is not immutable. It never
/// claims more reproducibility than the recorded identities support.
module Textus.Core.Snapshot

open System.IO
open System.Text
open System.Text.Json
open Textus.Core.Composition
open Textus.Core.ReportConfig

type Versions =
    { Textus: string
      Forma: string
      Folio: string
      Limen: string
      Parser: string }

let private writeString (w: Utf8JsonWriter) (name: string) (value: string option) =
    match value with
    | Some v -> w.WriteString(name, v)
    | None -> w.WriteNull name

/// Serializes the manifest as indented JSON. `createdAt` is supplied by the
/// caller (the engine has no clock of its own).
let manifest (versions: Versions) (createdAt: string) (publication: Publication) (summary: Validation.Summary) =
    use stream = new MemoryStream()
    use w = new Utf8JsonWriter(stream, JsonWriterOptions(Indented = true))
    w.WriteStartObject()
    w.WriteString("schema", "textus.snapshot/v1")
    w.WriteString("createdAt", createdAt)
    w.WriteStartObject "report"
    w.WriteString("id", publication.Config.Id)
    w.WriteString("title", publication.Config.Title)
    w.WriteNumber("configurationVersion", publication.Config.Version)
    w.WriteString("brand", publication.Brand.Id)
    w.WriteString("revisionPolicy", (match publication.Config.Refresh.Policy with RevisionPolicy.Immutable -> "immutable" | RevisionPolicy.Living -> "living"))
    w.WriteEndObject()
    w.WriteStartObject "source"

    match publication.Origin with
    | Some (Origin.GitHub (g, sha)) ->
        w.WriteString("provider", "github")
        w.WriteString("repository", $"{g.Owner}/{g.Repository}")
        w.WriteString("requestedRef", g.Ref)
        w.WriteString("commit", sha)
        w.WriteString("root", g.Root)
    | Some Origin.Supplied -> w.WriteString("provider", "supplied")
    | None -> w.WriteString("provider", "unresolved")

    w.WriteEndObject()
    w.WriteStartArray "documents"

    publication.Occurrences
    |> List.iter (fun o ->
        w.WriteStartObject()
        w.WriteNumber("order", o.Ordinal)
        w.WriteString("id", o.Entry.Id)
        w.WriteString("path", o.Entry.Path)

        let blob =
            publication.Listing
            |> Option.bind (fun l -> l.Entries |> List.tryFind (fun e -> e.Path = o.Entry.Path))
            |> Option.map _.BlobSha

        writeString w "blob" blob

        match o.State with
        | DocState.Loaded doc ->
            w.WriteString("state", "loaded")
            w.WriteNumber("bytes", doc.ByteLength)

            match doc.Identity.Revision with
            | Revision.SuppliedDigest d -> w.WriteString("sha256", d)
            | Revision.Commit c -> w.WriteString("commit", c)
        | DocState.Failed f -> w.WriteString("state", "failed: " + Provider.describe f)
        | DocState.Absent -> w.WriteString("state", "absent")
        | DocState.Pending
        | DocState.Loading -> w.WriteString("state", "not loaded")

        w.WriteEndObject())

    w.WriteEndArray()
    w.WriteStartArray "excludedDocuments"
    publication.Excluded |> List.iter (fun e -> w.WriteStringValue e.Path)
    w.WriteEndArray()

    // Every asset referenced by a loaded document, with its listing identity.
    let assets =
        publication.Occurrences
        |> List.choose loadedDocument
        |> List.collect documentTargets
        |> List.choose (fun (_, (target, _)) ->
            match target with
            | Target.Internal (path, _) when not (Paths.isMarkdown path) -> Some(Choice1Of2 path)
            | Target.External url -> Some(Choice2Of2 url)
            | _ -> None)
        |> List.distinct

    w.WriteStartArray "assets"

    assets
    |> List.iter (function
        | Choice1Of2 path ->
            w.WriteStartObject()
            w.WriteString("path", path)
            let root = sourceRoot publication.Config
            let relative = if root = "" then path elif path.StartsWith(root + "/") then path.Substring(root.Length + 1) else path

            let blob =
                publication.Listing
                |> Option.bind (fun l -> l.Entries |> List.tryFind (fun e -> e.Path = relative))
                |> Option.map _.BlobSha

            writeString w "blob" blob
            w.WriteString("state", (match assetState publication path with AssetState.Present -> "present" | AssetState.Missing -> "missing" | AssetState.Unknown -> "unverified"))
            w.WriteEndObject()
        | Choice2Of2 _ -> ())

    w.WriteEndArray()
    w.WriteStartArray "notImmutable"

    assets
    |> List.iter (function
        | Choice2Of2 url -> w.WriteStringValue $"External link (not pinned, not retrieved): {url}"
        | Choice1Of2 _ -> ())

    if publication.Config.Refresh.Policy = RevisionPolicy.Living then
        w.WriteStringValue "The report follows a moving reference; this manifest pins the commit resolved at creation only."

    if publication.Listing |> Option.exists _.Truncated then
        w.WriteStringValue "The provider truncated the source listing; asset existence is not fully verified."

    w.WriteStringValue "Rendering depends on the browser used to view or print the publication; output is not byte-reproducible."
    w.WriteEndArray()
    w.WriteStartObject "versions"
    w.WriteString("textus", versions.Textus)
    w.WriteString("forma", versions.Forma)
    w.WriteString("folio", versions.Folio)
    w.WriteString("limen", versions.Limen)
    w.WriteString("parser", versions.Parser)
    w.WriteEndObject()
    w.WriteStartObject "validation"
    w.WriteNumber("selected", summary.Selected)
    w.WriteNumber("loaded", summary.Loaded)
    w.WriteBoolean("complete", summary.Complete)
    w.WriteBoolean("printReady", summary.PrintReady)
    w.WriteNumber("problems", Validation.warningCount summary)
    w.WriteEndObject()
    w.WriteEndObject()
    w.Flush()
    Encoding.UTF8.GetString(stream.ToArray())
