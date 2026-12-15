/// Report composition: one report definition, one typed model, three
/// projections (individual, combined, print). Composition adds only
/// generated publication structure (occurrence identity, ordering, namespaced
/// identifiers, link targets); it never alters source content.
module Textus.Core.Composition

open Textus.Core.ReportConfig

[<RequireQualifiedAccess>]
type DocState =
    | Pending
    | Loading
    | Loaded of Document
    | Failed of Provider.FetchFailure
    /// Not present in the resolved source listing.
    | Absent

type Occurrence =
    { Entry: DocumentEntry
      /// 1-based position among included documents (generated).
      Ordinal: int
      State: DocState }

/// Where the title shown for a document came from. A file-name fallback is
/// generated and is labelled as such where it matters.
[<RequireQualifiedAccess>]
type TitleSource =
    | Configured
    | Source
    | FileName

let displayTitle (occurrence: Occurrence) =
    match occurrence.Entry.Title, occurrence.State with
    | Some title, _ -> title, TitleSource.Configured
    | None, DocState.Loaded doc when doc.SourceTitle.IsSome -> doc.SourceTitle.Value, TitleSource.Source
    | None, _ -> Paths.fileNameOf occurrence.Entry.Path, TitleSource.FileName

[<RequireQualifiedAccess>]
type AssetState =
    | Present
    | Missing
    /// Existence cannot be confirmed (no listing, or the listing was truncated).
    | Unknown

/// The resolved source location of a publication.
[<RequireQualifiedAccess>]
type Origin =
    | GitHub of GitHubSource * sha: string
    | Supplied

type Publication =
    { Config: ReportConfig
      Brand: Brand.BrandProfile
      Origin: Origin option
      Occurrences: Occurrence list
      Excluded: DocumentEntry list
      Listing: Provider.TreeListing option
      ConfigDiagnostics: Diagnostic list }

let sourceRoot (config: ReportConfig) =
    match config.Source with
    | SourceConfig.GitHub g -> g.Root
    | SourceConfig.Supplied -> ""

let compose (config: ReportConfig) (states: Map<string, DocState>) origin listing configDiagnostics =
    let brand, brandDiags = Brand.resolve config.Brand

    { Config = config
      Brand = brand
      Origin = origin
      Occurrences =
        included config
        |> List.mapi (fun i entry ->
            { Entry = entry
              Ordinal = i + 1
              State = states |> Map.tryFind entry.Id |> Option.defaultValue DocState.Pending })
      Excluded = config.Documents |> List.filter (fun e -> not e.Include)
      Listing = listing
      ConfigDiagnostics = configDiagnostics @ brandDiags }

/// Path relative to the source root as listed by the provider.
let private listed (publication: Publication) (path: string) =
    let root = sourceRoot publication.Config

    let relative =
        if root = "" then Some path
        elif path.StartsWith(root + "/") then Some(path.Substring(root.Length + 1))
        else None

    match publication.Listing, relative with
    | Some listing, Some rel when listing.Entries |> List.exists (fun e -> e.Path = rel) -> AssetState.Present
    | Some listing, Some _ when not listing.Truncated -> AssetState.Missing
    // The listing covers the report's directory only; a file elsewhere in
    // the repository cannot be confirmed from it, so it is neither present
    // nor missing (TXT-126).
    | Some _, None -> AssetState.Unknown
    | _ -> AssetState.Unknown

/// Paths in configuration are relative to the source root; links resolved by
/// the parser are relative to the repository. Both are compared repository-relative.
let repositoryPath (config: ReportConfig) (path: string) =
    Paths.combine (sourceRoot config) path

let assetState publication path = listed publication path

/// Namespaced, collision-free element identifiers (generated).
module Ids =
    let document (occurrenceId: string) = $"doc-{occurrenceId}"
    let heading (occurrenceId: string) (anchor: string) = $"{occurrenceId}--{anchor}"
    /// Footnote identifiers share the heading namespace with reserved prefixes
    /// ("fn:" and "fnref:" cannot occur in a heading slug).
    let footnote (occurrenceId: string) (label: string) = heading occurrenceId ("fn:" + label)
    let footnoteRef (occurrenceId: string) (label: string) = heading occurrenceId ("fnref:" + label)

[<RequireQualifiedAccess>]
type LinkResolution =
    /// A safe external URL.
    | External of url: string
    /// Another (or the same) document of this report.
    | Document of occurrenceId: string * anchor: string option
    /// A non-Markdown file of the source at the report revision.
    | Asset of repositoryPath: string * state: AssetState
    /// A Markdown file of the source that is not part of this report.
    | OutsideReport of repositoryPath: string * state: AssetState
    /// A document deliberately excluded from this report.
    | Excluded of repositoryPath: string
    /// Shown visibly, never guessed.
    | Unresolved of raw: string * reason: string

