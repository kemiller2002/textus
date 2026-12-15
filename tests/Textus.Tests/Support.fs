/// Test support: the synthetic fixture and a pure in-memory GitHub that answers
/// the engine's HTTP effects, so whole reader sessions run without a browser.
module Textus.Tests.Support

open System
open System.IO
open System.Security.Cryptography
open System.Text
open Textus.Core
open Textus.Core.Provider
open Textus.App
open Textus.App.State

let repoRoot =
    let rec up (dir: DirectoryInfo) =
        if File.Exists(Path.Combine(dir.FullName, "global.json")) then dir.FullName
        elif isNull dir.Parent then failwith "repository root not found"
        else up dir.Parent

    up (DirectoryInfo AppContext.BaseDirectory)

let fixtureRoot = "examples/helix-note-synthetic"

/// Every file under a repository directory, keyed by repository path.
let filesUnder (root: string) : Map<string, byte[]> =
    let dir = Path.Combine(repoRoot, root)

    Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
    |> Array.map (fun f -> root + "/" + Path.GetRelativePath(dir, f).Replace('\\', '/'), File.ReadAllBytes f)
    |> Map.ofArray

let fixtureFiles () : Map<string, byte[]> = filesUnder fixtureRoot

/// A complete report assembled from ordinary Markdown not written for Textus.
let ordinaryRoot = "examples/ordinary-markdown-synthetic"
let ordinaryHash = "#/report?gh=kemiller2002/textus&ref=main&config=examples/ordinary-markdown-synthetic/textus.report.yaml"

let fixtureText (relative: string) = File.ReadAllText(Path.Combine(repoRoot, fixtureRoot, relative))

let identity path =
    { Source = SourceId "github:example/fixture"
      Revision = Revision.Commit(String('a', 40))
      Path = path }

let parseDoc path source = Markdown.parse "" (identity path) source

let blobSha (bytes: byte[]) =
    let header = Encoding.ASCII.GetBytes $"blob {bytes.Length}\000"
    Convert.ToHexString(SHA1.HashData(Array.append header bytes)).ToLowerInvariant()

let commitOf (files: Map<string, byte[]>) (salt: int) =
    files
    |> Map.toList
    |> List.map (fun (p, b) -> $"{p}:{blobSha b}")
    |> String.concat "\n"
    |> fun s -> Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(string salt + s))).ToLowerInvariant()

/// An immutable fake repository: commits by SHA and a moving ref.
type FakeGitHub =
    { Owner: string
      Repository: string
      Ref: string
      Commits: Map<string, Map<string, byte[]>>
      Head: string
      Failing: Set<string>
      RateLimited: bool
      /// When set the repository is private: only API requests bearing this
      /// token are answered; everything else is "not found", as on GitHub.
      Token: string option }

