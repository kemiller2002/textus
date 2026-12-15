/// Provider-independent acquisition contract plus the public GitHub adapter.
/// Everything here is pure: it builds request descriptions and interprets
/// responses. Effects are executed by the host (Limen in the browser, the
/// server's HTTP client in protected mode).
module Textus.Core.Provider

open System
open System.Text.Json
open System.Text.RegularExpressions

/// Provider outcomes distinguish every failure; failure is never an empty
/// successful collection (architecture: typed contracts).
[<RequireQualifiedAccess>]
type FetchFailure =
    | NotFound
    | Unauthorized
    | Forbidden
    | RateLimited of resetEpochSeconds: int64 option
    | TooLarge
    | Unavailable of detail: string
    | InvalidData of detail: string
    | Cancelled

let describe =
    function
    | FetchFailure.NotFound -> "not found at this revision"
    | FetchFailure.Unauthorized -> "sign-in required"
    | FetchFailure.Forbidden -> "access denied"
    | FetchFailure.RateLimited None -> "the provider's rate limit was reached"
    | FetchFailure.RateLimited (Some reset) ->
        let at = DateTimeOffset.FromUnixTimeSeconds(reset).ToString("HH:mm 'UTC'")
        $"the provider's rate limit was reached (resets at {at})"
    | FetchFailure.TooLarge -> "larger than the permitted size"
    | FetchFailure.Unavailable detail -> $"unavailable ({detail})"
    | FetchFailure.InvalidData detail -> $"returned invalid data ({detail})"
    | FetchFailure.Cancelled -> "cancelled"

/// A file in a resolved tree listing.
type TreeEntry =
    { Path: string
      BlobSha: string
      Size: int64 }

type TreeListing =
    { Entries: TreeEntry list
      /// The provider truncated the listing: completeness cannot be claimed.
      Truncated: bool }

/// A request the host performs. Public requests carry no credentials. A
/// reader's own GitHub token, when they have entered one for this tab, is
/// carried in `Bearer` and only ever on requests to the GitHub API host.
type Request =
    { Url: string
      Accept: string option
      Bearer: string option
      /// Text body expected (vs JSON).
      Text: bool }

/// Whether a request reads an image. The host hands an image's bytes over
/// as base64 rather than as text, which would corrupt them.
let wantsBytes (request: Request) =
    (match request.Url.IndexOf '?' with
     | -1 -> request.Url
     | i -> request.Url.Substring(0, i))
    |> Paths.isImage

let private base64Shape = System.Text.RegularExpressions.Regex("^[A-Za-z0-9+/]+={0,2}$")

/// Whether a response body is base64 and nothing else, so that it can be
/// placed in a `data:` address unchanged.
let isBase64 (body: string) = not (isNull body) && base64Shape.IsMatch body

/// The browser-visible location of report content. Public reports read
/// GitHub directly; protected reports read only the Textus server's
/// authorized routes and never see repository credentials.
[<RequireQualifiedAccess>]
type Endpoint =
    | PublicGitHub
    /// Base path of the protected server API, e.g. "/api".
    | Protected of apiBase: string * reportId: string