/// Whether a fragment names something the loaded document defines: a heading
/// anchor or a footnote. Unknown while the document is not loaded.
let private anchorExists (publication: Publication) (occurrenceId: string) (fragment: string) =
    publication.Occurrences
    |> List.tryFind (fun o -> o.Entry.Id = occurrenceId)
    |> Option.bind (fun o ->
        match o.State with
        | DocState.Loaded doc ->
            Some(
                doc.Headings |> List.exists (fun h -> h.Anchor = fragment)
                || doc.Footnotes |> List.exists (fun f -> fragment = "fn:" + f.Label || fragment = "fnref:" + f.Label)
            )
        | _ -> None)
    |> Option.defaultValue true

let rec resolveLink (publication: Publication) (fromOccurrence: string) (target: Target) : LinkResolution =
    match resolveTarget publication fromOccurrence target with
    | LinkResolution.Document (id, Some fragment) when not (anchorExists publication id fragment) ->
        LinkResolution.Unresolved("#" + fragment, "no section with this anchor in the target document")
    | resolution -> resolution

and private resolveTarget (publication: Publication) (fromOccurrence: string) (target: Target) : LinkResolution =
    match target with
    | Target.External url -> LinkResolution.External url
    | Target.Unsafe raw -> LinkResolution.Unresolved(raw, "unsafe link scheme refused")
    | Target.Invalid (raw, reason) -> LinkResolution.Unresolved(raw, reason)
    | Target.Fragment fragment -> LinkResolution.Document(fromOccurrence, Some fragment)
    | Target.Internal (path, fragment) ->
        let inReport =
            publication.Occurrences
            |> List.tryFind (fun o -> repositoryPath publication.Config o.Entry.Path = path)

        match inReport with
        | Some occurrence -> LinkResolution.Document(occurrence.Entry.Id, fragment)
        | None when publication.Excluded |> List.exists (fun e -> repositoryPath publication.Config e.Path = path) ->
            LinkResolution.Excluded path
        | None when Paths.isMarkdown path -> LinkResolution.OutsideReport(path, listed publication path)
        | None -> LinkResolution.Asset(path, listed publication path)

let tryOccurrence (publication: Publication) (id: string) =
    publication.Occurrences |> List.tryFind (fun o -> o.Entry.Id = id)

let previousAndNext (publication: Publication) (id: string) =
    let indexed = publication.Occurrences |> List.indexed
    let index = indexed |> List.tryFind (fun (_, o) -> o.Entry.Id = id) |> Option.map fst

    match index with
    | None -> None, None
    | Some i -> List.tryItem (i - 1) publication.Occurrences, List.tryItem (i + 1) publication.Occurrences

let loadedDocument (occurrence: Occurrence) =
    match occurrence.State with
    | DocState.Loaded doc -> Some doc
    | _ -> None

/// Every link and image target in a document, with the source line of the
/// top-level block that contains it.
let rec private inlineTargets (inlines: Inline list) : (Target * bool) list =
    inlines
    |> List.collect (function
        | Inline.Link (target, _, content) -> (target, false) :: inlineTargets content
        | Inline.Image (Target.Unsafe raw, _, _) when Paths.isEmbeddedRaster raw -> []
        | Inline.Image (target, _, _) -> [ target, true ]
        | Inline.Emphasis xs
        | Inline.Strong xs
        | Inline.Strikethrough xs -> inlineTargets xs
        | _ -> [])

let rec blockTargets (block: Block) : (Target * bool) list =
    match block with
    | Block.Heading (_, _, content)
    | Block.Paragraph content -> inlineTargets content
    | Block.List (_, _, items) -> items |> List.collect (fun i -> i.Blocks |> List.collect blockTargets)
    | Block.Quote blocks
    | Block.Alert (_, blocks) -> blocks |> List.collect blockTargets
    | Block.Table (_, header, rows) -> (header :: rows) |> List.concat |> List.collect inlineTargets
    | _ -> []

let documentTargets (doc: Document) =
    (doc.Blocks |> List.collect (fun b -> blockTargets b.Block |> List.map (fun t -> b.Line, t)))
    @ (doc.Footnotes |> List.collect (fun f -> f.Blocks |> List.collect blockTargets |> List.map (fun t -> 0, t)))