module FakeGitHub =
    let create (files: Map<string, byte[]>) =
        let sha = commitOf files 0

        { Owner = "kemiller2002"
          Repository = "textus"
          Ref = "main"
          Commits = Map.ofList [ sha, files ]
          Head = sha
          Failing = Set.empty
          RateLimited = false
          Token = None }

    let change (edits: (string * string option) list) (gh: FakeGitHub) =
        let files =
            edits
            |> List.fold
                (fun (acc: Map<string, byte[]>) (path, content) ->
                    match content with
                    | Some text -> acc.Add(path, Encoding.UTF8.GetBytes text)
                    | None -> acc.Remove path)
                gh.Commits[gh.Head]

        let sha = commitOf files gh.Commits.Count
        { gh with Commits = gh.Commits.Add(sha, files); Head = sha }

    let private json (o: obj) = Text.Json.JsonSerializer.Serialize o

    let private tree (files: Map<string, byte[]>) (root: string) =
        let prefix = if root = "" then "" else root + "/"

        let entries =
            files
            |> Map.toList
            |> List.filter (fun (p, _) -> p.StartsWith prefix)
            |> List.map (fun (p, b) ->
                let rel = p.Substring prefix.Length
                $"{{\"path\":{json rel},\"type\":\"blob\",\"sha\":\"{blobSha b}\",\"size\":{b.Length}}}")
            |> String.concat ","

        $"{{\"tree\":[{entries}],\"truncated\":false}}"

    let notFound = HttpAnswer.Response(404L, "Not Found", Map.empty)

    /// Answer one request URL exactly as the GitHub hosts would.
    let private respondPublic (gh: FakeGitHub) (url: string) : HttpAnswer =
        let api = $"https://api.github.com/repos/{gh.Owner}/{gh.Repository}/"
        let raw = $"https://raw.githubusercontent.com/{gh.Owner}/{gh.Repository}/"

        if gh.RateLimited && url.StartsWith "https://api.github.com/" then
            HttpAnswer.Response(403L, "rate limited", Map.ofList [ "x-ratelimit-remaining", "0"; "x-ratelimit-reset", "1893456000" ])
        elif url.StartsWith(api + "commits/") then
            let reference = Uri.UnescapeDataString(url.Substring((api + "commits/").Length))

            // HEAD names the default branch, as it does on GitHub.
            if reference = gh.Ref || reference = "HEAD" then HttpAnswer.Response(200L, gh.Head, Map.empty)
            elif gh.Commits.ContainsKey reference then HttpAnswer.Response(200L, reference, Map.empty)
            // GitHub answers 422, not 404, for a ref that does not exist.
            else HttpAnswer.Response(422L, "No commit found for SHA", Map.empty)
        elif url.StartsWith(api + "git/trees/") then
            let treeish = Uri.UnescapeDataString(url.Substring((api + "git/trees/").Length).Split('?')[0])
            let sha, root = match treeish.IndexOf ':' with -1 -> treeish, "" | i -> treeish.Substring(0, i), treeish.Substring(i + 1)

            match gh.Commits.TryFind sha with
            | Some files -> HttpAnswer.Response(200L, tree files root, Map.empty)
            | None -> notFound
        elif url.StartsWith raw then
            let rest = url.Substring(raw.Length)
            let sha = rest.Substring(0, rest.IndexOf '/')
            let path = Uri.UnescapeDataString(rest.Substring(sha.Length + 1))

            if gh.Failing.Contains path then HttpAnswer.Response(500L, "error", Map.empty)
            else
                match gh.Commits.TryFind sha |> Option.bind (Map.tryFind path) with
                | Some bytes -> HttpAnswer.Response(200L, Encoding.UTF8.GetString bytes, Map.empty)
                | None -> notFound
        elif url.StartsWith(api + "contents/") then
            // The contents endpoint with the raw media type returns the file.
            let rest = url.Substring((api + "contents/").Length)
            let path, query = match rest.IndexOf '?' with -1 -> rest, "" | i -> rest.Substring(0, i), rest.Substring(i + 1)
            let sha = if query.StartsWith "ref=" then query.Substring 4 else gh.Head
            let path = Uri.UnescapeDataString path

            if gh.Failing.Contains path then HttpAnswer.Response(500L, "error", Map.empty)
            else
                match gh.Commits.TryFind sha |> Option.bind (Map.tryFind path) with
                // The host hands an image over as base64 (see Provider.wantsBytes).
                | Some bytes -> HttpAnswer.Response(200L, (if Paths.isImage path then Convert.ToBase64String bytes else Encoding.UTF8.GetString bytes), Map.empty)
                | None -> notFound
        else
            notFound

    /// Answer a request, enforcing privacy: a private repository answers
    /// only GitHub API requests that bear its token.
    let respondTo (gh: FakeGitHub) (request: Request) : HttpAnswer =
        let own = request.Url.Contains $"/{gh.Owner}/{gh.Repository}/"

        match gh.Token with
        | Some _ when not own -> respondPublic { gh with Token = None } request.Url
        | Some token ->
            let api = request.Url.StartsWith "https://api.github.com/"

            match request.Bearer with
            | Some presented when api && presented = token -> respondPublic gh request.Url
            | Some _ when api -> HttpAnswer.Response(401L, "Bad credentials", Map.empty)
            | _ -> notFound
        | None -> respondPublic gh request.Url

    let respond (gh: FakeGitHub) (url: string) : HttpAnswer =
        respondTo gh { Url = url; Accept = None; Bearer = None; Text = true }

let now = "2026-12-13T00:00:00Z"
let location = { Origin = "https://example.test"; Path = "/textus/" }

/// Run the engine until no requests remain outstanding, answering every
/// HTTP effect from the fake. Returns the final model and every effect seen.
let rec settle (gh: FakeGitHub) (model: Model, effects: Effect list) (seen: Effect list) =
    let requests = effects |> List.choose (function Effect.Http (c, r, _) -> Some(c, r) | _ -> None)

    match requests with
    | [] -> model, seen @ effects
    | _ ->
        let model, more =
            requests
            |> List.fold
                (fun (m, acc) (correlation, request) ->
                    let m, e = Update.update now (Msg.Answered(correlation, FakeGitHub.respondTo gh request)) m
                    m, acc @ e)
                (model, [])

        settle gh (model, more) (seen @ effects)

let openRoute (gh: FakeGitHub) (hash: string) =
    let model = State.initial location (Route.parse "#/") now
    settle gh (Update.update now (Msg.Located hash) model) []

let navigate (gh: FakeGitHub) (hash: string) (model: Model) =
    settle gh (Update.update now (Msg.Located hash) model) []

let activate (gh: FakeGitHub) name key (model: Model) =
    settle gh (Update.update now (Msg.Activated(name, key, None, Map.empty)) model) []

let configHash = "#/report?gh=kemiller2002/textus&ref=main&config=examples/helix-note-synthetic/textus.report.yaml"

let publication (model: Model) =
    model.Session |> Option.bind Update.publicationOf |> Option.defaultWith (fun () -> failwith "no publication")

let rendered (model: Model) = Html.toHtml (Views.view model)

let httpUrls (effects: Effect list) =
    effects |> List.choose (function Effect.Http (_, r, _) -> Some r.Url | _ -> None)

/// A screen render context for a document outside any report session.
let renderContextFor (doc: Document) : Render.Context =
    let config =
        ReportConfig.adhoc { ReportConfig.GitHubSource.Owner = "o"; Repository = "r"; Ref = "main"; Root = "" } "T" [ doc.Identity.Path ] "textus"

    let occurrence: Composition.Occurrence =
        { Entry = (ReportConfig.included config).Head; Ordinal = 1; State = Composition.DocState.Loaded doc }

    let publication = Composition.compose config (Map.ofList [ occurrence.Entry.Id, occurrence.State ]) None None []

    { Publication = publication
      Occurrence = occurrence
      Mode = Render.Mode.Screen
      Shift = 0
      DocumentHref = fun id anchor -> "#" + id + (anchor |> Option.map ((+) "-") |> Option.defaultValue "")
      AssetUrl = id
      SourceUrl = fun _ -> None }
