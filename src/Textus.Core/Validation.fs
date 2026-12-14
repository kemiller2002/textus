/// Publication validation (TXT-066): what was selected, what loaded, what is
/// missing or broken, and whether formal output may be produced. Draft
/// viewing is always possible; formal print/snapshot is blocked by default
/// while required content is missing.
module Textus.Core.Validation

open Textus.Core.Composition
open Textus.Core.ReportConfig

type Problem =
    { Occurrence: string option
      Path: string option
      Line: int option
      Message: string }

type Summary =
    { Selected: int
      Loaded: int
      Pending: int
      Failed: Problem list
      MissingDocuments: Problem list
      ParseErrors: Problem list
      Unsupported: Problem list
      BrokenReferences: Problem list
      MissingAssets: Problem list
      UnverifiedAssets: Problem list
      Configuration: Diagnostic list
      RevisionNote: string option
      /// Every included document loaded and nothing required is missing.
      Complete: bool
      /// Formal output may be produced without an explicit acceptance.
      PrintReady: bool }

let private problem occ path line message =
    { Occurrence = occ
      Path = path
      Line = line
      Message = message }

let rec private anchorsOf (doc: Document) = doc.Headings |> List.map _.Anchor |> Set.ofList

let summarize (publication: Publication) : Summary =
    let occurrences = publication.Occurrences
    let byState f = occurrences |> List.filter (fun o -> f o.State)

    let loaded = byState (function DocState.Loaded _ -> true | _ -> false)
    let pending = byState (function DocState.Pending | DocState.Loading -> true | _ -> false)

    let failed =
        occurrences
        |> List.choose (fun o ->
            match o.State with
            | DocState.Failed failure -> Some(problem (Some o.Entry.Id) (Some o.Entry.Path) None $"Could not load: {Provider.describe failure}.")
            | _ -> None)

    let absent =
        occurrences
        |> List.choose (fun o ->
            match o.State with
            | DocState.Absent -> Some(problem (Some o.Entry.Id) (Some o.Entry.Path) None "Selected document is not present at this revision.")
            | _ -> None)

    let docs = loaded |> List.choose (fun o -> loadedDocument o |> Option.map (fun d -> o, d))

    let diagnosticsWhere predicate =
        docs
        |> List.collect (fun (o, d) ->
            d.Diagnostics
            |> List.filter predicate
            |> List.map (fun x -> problem (Some o.Entry.Id) x.Path x.Line x.Message))

    let parseErrors = diagnosticsWhere (fun d -> d.Severity = Severity.Error)
    let unsupported = diagnosticsWhere (fun d -> d.Code = "unsupported-block" || d.Code.StartsWith "raw-html")

    let anchorsById = docs |> List.map (fun (o, d) -> o.Entry.Id, anchorsOf d) |> Map.ofList

    let references =
        docs
        |> List.collect (fun (o, d) ->
            documentTargets d
            |> List.map (fun (line, (target, isImage)) -> o, line, target, isImage, resolveLink publication o.Entry.Id target))

    let lineOf l = if l > 0 then Some l else None

    let broken =
        references
        |> List.choose (fun (o, line, _, _, resolution) ->
            let at = Some o.Entry.Id, Some o.Entry.Path, lineOf line

            let report message =
                let occ, path, l = at
                Some(problem occ path l message)

            match resolution with
            | LinkResolution.Unresolved (raw, reason) -> report $"Unresolved reference '{raw}': {reason}."
            | LinkResolution.Excluded path -> report $"Reference to '{path}', which is excluded from this report."
            | LinkResolution.OutsideReport (path, AssetState.Missing) -> report $"Reference to '{path}', which does not exist at this revision."
            | LinkResolution.Document (target, Some anchor) ->
                match Map.tryFind target anchorsById with
                | Some anchors when not (anchors.Contains anchor) -> report $"Reference to heading '#{anchor}' in '{target}', which has no such heading."
                | _ -> None
            | _ -> None)

    let assetProblems state =
        references
        |> List.choose (fun (o, line, _, _, resolution) ->
            match resolution with
            | LinkResolution.Asset (path, s) when s = state ->
                let message =
                    match state with
                    | AssetState.Missing -> $"Asset '{path}' is missing at this revision."
                    | _ -> $"Asset '{path}' could not be verified (source listing unavailable or incomplete)."

                Some(problem (Some o.Entry.Id) (Some o.Entry.Path) (lineOf line) message)
            | _ -> None)
        |> List.distinctBy (fun p -> p.Occurrence, p.Message)

    let configuredAssets =
        publication.Config.Assets
        |> List.choose (fun a ->
            match assetState publication (repositoryPath publication.Config a.Path) with
            | AssetState.Missing ->
                let repoPath = repositoryPath publication.Config a.Path
                Some(problem None (Some repoPath) None ((if a.Required then "Required asset" else "Optional asset") + $" '{repoPath}' is missing at this revision."))
            | _ -> None)

    // A missing asset blocks formal output when it is declared required, or
    // when a document references it and configuration has not explicitly
    // declared it optional.
    let declaredOptional =
        publication.Config.Assets
        |> List.filter (fun a -> not a.Required)
        |> List.map (fun a -> repositoryPath publication.Config a.Path)
        |> Set.ofList

    let referencedMissing =
        references
        |> List.exists (fun (_, _, _, _, resolution) ->
            match resolution with
            | LinkResolution.Asset (path, AssetState.Missing) -> not (declaredOptional.Contains path)
            | _ -> false)

    let requiredAssetMissing =
        referencedMissing
        || publication.Config.Assets
           |> List.exists (fun a -> a.Required && assetState publication (repositoryPath publication.Config a.Path) = AssetState.Missing)

    let requiredDocumentsMissing =
        occurrences
        |> List.exists (fun o ->
            o.Entry.Required
            && (match o.State with
                | DocState.Loaded _ -> false
                | _ -> true))

    // One entry per missing asset: a configured asset is reported once, with
    // its declared status, even when documents also reference it.
    let configuredMissing = configuredAssets |> List.choose _.Path |> Set.ofList

    let missingAssets =
        configuredAssets
        @ (assetProblems AssetState.Missing
           |> List.filter (fun p -> not (configuredMissing |> Set.exists (fun path -> p.Message.Contains $"'{path}'"))))
    let configErrors = publication.ConfigDiagnostics |> List.exists (fun d -> d.Severity = Severity.Error)

    let revisionNote =
        match publication.Origin with
        | Some (Origin.GitHub (_, sha)) -> Some $"All documents and assets are read at commit {sha}."
        | Some Origin.Supplied -> Some "Documents were supplied directly; each is identified by a SHA-256 digest of its content."
        | None -> None

    let complete = failed.IsEmpty && absent.IsEmpty && pending.IsEmpty

    { Selected = occurrences.Length
      Loaded = loaded.Length
      Pending = pending.Length
      Failed = failed
      MissingDocuments = absent
      ParseErrors = parseErrors
      Unsupported = unsupported
      BrokenReferences = broken
      MissingAssets = missingAssets
      UnverifiedAssets = assetProblems AssetState.Unknown
      Configuration = publication.ConfigDiagnostics
      RevisionNote = revisionNote
      Complete = complete
      PrintReady = complete && not requiredDocumentsMissing && not requiredAssetMissing && not configErrors }

