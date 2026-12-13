/// The real ports: GitHub over HTTPS through Fides. A reader is identified
/// with their Fides (GitHub user-to-server) token; content is read with a
/// read-only installation token that Fides mints for exactly one repository.
/// The only mutable state is the installation token cache, which holds no
/// content and no reader data.
module Textus.Server.GitHubPorts

open System
open System.Net
open System.Net.Http
open System.Threading
open Fides
open Fides.Hosting
open Textus.Core
open Textus.Server.Policy
open Textus.Server.Api

/// The largest body read from GitHub for one document or asset.
let maxBodyBytes = 32L * 1024L * 1024L

let readTimeout = TimeSpan.FromSeconds 20.

let endpoints =
    { GitHub.githubDotCom with UserAgent = "Textus" }

let private runtimePorts (client: HttpClient) : Fides.Hosting.Ports =
    { Send = HttpPort.send client readTimeout
      ReadSecret = fun _ -> Threading.Tasks.Task.FromResult(Error())
      Now = fun () -> DateTimeOffset.UtcNow }

let private run client effect =
    Runtime.run (runtimePorts client) effect |> Async.AwaitTask

/// The one operation Textus performs with the installation: read contents
/// and metadata of the repositories named in the policy.
let operation (policy: Policy) =
    let repositories =
        policy.Publications
        |> Map.values
        |> Seq.map (fun p -> RepositoryName.parse $"{p.Owner}/{p.Repository}")
        |> Seq.choose Result.toOption
        |> Seq.distinct
        |> List.ofSeq

    Scope.create repositories [ "contents", PermissionLevel.Read; "metadata", PermissionLevel.Read ]
    |> Result.toOption
    |> Option.bind (Operation.create "textus.publication.read")

let private requestedScope (publication: Publication) =
    RepositoryName.parse $"{publication.Owner}/{publication.Repository}"
    |> Result.toOption
    |> Option.bind (fun repository ->
        Scope.create [ repository ] [ "contents", PermissionLevel.Read; "metadata", PermissionLevel.Read ] |> Result.toOption)

let private encodeRef (gitRef: string) = Paths.encodePath gitRef

let private url (what: GitHubRead) =
    match what with
    | HeadOf(o, r, gitRef) -> $"{endpoints.ApiUrl}/repos/{o}/{r}/commits/{encodeRef gitRef}", "application/vnd.github.sha"
    | TreeOf(o, r, sha, root) ->
        let treeish = if root = "" then sha else sha + ":" + Paths.encodePath root
        $"{endpoints.ApiUrl}/repos/{o}/{r}/git/trees/{treeish}?recursive=1", "application/vnd.github+json"
    | FileAt(o, r, sha, path) -> $"{endpoints.ApiUrl}/repos/{o}/{r}/contents/{Paths.encodePath path}?ref={sha}", "application/vnd.github.raw+json"

let private readBounded (client: HttpClient) (token: InstallationToken) (what: GitHubRead) =
    async {
        let target, accept = url what
        use message = new HttpRequestMessage(HttpMethod.Get, target)
        message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Secret.reveal token) |> ignore
        message.Headers.TryAddWithoutValidation("Accept", accept) |> ignore
        message.Headers.TryAddWithoutValidation("User-Agent", endpoints.UserAgent) |> ignore
        message.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28") |> ignore
        use cancellation = new CancellationTokenSource(readTimeout)

        try
            use! response =
                client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation.Token)
                |> Async.AwaitTask

            match response.StatusCode with
            | HttpStatusCode.NotFound -> return Missing
            | status when int status >= 200 && int status < 300 ->
                match response.Content.Headers.ContentLength with
                | length when length.HasValue && length.Value > maxBodyBytes -> return Unavailable "too large"
                | _ ->
                    use stream = new IO.MemoryStream()
                    use! body = response.Content.ReadAsStreamAsync(cancellation.Token) |> Async.AwaitTask
                    let buffer = Array.zeroCreate<byte> 81920

                    let rec copy total =
                        async {
                            let! count = body.ReadAsync(buffer, 0, buffer.Length, cancellation.Token) |> Async.AwaitTask

                            if count = 0 then return true
                            elif total + int64 count > maxBodyBytes then return false
                            else
                                stream.Write(buffer, 0, count)
                                return! copy (total + int64 count)
                        }

                    match! copy 0L with
                    | true -> return Content(stream.ToArray())
                    | false -> return Unavailable "too large"
            | status -> return Unavailable $"HTTP {int status}"
        with
        | :? OperationCanceledException -> return Unavailable "timed out"
        | :? HttpRequestException -> return Unavailable "unreachable"
    }

/// Builds the ports for a policy and the App's private key. The installation
/// token cache is per server and per repository scope; it never holds
/// content. Audit lines from Fides are written through `log`.
let create (policy: Policy) (key: AppPrivateKey) (log: string -> unit) : Ports =
    let client = HttpPort.client ()
    let contentClient = new HttpClient(new SocketsHttpHandler(AllowAutoRedirect = false))
    let installation: InstallationRef =
        { AppId = policy.Installation.AppId
          InstallationId = policy.Installation.InstallationId
          Owner = policy.Installation.Owner }

    let identity = ServiceIdentity.create installation key
    let declared = operation policy
    let cache = ref TokenCache.empty
    let gate = new SemaphoreSlim(1, 1)

    let grant (publication: Publication) =
        async {
            match identity, declared, requestedScope publication with
            | Some identity, Some operation, Some scope ->
                do! gate.WaitAsync() |> Async.AwaitTask

                try
                    match TokenCache.find DateTimeOffset.UtcNow (ServiceIdentity.principal identity) scope cache.Value with
                    | Some grant -> return Ok grant.Token
                    | None ->
                        let! audited = run client (ServiceToken.mint endpoints identity operation scope)
                        log (ServiceAudit.line (Guid.NewGuid().ToString "N") audited.Audit)

                        match audited.Result with
                        | Ok grant ->
                            cache.Value <- TokenCache.store DateTimeOffset.UtcNow grant cache.Value
                            return Ok grant.Token
                        | Error refusal -> return Error(MintRefusal.code refusal)
                finally
                    gate.Release() |> ignore
            | _ -> return Error "service identity unavailable"
        }

    { Identify = fun token -> run client (Provider.identify (GitHub.provider endpoints) token)
      Grant = grant
      Read = readBounded contentClient
      Log = log }
