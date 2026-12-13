/// The protected publication API, as a function from a request to a
/// response over a small set of ports. The ports are the only effects; the
/// decisions (authentication, authorization, admission, revision coherence)
/// are made here, in order, and any failure stops with a denial.
module Textus.Server.Api

open System
open System.Text
open System.Text.Json
open Fides
open Textus.Core
open Textus.Server.Policy
open Textus.Server.Access

type ApiRequest =
    { /// Path below the API base, e.g. "reports/case-1/documents/summary.md".
      Path: string
      Query: Map<string, string>
      Authorization: string option
      Correlation: string }

type ApiResponse =
    { Status: int
      ContentType: string
      Headers: (string * string) list
      Body: byte[] }

/// What GitHub is asked for, always with the installation token.
type GitHubRead =
    | HeadOf of owner: string * repository: string * gitRef: string
    | TreeOf of owner: string * repository: string * sha: string * root: string
    | FileAt of owner: string * repository: string * sha: string * path: string

type Fetched =
    | Content of byte[]
    | Missing
    /// GitHub refused the installation (wrong scope, suspended) or failed.
    | Unavailable of reason: string

[<NoEquality; NoComparison>]
type Ports =
    { /// Who holds this Fides access token (GitHub user-to-server token).
      Identify: AccessToken -> Async<Result<Identity, ProviderRefusal>>
      /// A read-only installation token for exactly this publication's repository.
      Grant: Publication -> Async<Result<InstallationToken, string>>
      Read: InstallationToken -> GitHubRead -> Async<Fetched>
      /// A log line. Never given document content, paths or tokens.
      Log: string -> unit }

type private Route =
    | Manifest of publication: string
    | Resource of publication: string * kind: ResourceKind * path: string

// ---------------------------------------------------------------------------
// Responses

/// Headers on every API response: never cached, never indexed, never sniffed.
let private privateHeaders =
    [ "Cache-Control", "no-store, private"
      "Pragma", "no-cache"
      "X-Content-Type-Options", "nosniff"
      "X-Robots-Tag", "noindex, nofollow, noarchive"
      "Referrer-Policy", "no-referrer"
      "Vary", "Authorization" ]

let private json status (code: string) =
    { Status = status
      ContentType = "application/json"
      Headers = privateHeaders @ (if status = 401 then [ "WWW-Authenticate", "Bearer" ] else [])
      Body = Encoding.UTF8.GetBytes($"{{\"error\":\"{code}\"}}") }

let private denied =
    function
    | Unauthenticated -> json 401 "unauthenticated"
    | NotPermitted -> json 403 "not_permitted"
    | DecisionUnavailable -> json 503 "unavailable"

let private notFound = json 404 "not_found"
let private revisionChanged = json 409 "revision_changed"

let private ok contentType (extra: (string * string) list) body =
    { Status = 200
      ContentType = contentType
      Headers = privateHeaders @ extra
      Body = body }

// ---------------------------------------------------------------------------
// Parsing

let private decodeSegments (segments: string list) =
    try
        segments |> List.map Uri.UnescapeDataString |> String.concat "/" |> Some
    with _ ->
        None

let private route (path: string) =
    match path.Split('/') |> List.ofArray with
    | [ "reports"; id; "manifest" ] -> Some(Manifest id)
    | "reports" :: id :: "documents" :: (_ :: _ as rest) when List.forall ((<>) "") rest -> decodeSegments rest |> Option.map (fun p -> Resource(id, ResourceKind.Document, p))
    | "reports" :: id :: "assets" :: (_ :: _ as rest) when List.forall ((<>) "") rest -> decodeSegments rest |> Option.map (fun p -> Resource(id, ResourceKind.Asset, p))
    | _ -> None

/// The bearer token, refusing anything that is not a plain token.
let private bearer (authorization: string option) =
    match authorization with
    | Some header when header.StartsWith("Bearer ", StringComparison.Ordinal) ->
        let token = header.Substring(7).Trim()

        if token.Length > 0 && token.Length <= 512 && token |> Seq.forall (fun c -> c > ' ' && c < '\u007f') then
            Some(Secret.create<SecretKind.AccessToken> token)
        else
            None
    | _ -> None

