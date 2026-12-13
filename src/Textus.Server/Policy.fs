/// The server-held publication policy: which protected publications exist,
/// where their sources live and who may read which kinds of resource. It is
/// read from a file on the server (never from a repository or the browser),
/// parsed strictly, and any problem refuses the whole policy so the server
/// fails closed.
module Textus.Server.Policy

open System
open System.Text.Json
open System.Text.RegularExpressions
open Textus.Core

[<RequireQualifiedAccess>]
type ResourceKind =
    /// Revision, configuration and the filtered listing of a publication.
    | Manifest
    /// One configured Markdown document (individual, combined and print views all use this).
    | Document
    /// An image or attachment under the publication root.
    | Asset

module ResourceKind =
    let code =
        function
        | ResourceKind.Manifest -> "manifest"
        | ResourceKind.Document -> "document"
        | ResourceKind.Asset -> "asset"

    let parse =
        function
        | "manifest" -> Some ResourceKind.Manifest
        | "document" -> Some ResourceKind.Document
        | "asset" -> Some ResourceKind.Asset
        | _ -> None

type Reader =
    { Principal: string
      Resources: Set<ResourceKind> }

type Publication =
    { Id: string
      Owner: string
      Repository: string
      /// Branch, tag or commit SHA. A SHA makes the publication immutable.
      Ref: string
      /// Path of the report configuration inside the repository.
      Configuration: string
      Readers: Reader list }

type Installation =
    { AppId: string
      InstallationId: int64
      Owner: string }

type Policy =
    { Installation: Installation
      Publications: Map<string, Publication> }

let supportedVersion = 1

let private idPattern = Regex("^[a-z0-9][a-z0-9-]{0,63}$")
let private namePattern = Regex("^[A-Za-z0-9._-]{1,100}$")
let private refPattern = Regex("^[A-Za-z0-9._/-]{1,200}$")

// ---------------------------------------------------------------------------
// Strict JSON reading. Each reader returns a value and the problems found.

type private Read<'a> = Result<'a, string list>

let private properties (element: JsonElement) =
    element.EnumerateObject() |> Seq.map (fun p -> p.Name, p.Value) |> Map.ofSeq

let private unknownKeys (where: string) (allowed: string list) (fields: Map<string, JsonElement>) =
    fields
    |> Map.keys
    |> Seq.filter (fun k -> not (List.contains k allowed))
    |> Seq.map (fun k -> $"{where}: unknown key '{k}'")
    |> List.ofSeq

let private requireString (where: string) (name: string) (fields: Map<string, JsonElement>) : Read<string> =
    match fields.TryFind name with
    | Some v when v.ValueKind = JsonValueKind.String && not (String.IsNullOrWhiteSpace(v.GetString())) -> Ok(v.GetString())
    | _ -> Error [ $"{where}: '{name}' must be a non-empty string" ]

let private requireObject (where: string) (name: string) (fields: Map<string, JsonElement>) : Read<Map<string, JsonElement>> =
    match fields.TryFind name with
    | Some v when v.ValueKind = JsonValueKind.Object -> Ok(properties v)
    | _ -> Error [ $"{where}: '{name}' must be an object" ]

let private requireArray (where: string) (name: string) (fields: Map<string, JsonElement>) : Read<JsonElement list> =
    match fields.TryFind name with
    | Some v when v.ValueKind = JsonValueKind.Array -> Ok(v.EnumerateArray() |> List.ofSeq)
    | _ -> Error [ $"{where}: '{name}' must be an array" ]

let private check condition message = if condition then [] else [ message ]

