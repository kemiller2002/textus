/// A simulated GitHub and Fides for the protected server: the synthetic
/// fixture served as a private repository, known tokens mapped to people, and
/// a record of every read so tests can prove denied requests read nothing.
module Textus.Server.Tests.Support

open System
open System.IO
open System.Security.Cryptography
open System.Text
open Fides
open Textus.Server
open Textus.Server.Api

let repoRoot =
    let rec up (dir: DirectoryInfo) =
        if File.Exists(Path.Combine(dir.FullName, "global.json")) then dir.FullName
        elif isNull dir.Parent then failwith "repository root not found"
        else up dir.Parent

    up (DirectoryInfo AppContext.BaseDirectory)

let fixtureRoot = "examples/helix-note-synthetic"
let owner = "kemiller2002"
let repository = "textus"
let head = String('c', 40)
let older = String('b', 40)

let files: Map<string, byte[]> =
    let dir = Path.Combine(repoRoot, fixtureRoot)

    Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
    |> Array.map (fun f -> fixtureRoot + "/" + Path.GetRelativePath(dir, f).Replace('\\', '/'), File.ReadAllBytes f)
    |> Map.ofArray
    // A file in the same directory that no configuration mentions.
    |> Map.add (fixtureRoot + "/internal-notes.md") (Encoding.UTF8.GetBytes "# Not for readers\n\nSECRET-UNLISTED-CONTENT")
    |> Map.add (fixtureRoot + "/deploy.yaml") (Encoding.UTF8.GetBytes "token: not-a-real-token")
    // Files of a served type that sit under the report root but outside every
    // configured asset root: unrelated material that must stay private (SR-001).
    |> Map.add (fixtureRoot + "/payroll-ledger.csv") (Encoding.UTF8.GetBytes "name,amount\nSECRET-UNRELATED-LEDGER,1")
    |> Map.add (fixtureRoot + "/scans/other-case-scan.png") (Encoding.UTF8.GetBytes "SECRET-UNRELATED-SCAN")
    |> Map.add (fixtureRoot + "/assets-archive/old.pdf") (Encoding.UTF8.GetBytes "SECRET-UNRELATED-ARCHIVE")

let blobSha (bytes: byte[]) = Convert.ToHexString(SHA1.HashData bytes).ToLowerInvariant()

let treeJson (root: string) =
    let entries =
        files
        |> Map.toList
        |> List.filter (fun (p, _) -> p.StartsWith(root + "/"))
        |> List.map (fun (p, bytes) ->
            let relative = p.Substring(root.Length + 1)
            $"""{{"path":"{relative}","type":"blob","sha":"{blobSha bytes}","size":{bytes.Length}}}""")

    $"""{{"sha":"{head}","truncated":false,"tree":[{String.Join(",", entries)}]}}"""

let alice = "github:1001"
let bob = "github:1002"
let carol = "github:1003"

let tokens =
    Map.ofList
        [ "ghu_alice", alice
          "ghu_bob", bob
          "ghu_carol", carol ]

let policyJson =
    $$"""
{
  "version": 1,
  "githubApp": { "appId": "12345", "installationId": 678, "owner": "{{owner}}" },
  "publications": [
    {
      "id": "case-1",
      "repository": "{{owner}}/{{repository}}",
      "ref": "main",
      "configuration": "{{fixtureRoot}}/textus.report.yaml",
      "readers": [
        { "principal": "{{alice}}", "resources": ["manifest", "document", "asset"] },
        { "principal": "{{bob}}", "resources": ["manifest", "document"] }
      ]
    },
    {
      "id": "case-2",
      "repository": "{{owner}}/{{repository}}",
      "ref": "{{older}}",
      "configuration": "{{fixtureRoot}}/textus.report.harbor.yaml",
      "readers": [ { "principal": "{{carol}}", "resources": ["manifest", "document", "asset"] } ]
    }
  ]
}
"""

let policy =
    match Policy.parse policyJson with
    | Ok p -> p
    | Error problems -> failwithf "fixture policy refused: %A" problems

type World =
    { mutable Reads: GitHubRead list
      mutable Logs: string list
      mutable IdentityUp: bool
      mutable GrantUp: bool }

let world () =
    { Reads = []
      Logs = []
      IdentityUp = true
      GrantUp = true }

let ports (w: World) : Ports =
    { Identify =
        fun token ->
            async {
                if not w.IdentityUp then
                    return Error ProviderRefusal.Unavailable
                else
                    match tokens.TryFind(Secret.reveal token) with
                    | Some principal ->
                        return
                            Ok
                                { Provider = GitHub.id
                                  Subject = principal.Substring("github:".Length)
                                  Login = "reader"
                                  Name = None
                                  AuthenticatedAt = None }
                    | None -> return Error ProviderRefusal.TokenRejected
            }
      Grant =
        fun _ ->
            async.Return(if w.GrantUp then Ok(Secret.create<SecretKind.InstallationToken> "ghs_simulated") else Error "unavailable")
      Read =
        fun token what ->
            async {
                w.Reads <- what :: w.Reads
                Xunit.Assert.Equal("ghs_simulated", Secret.reveal token)

                return
                    match what with
                    | HeadOf(o, r, "main") when o = owner && r = repository -> Content(Encoding.UTF8.GetBytes head)
                    | HeadOf _ -> Missing
                    | TreeOf(_, _, _, root) -> Content(Encoding.UTF8.GetBytes(treeJson root))
                    | FileAt(_, _, _, path) ->
                        match files.TryFind path with
                        | Some bytes -> Content bytes
                        | None -> Missing
            }
      Log = fun line -> w.Logs <- line :: w.Logs }


let request (token: string option) (path: string) =
    { Path = path
      Query = Map.empty
      Authorization = token |> Option.map (fun t -> "Bearer " + t)
      Correlation = "test" }

let run (w: World) (req: ApiRequest) = handle (Some policy) (ports w) req |> Async.RunSynchronously

let bodyText (response: ApiResponse) = Encoding.UTF8.GetString response.Body

let header name (response: ApiResponse) =
    response.Headers |> List.tryFind (fun (n, _) -> n = name) |> Option.map snd
