/// Stable, shareable hash routes (TXT-018, TXT-050). Hash routing works on
/// GitHub Pages without server rewrites; direct loads and reloads resolve the
/// same state. Routes carry navigable state only, never credentials.
///
///   #/                                         open a report (source selection)
///   #/select?repo=o/r&ref=main&path=dir        choose files from a repository
///   #/report?gh=o/r&ref=main&config=p.yaml&... a configured report
///   #/report?gh=o/r&ref=main&root=d&file=a.md&file=b.md&title=..&brand=..
///   #/report?gh=o/r&dir=docs/case&brand=..     every Markdown document of a directory
///                                              (dir=. is the repository root; ref
///                                              defaults to the default branch;
///                                              depth=top leaves subdirectories out)
///   #/private/<report-id>?...                  a protected report (server)
///
/// Report view parameters: view=cover|doc|combined|print|status|search,
/// doc=<id>, at=<anchor>, print=all|doc|selected, pick=<id> (repeatable),
/// q=<search query>.
module Textus.App.Route

open System

[<RequireQualifiedAccess>]
type Source =
    | GitHubConfig of owner: string * repository: string * gitRef: string * configPath: string
    | GitHubSelection of owner: string * repository: string * gitRef: string * root: string * files: string list * title: string * brand: string
    /// A directory of Markdown published as it is, with no configuration
    /// file (TXT-068). `title` overrides the generated one.
    | GitHubDirectory of owner: string * repository: string * gitRef: string * root: string * brand: string * title: string option * recursive: bool
    | Protected of reportId: string

/// The reference that names a repository's default branch, whatever it is called.
let defaultRef = "HEAD"

[<RequireQualifiedAccess>]
type PrintScope =
    | All
    | Document of string
    | Selected of string list

[<RequireQualifiedAccess>]
type View =
    | Cover
    | Document of id: string * anchor: string option
    | Combined of anchor: string option
    | Print of PrintScope
    | Status
    /// Full-text search of the report; the query is part of the address.
    | Search of query: string

[<RequireQualifiedAccess>]
type Route =
    | Home
    | Select of owner: string * repository: string * gitRef: string option * path: string option
    | Report of Source * View
    /// A hash that is not a route: an in-page anchor such as a skip link.
    | Anchor of string
    | Unknown of string

let private decode (s: string) =
    try
        Uri.UnescapeDataString(s.Replace("+", " "))
    with _ ->
        s

let private encode (s: string) = Uri.EscapeDataString s

let parseQuery (query: string) =
    query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
    |> Array.map (fun pair ->
        match pair.IndexOf '=' with
        | -1 -> decode pair, ""
        | i -> decode (pair.Substring(0, i)), decode (pair.Substring(i + 1)))
    |> List.ofArray

let private one name (q: (string * string) list) =
    q |> List.tryFind (fst >> (=) name) |> Option.map snd |> Option.filter ((<>) "")

let private many name (q: (string * string) list) =
    q |> List.filter (fst >> (=) name) |> List.map snd |> List.filter ((<>) "")

let private repoOf (value: string) =
    match value.Split('/') with
    | [| owner; repository |] when Textus.Core.Provider.GitHub.validName owner && Textus.Core.Provider.GitHub.validName repository -> Some(owner, repository)
    | _ -> None

let private viewOf (q: (string * string) list) =
    match one "view" q with
    | Some "doc" ->
        match one "doc" q with
        | Some id -> View.Document(id, one "at" q)
        | None -> View.Cover
    | Some "combined" -> View.Combined(one "at" q)
    | Some "print" ->
        match one "print" q with
        | Some "doc" -> one "doc" q |> Option.map PrintScope.Document |> Option.defaultValue PrintScope.All
        | Some "selected" -> PrintScope.Selected(many "pick" q)
        | _ -> PrintScope.All
        |> View.Print
    | Some "status" -> View.Status
    | Some "search" -> View.Search(one "q" q |> Option.defaultValue "")
    | _ -> View.Cover