module GitHub =
    let private segment = Regex("^[A-Za-z0-9_.-]{1,100}$")

    let validName (s: string) = segment.IsMatch s && s <> "." && s <> ".."

    let encodeRef (r: string) =
        r.Split('/') |> Array.map Uri.EscapeDataString |> String.concat "/"

    let commitRequest owner repository gitRef =
        { Url = $"https://api.github.com/repos/{owner}/{repository}/commits/{encodeRef gitRef}"
          Accept = Some "application/vnd.github.sha"
          Bearer = None
          Text = true }

    let treeRequest owner repository (sha: string) (root: string) =
        let treeish = if root = "" then sha else sha + ":" + Paths.encodePath root

        { Url = $"https://api.github.com/repos/{owner}/{repository}/git/trees/{treeish}?recursive=1"
          Accept = Some "application/vnd.github+json"
          Bearer = None
          Text = false }

    let rawUrl owner repository (sha: string) (path: string) =
        $"https://raw.githubusercontent.com/{owner}/{repository}/{sha}/{Paths.encodePath path}"

    let rawRequest owner repository sha path =
        { Url = rawUrl owner repository sha path
          Accept = None
          Bearer = None
          Text = true }

    let private apiHost = "https://api.github.com/"
    let private rawHost = "https://raw.githubusercontent.com/"

    // Fine-grained and classic personal tokens. The restricted alphabet also
    // keeps anything pasted here from ever forming a second header.
    let private tokenShape = Regex("^(github_pat_|ghp_)[A-Za-z0-9_]{20,255}$")

    /// A reader's personal GitHub token, trimmed, or why it was refused.
    let parseToken (input: string) : Result<string, string> =
        let token = (if isNull input then "" else input).Trim()

        if tokenShape.IsMatch token then Ok token
        else Error "That does not look like a GitHub personal access token. A fine-grained token starts with github_pat_."

    /// A raw-host file address as the equivalent GitHub API request. The raw
    /// host does not accept a token from a browser; the contents endpoint does.
    let private contentsRequest (request: Request) =
        match request.Url.Substring(rawHost.Length).Split('/', 4) with
        | [| owner; repository; sha; path |] ->
            Some
                { request with
                    Url = $"{apiHost}repos/{owner}/{repository}/contents/{path}?ref={sha}"
                    Accept = Some "application/vnd.github.raw+json" }
        | _ -> None

    /// Applies a reader's token to a request. The token is attached only to
    /// GitHub API requests; a raw-host file read becomes the API read of the
    /// same file at the same commit. Requests to any other host, and every
    /// request when there is no token, pass through unchanged and
    /// uncredentialed.
    let authorize (token: string option) (request: Request) : Request =
        match token with
        | None -> request
        | Some token ->
            let viaApi = if request.Url.StartsWith rawHost then contentsRequest request else Some request

            match viaApi with
            | Some api when api.Url.StartsWith apiHost -> { api with Bearer = Some token }
            | _ -> request

    /// Human-readable location of a source file at the exact revision.
    let blobUrl owner repository (sha: string) (path: string) =
        $"https://github.com/{owner}/{repository}/blob/{sha}/{Paths.encodePath path}"

    let commitUrl owner repository (sha: string) =
        $"https://github.com/{owner}/{repository}/commit/{sha}"

    /// Interprets an HTTP status (and rate-limit headers) as a failure.
    let classify (status: int64) (headers: Map<string, string>) : FetchFailure option =
        let header name = headers |> Map.tryFind name
        let reset = header "x-ratelimit-reset" |> Option.bind (fun v -> match Int64.TryParse v with | true, n -> Some n | _ -> None)

        match status with
        | s when s >= 200L && s < 300L -> None
        | 404L -> Some FetchFailure.NotFound
        | 401L -> Some FetchFailure.Unauthorized
        | 429L -> Some(FetchFailure.RateLimited reset)
        | 403L when header "x-ratelimit-remaining" = Some "0" -> Some(FetchFailure.RateLimited reset)
        | 403L -> Some FetchFailure.Forbidden
        | 413L -> Some FetchFailure.TooLarge
        | s -> Some(FetchFailure.Unavailable $"HTTP {s}")

    /// The commits endpoint with the sha media type returns the bare SHA.
    let parseCommitSha (body: string) =
        let sha = body.Trim()
        if ReportConfig.isCommitSha sha then Ok sha else Error(FetchFailure.InvalidData "expected a commit SHA")

    let parseTree (json: string) : Result<TreeListing, FetchFailure> =
        try
            use document = JsonDocument.Parse json
            let root = document.RootElement

            let truncated =
                match root.TryGetProperty "truncated" with
                | true, v when v.ValueKind = JsonValueKind.True -> true
                | _ -> false

            match root.TryGetProperty "tree" with
            | true, tree when tree.ValueKind = JsonValueKind.Array ->
                let entries =
                    tree.EnumerateArray()
                    |> Seq.choose (fun item ->
                        let str (name: string) =
                            match item.TryGetProperty name with
                            | true, v when v.ValueKind = JsonValueKind.String -> Some(v.GetString())
                            | _ -> None

                        match str "type", str "path", str "sha" with
                        | Some "blob", Some path, Some sha ->
                            let size =
                                match item.TryGetProperty "size" with
                                | true, v when v.ValueKind = JsonValueKind.Number -> v.GetInt64()
                                | _ -> 0L

                            Some { Path = path; BlobSha = sha; Size = size }
                        | _ -> None)
                    |> List.ofSeq

                Ok { Entries = entries; Truncated = truncated }
            | _ -> Error(FetchFailure.InvalidData "tree listing has no entries")
        with ex ->
            Error(FetchFailure.InvalidData(ex.GetType().Name))

    type RepositoryLocation =
        { Owner: string
          Repository: string
          Ref: string option
          Path: string option }

    /// Accepts "owner/repo", "https://github.com/owner/repo",
    /// ".../tree/<ref>/<path>" and ".../blob/<ref>/<path>". For tree/blob URLs
    /// the first segment after tree/blob is taken as the ref (a ref containing
    /// '/' must be entered separately).
    let parseLocation (input: string) : Result<RepositoryLocation, string> =
        let trimmed = (if isNull input then "" else input.Trim()).TrimEnd('/')

        let path =
            if trimmed.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) then
                trimmed.Substring("https://github.com/".Length)
            elif trimmed.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase) then
                trimmed.Substring("http://github.com/".Length)
            elif trimmed.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase) then
                trimmed.Substring("github.com/".Length)
            else
                trimmed

        let path = match path.IndexOfAny [| '?'; '#' |] with -1 -> path | i -> path.Substring(0, i)

        match path.Split('/', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray with
        | owner :: repo :: rest when validName owner && validName (repo.Replace(".git", "")) ->
            let repo = if repo.EndsWith ".git" then repo.Substring(0, repo.Length - 4) else repo

            match rest with
            | [] -> Ok { Owner = owner; Repository = repo; Ref = None; Path = None }
            | ("tree" | "blob") :: gitRef :: more ->
                Ok
                    { Owner = owner
                      Repository = repo
                      Ref = Some(Uri.UnescapeDataString gitRef)
                      Path = (if more.IsEmpty then None else Some(more |> List.map Uri.UnescapeDataString |> String.concat "/")) }
            | _ -> Error "Enter a GitHub repository address such as https://github.com/owner/repository."
        | _ -> Error "Enter a GitHub repository address such as https://github.com/owner/repository."

/// Content supplied directly to Textus Core: identity is a digest of bytes.
module Supplied =
    let digest (text: string) =
        let bytes = Text.Encoding.UTF8.GetBytes text
        Security.Cryptography.SHA256.HashData bytes |> Convert.ToHexString |> _.ToLowerInvariant()

    let identity (source: string) (path: string) (text: string) =
        { Source = SourceId source
          Revision = Revision.SuppliedDigest(digest text)
          Path = path }