// ---------------------------------------------------------------------------
// The pipeline, as a chain of steps that either continue or stop with a response.

type private Step<'a> = Async<Result<'a, ApiResponse>>

let private stop response : Step<'a> = async.Return(Error response)
let private continueWith value : Step<'a> = async.Return(Ok value)

let private bind (f: 'a -> Step<'b>) (step: Step<'a>) : Step<'b> =
    async {
        match! step with
        | Ok value -> return! f value
        | Error response -> return Error response
    }

let private ofOption response (value: 'a option) : Step<'a> =
    match value with
    | Some v -> continueWith v
    | None -> stop response

let private authenticate (ports: Ports) (request: ApiRequest) : Step<string> =
    match bearer request.Authorization with
    | None -> stop (denied Unauthenticated)
    | Some token ->
        async {
            match! ports.Identify token with
            | Ok identity ->
                match Identity.principal identity with
                | Some principal -> return Ok(Principal.value principal)
                | None -> return Error(denied Unauthenticated)
            | Error(ProviderRefusal.TokenRejected) -> return Error(denied Unauthenticated)
            | Error _ -> return Error(denied DecisionUnavailable)
        }

let private authorize (policy: Policy option) (ports: Ports) (request: ApiRequest) publicationId kind principal : Step<Publication> =
    match decide policy { Principal = Some principal; Publication = publicationId; Kind = kind } with
    | Permit -> policy |> Option.bind (fun p -> p.Publications.TryFind publicationId) |> ofOption (denied DecisionUnavailable)
    | Deny reason ->
        ports.Log $"""{{"event":"denied","reason":"{reason}","kind":"{ResourceKind.code kind}","correlationId":"{request.Correlation}"}}"""
        stop (denied reason)

let private read (ports: Ports) token what : Step<byte[]> =
    async {
        match! ports.Read token what with
        | Content bytes -> return Ok bytes
        | Missing -> return Error notFound
        | Unavailable _ -> return Error(denied DecisionUnavailable)
    }

let private grant (ports: Ports) publication : Step<InstallationToken> =
    async {
        match! ports.Grant publication with
        | Ok token -> return Ok token
        | Error _ -> return Error(denied DecisionUnavailable)
    }

/// The single revision this request reads: the pinned commit, or the ref's
/// current head. A client that names a different revision is told it changed.
let private revision (ports: Ports) (request: ApiRequest) (publication: Publication) token : Step<string> =
    let resolved =
        if ReportConfig.isCommitSha publication.Ref then
            continueWith publication.Ref
        else
            read ports token (HeadOf(publication.Owner, publication.Repository, publication.Ref))
            |> bind (fun bytes ->
                let sha = Encoding.UTF8.GetString(bytes).Trim()
                if ReportConfig.isCommitSha sha then continueWith sha else stop (denied DecisionUnavailable))

    resolved
    |> bind (fun sha ->
        match request.Query.TryFind "rev" with
        | Some rev when rev <> sha -> stop revisionChanged
        | _ -> continueWith sha)

[<NoEquality; NoComparison>]
type private Context =
    { Publication: Publication
      Token: InstallationToken
      Sha: string
      ConfigurationText: string
      Configuration: ReportConfig.ReportConfig
      Root: string }

let private context (ports: Ports) request (publication: Publication) : Step<Context> =
    grant ports publication
    |> bind (fun token ->
        revision ports request publication token
        |> bind (fun sha ->
            read ports token (FileAt(publication.Owner, publication.Repository, sha, publication.Configuration))
            |> bind (fun bytes ->
                let text = Encoding.UTF8.GetString bytes

                match fst (ReportConfig.parse text) with
                | Ok config ->
                    rootOf publication config
                    |> ofOption (denied DecisionUnavailable)
                    |> bind (fun root ->
                        continueWith
                            { Publication = publication
                              Token = token
                              Sha = sha
                              ConfigurationText = text
                              Configuration = config
                              Root = root })
                | Error _ -> stop (denied DecisionUnavailable))))

/// The manifest lists only what the publication exposes, never the rest of
/// the directory.
let private manifest (ports: Ports) (ctx: Context) : Step<ApiResponse> =
    read ports ctx.Token (TreeOf(ctx.Publication.Owner, ctx.Publication.Repository, ctx.Sha, ctx.Root))
    |> bind (fun bytes ->
        match Textus.Core.Provider.GitHub.parseTree (Encoding.UTF8.GetString bytes) with
        | Error _ -> stop (denied DecisionUnavailable)
        | Ok listing ->
            let exposed =
                listing.Entries
                |> List.filter (fun entry ->
                    [ ResourceKind.Document; ResourceKind.Asset ]
                    |> List.exists (fun kind -> admit ctx.Configuration ctx.Root kind entry.Path <> NotInPublication))

            use stream = new IO.MemoryStream()

            (
                use writer = new Utf8JsonWriter(stream)
                writer.WriteStartObject()
                writer.WriteString("sha", ctx.Sha)
                writer.WriteString("configuration", ctx.ConfigurationText)
                writer.WriteStartObject("listing")
                writer.WriteBoolean("truncated", listing.Truncated)
                writer.WriteStartArray("tree")

                exposed
                |> List.iter (fun entry ->
                    writer.WriteStartObject()
                    writer.WriteString("path", entry.Path)
                    writer.WriteString("type", "blob")
                    writer.WriteString("sha", entry.BlobSha)
                    writer.WriteNumber("size", entry.Size)
                    writer.WriteEndObject())

                writer.WriteEndArray()
                writer.WriteEndObject()
                writer.WriteEndObject()
            )

            continueWith (ok "application/json" [] (stream.ToArray())))

let private resource (ports: Ports) (ctx: Context) kind path : Step<ApiResponse> =
    match admit ctx.Configuration ctx.Root kind path with
    | NotInPublication -> stop notFound
    | Admitted repositoryPath ->
        read ports ctx.Token (FileAt(ctx.Publication.Owner, ctx.Publication.Repository, ctx.Sha, repositoryPath))
        |> bind (fun bytes ->
            let revisionHeader = "X-Textus-Revision", ctx.Sha

            match kind with
            | ResourceKind.Document -> continueWith (ok "text/plain; charset=utf-8" [ revisionHeader ] bytes)
            | _ ->
                let mediaType = assetMediaType repositoryPath
                let fileName = Paths.fileNameOf repositoryPath |> String.filter (fun c -> Char.IsAsciiLetterOrDigit c || "._-".Contains c)

                let disposition =
                    if mediaType.StartsWith "image/" || mediaType = "application/pdf" then "inline" else "attachment"

                continueWith (
                    ok
                        mediaType
                        [ revisionHeader
                          "Content-Disposition", $"{disposition}; filename=\"{fileName}\""
                          "Content-Security-Policy", "default-src 'none'; sandbox" ]
                        bytes
                ))

let private respond (step: Step<ApiResponse>) =
    async {
        match! step with
        | Ok response
        | Error response -> return response
    }

/// Handles one API request. `policy` is `None` when no valid policy is
/// loaded, which denies everything (fail closed).
let handle (policy: Policy option) (ports: Ports) (request: ApiRequest) : Async<ApiResponse> =
    match route request.Path with
    | None -> async.Return notFound
    | Some route ->
        let publicationId, kind =
            match route with
            | Manifest id -> id, ResourceKind.Manifest
            | Resource(id, kind, _) -> id, kind

        let authenticated =
            match policy with
            | None -> stop (denied DecisionUnavailable)
            | Some _ -> authenticate ports request

        let pipeline =
            authenticated
            |> bind (authorize policy ports request publicationId kind)
            |> bind (context ports request)
            |> bind (fun ctx ->
                match route with
                | Manifest _ -> manifest ports ctx
                | Resource(_, kind, path) -> resource ports ctx kind path)

        respond pipeline