/// Print readiness for a subset of occurrences (individual/selected print).
let printReadyFor (publication: Publication) (ids: string list) =
    let chosen = publication.Occurrences |> List.filter (fun o -> List.contains o.Entry.Id ids)

    chosen.Length = ids.Length
    && chosen
       |> List.forall (fun o ->
           match o.State with
           | DocState.Loaded _ -> true
           | _ -> false)

/// Assets that the given occurrences reference, that are missing at this
/// revision and that configuration has not declared optional. Individual and
/// selected print are blocked by these exactly as the complete report is.
let missingRequiredAssetsFor (publication: Publication) (ids: string list) : string list =
    let declaredOptional =
        publication.Config.Assets
        |> List.filter (fun a -> not a.Required)
        |> List.map (fun a -> repositoryPath publication.Config a.Path)
        |> Set.ofList

    publication.Occurrences
    |> List.filter (fun o -> List.contains o.Entry.Id ids)
    |> List.collect (fun o ->
        loadedDocument o
        |> Option.map documentTargets
        |> Option.defaultValue []
        |> List.choose (fun (_, (target, _)) ->
            match resolveLink publication o.Entry.Id target with
            | LinkResolution.Asset (path, AssetState.Missing) when not (declaredOptional.Contains path) -> Some path
            | _ -> None))
    |> List.distinct

let warningCount (summary: Summary) =
    summary.Failed.Length + summary.MissingDocuments.Length + summary.ParseErrors.Length + summary.BrokenReferences.Length + summary.MissingAssets.Length