/// Parses BrowserLocation.hash (leading '#' included, or empty).
let parse (hash: string) : Route =
    let h = if isNull hash then "" else hash.TrimStart('#')

    if h = "" || h = "/" then
        Route.Home
    elif not (h.StartsWith '/') then
        Route.Anchor(decode h)
    else
        let path, query =
            match h.IndexOf '?' with
            | -1 -> h, ""
            | i -> h.Substring(0, i), h.Substring(i + 1)

        let q = parseQuery query

        match path.TrimEnd('/').Split('/', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray with
        | [ "select" ] ->
            match one "repo" q |> Option.bind repoOf with
            | Some (owner, repository) -> Route.Select(owner, repository, one "ref" q, one "path" q)
            | None -> Route.Home
        | [ "report" ] ->
            match one "gh" q |> Option.bind repoOf with
            | None -> Route.Unknown h
            | Some (owner, repository) ->
                let gitRef = one "ref" q |> Option.defaultValue "main"

                // `index` names a Markdown index of the report (TXT-132); it
                // takes the configuration's place in the address.
                match one "config" q |> Option.orElse (one "index" q), many "file" q, one "dir" q with
                | Some config, _, _ -> Route.Report(Source.GitHubConfig(owner, repository, gitRef, config), viewOf q)
                | None, [], Some directory ->
                    let root = if directory = "." then "" else directory.Trim('/')
                    let source = Source.GitHubDirectory(owner, repository, one "ref" q |> Option.defaultValue defaultRef, root, one "brand" q |> Option.defaultValue "textus", one "title" q, one "depth" q <> Some "top")
                    Route.Report(source, viewOf q)
                | None, (_ :: _ as files), _ ->
                    let title = one "title" q |> Option.defaultValue $"{repository} documents"
                    let brand = one "brand" q |> Option.defaultValue "textus"
                    Route.Report(Source.GitHubSelection(owner, repository, gitRef, one "root" q |> Option.defaultValue "", files, title, brand), viewOf q)
                | None, [], None -> Route.Select(owner, repository, Some gitRef, None)
        | [ "private"; id ] when Text.RegularExpressions.Regex.IsMatch(id, "^[a-z0-9][a-z0-9-]{0,63}$") -> Route.Report(Source.Protected id, viewOf q)
        | _ -> Route.Unknown h

let private queryString (pairs: (string * string) list) =
    match pairs with
    | [] -> ""
    | _ -> "?" + (pairs |> List.map (fun (k, v) -> $"{encode k}={encode v}") |> String.concat "&")

let private viewParams =
    function
    | View.Cover -> []
    | View.Document (id, anchor) -> [ "view", "doc"; "doc", id ] @ (anchor |> Option.map (fun a -> "at", a) |> Option.toList)
    | View.Combined anchor -> [ "view", "combined" ] @ (anchor |> Option.map (fun a -> "at", a) |> Option.toList)
    | View.Print PrintScope.All -> [ "view", "print"; "print", "all" ]
    | View.Print (PrintScope.Document id) -> [ "view", "print"; "print", "doc"; "doc", id ]
    | View.Print (PrintScope.Selected ids) -> [ "view", "print"; "print", "selected" ] @ (ids |> List.map (fun i -> "pick", i))
    | View.Status -> [ "view", "status" ]
    | View.Search query -> [ "view", "search" ] @ (if query = "" then [] else [ "q", query ])

let sourceParams =
    function
    | Source.GitHubConfig (owner, repository, gitRef, config) -> [ "gh", $"{owner}/{repository}"; "ref", gitRef; "config", config ]
    | Source.GitHubSelection (owner, repository, gitRef, root, files, title, brand) ->
        [ "gh", $"{owner}/{repository}"; "ref", gitRef ]
        @ (if root = "" then [] else [ "root", root ])
        @ (files |> List.map (fun f -> "file", f))
        @ [ "title", title; "brand", brand ]
    | Source.GitHubDirectory (owner, repository, gitRef, root, brand, title, recursive) ->
        [ "gh", $"{owner}/{repository}" ]
        @ (if gitRef = defaultRef then [] else [ "ref", gitRef ])
        @ [ "dir", (if root = "" then "." else root); "brand", brand ]
        @ (title |> Option.map (fun t -> "title", t) |> Option.toList)
        @ (if recursive then [] else [ "depth", "top" ])
    | Source.Protected _ -> []

/// Canonical hash for a route (leading '#').
let toHash (route: Route) =
    match route with
    | Route.Home -> "#/"
    | Route.Select (owner, repository, gitRef, path) ->
        "#/select"
        + queryString ([ "repo", $"{owner}/{repository}" ] @ (gitRef |> Option.map (fun r -> "ref", r) |> Option.toList) @ (path |> Option.map (fun p -> "path", p) |> Option.toList))
    | Route.Report (Source.Protected id, view) -> $"#/private/{encode id}" + queryString (viewParams view)
    | Route.Report (source, view) -> "#/report" + queryString (sourceParams source @ viewParams view)
    | Route.Anchor a -> "#" + encode a
    | Route.Unknown h -> "#" + h

let report source view = toHash (Route.Report(source, view))
