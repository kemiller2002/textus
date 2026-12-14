/// Authorization for protected publications. Fides establishes who the
/// reader is; this module, the server-side enforcement point, decides what
/// they may read (Fides AUTHORIZATION-OWNERSHIP: the component that holds the
/// enforcement point owns the decision). Every function is pure and every
/// unknown input denies.
module Textus.Server.Access

open Textus.Core
open Textus.Core.ReportConfig
open Textus.Server.Policy

/// The shared Echelon decision shape (Fides AUTHORIZATION-OWNERSHIP §4).
type DenyReason =
    /// No or invalid session: the reader must sign in.
    | Unauthenticated
    /// Signed in, not allowed.
    | NotPermitted
    /// An input is missing or unusable: deny and report an outage.
    | DecisionUnavailable

type Decision =
    | Permit
    | Deny of DenyReason

type AccessRequest =
    { Principal: string option
      Publication: string
      Kind: ResourceKind }

/// Default deny: a reader is permitted only when the policy loaded, the
/// publication exists, and the reader is listed with this resource kind.
/// An unknown publication is indistinguishable from a forbidden one.
let decide (policy: Policy option) (request: AccessRequest) =
    match policy, request.Principal with
    | None, _ -> Deny DecisionUnavailable
    | Some _, None -> Deny Unauthenticated
    | Some policy, Some principal ->
        policy.Publications
        |> Map.tryFind request.Publication
        |> Option.filter (fun publication ->
            publication.Readers
            |> List.exists (fun reader -> reader.Principal = principal && reader.Resources.Contains request.Kind))
        |> Option.map (fun _ -> Permit)
        |> Option.defaultValue (Deny NotPermitted)

// ---------------------------------------------------------------------------
// Which repository paths a publication exposes.

/// Asset file types served, with the media type they are served as. Anything
/// else (SVG, HTML, Markdown, YAML, scripts) is never served as an asset.
let assetTypes =
    Map.ofList
        [ "png", "image/png"
          "jpg", "image/jpeg"
          "jpeg", "image/jpeg"
          "gif", "image/gif"
          "webp", "image/webp"
          "avif", "image/avif"
          "pdf", "application/pdf"
          "csv", "text/csv; charset=utf-8"
          "txt", "text/plain; charset=utf-8" ]

/// The publication's source root, taken from its configuration, provided the
/// configuration names the same repository as the policy. A mismatch or a
/// non-GitHub source cannot be decided and denies.
let rootOf (publication: Publication) (config: ReportConfig) =
    match config.Source with
    | SourceConfig.GitHub source when
        System.String.Equals(source.Owner, publication.Owner, System.StringComparison.OrdinalIgnoreCase)
        && System.String.Equals(source.Repository, publication.Repository, System.StringComparison.OrdinalIgnoreCase)
        ->
        Paths.normalize source.Root |> Result.toOption
    | _ -> None

type Admission =
    /// The repository path to read, relative to the repository root.
    | Admitted of repositoryPath: string
    | NotInPublication

/// Whether a path (relative to the publication root) is part of the
/// publication: a configured, included document; a configured asset; or a
/// file of a served asset type under a directory the configuration names in
/// `assetRoots`. A file that merely sits under the report root is not part
/// of the publication (security review SR-001): with no `assetRoots`, only
/// explicitly listed assets are served.
let admit (config: ReportConfig) (root: string) (kind: ResourceKind) (path: string) =
    match Paths.normalize path with
    | Ok "" | Error _ -> NotInPublication
    | Ok relative ->
        let admitted =
            match kind with
            | ResourceKind.Document -> included config |> List.exists (fun d -> Paths.normalize d.Path = Ok relative)
            | ResourceKind.Asset ->
                config.Assets |> List.exists (fun a -> Paths.normalize a.Path = Ok relative)
                || (assetTypes.ContainsKey(Paths.extensionOf relative)
                    && config.AssetRoots |> List.exists (fun directory -> directory <> "" && relative.StartsWith(directory + "/", System.StringComparison.Ordinal)))
            | ResourceKind.Manifest -> false

        if admitted then Admitted(Paths.combine root relative) else NotInPublication

/// The media type an admitted asset is served as. Configured assets of other
/// types are offered only as opaque downloads.
let assetMediaType (path: string) =
    assetTypes |> Map.tryFind (Paths.extensionOf path) |> Option.defaultValue "application/octet-stream"