let private problems (result: Read<'a>) =
    match result with
    | Ok _ -> []
    | Error p -> p

/// All values, or every problem from every failed read.
let private sequence (reads: Read<'a> list) : Read<'a list> =
    match reads |> List.collect problems with
    | [] -> Ok(reads |> List.choose Result.toOption)
    | found -> Error found

/// Combines independent reads; all problems are reported together.
let private all (reads: string list list) = List.concat reads

let private principalIsPerson (text: string) =
    match Fides.Principal.parse text with
    | Some _ -> Fides.PrincipalText.kind text = Some Fides.PrincipalKind.User
    | None -> false

let private readReader (where: string) (element: JsonElement) : Read<Reader> =
    if element.ValueKind <> JsonValueKind.Object then
        Error [ $"{where}: must be an object" ]
    else
        let fields = properties element
        let principal = requireString where "principal" fields
        let resources = requireArray where "resources" fields

        let kinds =
            resources
            |> Result.map (List.map (fun r -> if r.ValueKind = JsonValueKind.String then r.GetString() else ""))

        let kindProblems =
            match kinds with
            | Ok names ->
                [ yield! names |> List.filter (ResourceKind.parse >> Option.isNone) |> List.map (fun n -> $"{where}: unknown resource kind '{n}'")
                  yield! check (not names.IsEmpty) $"{where}: 'resources' must name at least one kind" ]
            | Error p -> p

        let principalProblems =
            match principal with
            | Ok text -> check (principalIsPerson text) $"{where}: principal must be a person, such as github:583231"
            | Error p -> p

        match all [ unknownKeys where [ "principal"; "resources" ] fields; principalProblems; kindProblems ], principal, kinds with
        | [], Ok p, Ok names ->
            Ok { Principal = p; Resources = names |> List.choose ResourceKind.parse |> Set.ofList }
        | found, _, _ -> Error found

let private readPublication (installationOwner: string) (index: int) (element: JsonElement) : Read<Publication> =
    let where = $"publications[{index}]"

    if element.ValueKind <> JsonValueKind.Object then
        Error [ $"{where}: must be an object" ]
    else
        let fields = properties element
        let id = requireString where "id" fields
        let repository = requireString where "repository" fields
        let gitRef = requireString where "ref" fields
        let configuration = requireString where "configuration" fields
        let readers =
            requireArray where "readers" fields
            |> Result.bind (List.mapi (fun i r -> readReader $"{where}.readers[{i}]" r) >> sequence)

        let ownerAndName =
            repository
            |> Result.bind (fun text ->
                match text.Split '/' with
                | [| owner; name |] when namePattern.IsMatch owner && namePattern.IsMatch name -> Ok(owner, name)
                | _ -> Error [ $"{where}: 'repository' must be owner/name" ])

        let normalizedConfiguration =
            configuration
            |> Result.bind (fun path ->
                match Paths.normalize path with
                | Ok p when p <> "" -> Ok p
                | _ -> Error [ $"{where}: 'configuration' must be a path inside the repository" ])

        let found =
            all
                [ unknownKeys where [ "id"; "repository"; "ref"; "configuration"; "readers" ] fields
                  id |> Result.bind (fun v -> if idPattern.IsMatch v then Ok v else Error [ $"{where}: 'id' must match {idPattern}" ]) |> problems
                  ownerAndName |> problems
                  (match ownerAndName with
                   | Ok(owner, _) -> check (String.Equals(owner, installationOwner, StringComparison.OrdinalIgnoreCase)) $"{where}: repository owner is not the installation owner"
                   | Error _ -> [])
                  gitRef |> Result.bind (fun v -> if refPattern.IsMatch v && not (v.Contains "..") then Ok v else Error [ $"{where}: 'ref' is not a valid ref" ]) |> problems
                  normalizedConfiguration |> problems
                  readers |> problems ]

        match found, id, ownerAndName, gitRef, normalizedConfiguration, readers with
        | [], Ok id, Ok(owner, name), Ok r, Ok c, Ok readers ->
            Ok
                { Id = id
                  Owner = owner
                  Repository = name
                  Ref = r
                  Configuration = c
                  Readers = readers }
        | found, _, _, _, _, _ -> Error found

let private readInstallation (fields: Map<string, JsonElement>) : Read<Installation> =
    let where = "githubApp"

    requireObject "" where fields
    |> Result.bind (fun app ->
        let appId = requireString where "appId" app
        let owner = requireString where "owner" app

        let installationId =
            match app.TryFind "installationId" with
            | Some v when v.ValueKind = JsonValueKind.Number ->
                match v.TryGetInt64() with
                | true, n when n > 0L -> Ok n
                | _ -> Error [ $"{where}: 'installationId' must be a positive integer" ]
            | _ -> Error [ $"{where}: 'installationId' must be a positive integer" ]

        match all [ unknownKeys where [ "appId"; "installationId"; "owner" ] app; problems appId; problems owner; problems installationId ], appId, owner, installationId with
        | [], Ok a, Ok o, Ok i -> Ok { AppId = a; InstallationId = i; Owner = o }
        | found, _, _, _ -> Error found)

/// Parses the policy file. Any problem refuses the whole policy.
let parse (json: string) : Result<Policy, string list> =
    try
        use document = JsonDocument.Parse(json, JsonDocumentOptions(MaxDepth = 16))

        if document.RootElement.ValueKind <> JsonValueKind.Object then
            Error [ "the policy must be a JSON object" ]
        else
            let fields = properties document.RootElement

            let version =
                match fields.TryFind "version" with
                | Some v when v.ValueKind = JsonValueKind.Number && v.GetInt32() = supportedVersion -> []
                | _ -> [ $"'version' must be {supportedVersion}" ]

            let installation = readInstallation fields

            let publications =
                match installation with
                | Ok i ->
                    requireArray "" "publications" fields
                    |> Result.map (List.mapi (readPublication i.Owner))
                | Error _ -> Ok []

            let publicationProblems =
                match publications with
                | Ok reads -> reads |> List.collect problems
                | Error p -> p

            let parsed =
                match publications with
                | Ok reads -> reads |> List.choose Result.toOption
                | Error _ -> []

            let duplicates =
                parsed
                |> List.countBy _.Id
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map (fun (id, _) -> $"publication id '{id}' appears more than once")

            match all [ unknownKeys "" [ "version"; "githubApp"; "publications" ] fields; version; problems installation; publicationProblems; duplicates ], installation with
            | [], Ok i ->
                Ok
                    { Installation = i
                      Publications = parsed |> List.map (fun p -> p.Id, p) |> Map.ofList }
            | found, _ -> Error found
    with
    | :? JsonException as ex -> Error [ $"the policy is not valid JSON ({ex.GetType().Name})" ]
