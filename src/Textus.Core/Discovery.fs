/// Runtime directory publishing (TXT-068 to TXT-073): a directory of ordinary
/// Markdown becomes a report with no configuration file, front matter or
/// manifest. Everything here is a pure function of the directory listing.
///
/// Exclusion is editorial, never authorization: a file that is left out of
/// the report is still readable by anyone who can read the repository.
module Textus.Core.Discovery

open System
open System.Text.RegularExpressions
open Textus.Core.Provider
open Textus.Core.ReportConfig

[<RequireQualifiedAccess>]
type Depth =
    /// Every Markdown file under the directory (default).
    | Recursive
    /// Only files directly in the directory.
    | TopLevel

type Exclusion = { Path: string; Reason: string }

type Discovered =
    { /// Report documents, in report order.
      Included: string list
      /// Markdown files left out, each with the reason shown to the reader.
      Excluded: Exclusion list }

let private segments (path: string) = path.Split('/') |> List.ofArray

let private extensionIs (extensions: string list) (path: string) =
    extensions |> List.exists (fun e -> path.EndsWith(e, StringComparison.OrdinalIgnoreCase))

let isMarkdown (path: string) = extensionIs [ ".md"; ".markdown" ] path

let private stem (name: string) =
    match name.LastIndexOf '.' with
    | -1 -> name
    | i -> name.Substring(0, i)

/// README and index files open their directory.
let private opens (name: string) =
    [ "readme"; "index" ] |> List.exists (fun o -> String.Equals(stem name, o, StringComparison.OrdinalIgnoreCase))

/// Directories that hold tooling, dependencies or build output, not prose.
let private toolingDirectories =
    set [ "node_modules"; "bin"; "obj"; "dist"; "build"; "target"; "vendor"; "site-dist"; "__pycache__" ]

/// Files written for contributors and agents rather than readers.
let private governanceFiles =
    set
        [ "agents.md"; "claude.md"; "gemini.md"; "copilot-instructions.md"; "contributing.md"; "code_of_conduct.md"
          "security.md"; "license.md"; "pull_request_template.md"; "issue_template.md"; "codeowners.md" ]

/// Why a Markdown file is not a report document, if it is not.
let exclusionOf (depth: Depth) (path: string) : string option =
    let parts = segments path
    let directories = parts |> List.take (parts.Length - 1)
    let name = List.last parts

    if parts |> List.exists (fun s -> s.StartsWith '.') then Some "hidden file or directory"
    elif directories |> List.exists (fun d -> toolingDirectories.Contains(d.ToLowerInvariant())) then Some "tooling, dependency or build directory"
    elif governanceFiles.Contains(name.ToLowerInvariant()) then Some "contributor or agent instructions, not report content"
    elif depth = Depth.TopLevel && not directories.IsEmpty then Some "in a subdirectory (this report includes the top level only)"
    else None

let private chunks (text: string) = Regex.Matches(text, @"\d+|\D+") |> Seq.map _.Value |> List.ofSeq

let private isNumber (chunk: string) = chunk.Length > 0 && Char.IsDigit chunk[0]

/// Natural order: digit runs compare as numbers ("2" before "10"), other
/// text without regard to case, and an exact ordinal comparison breaks any
/// remaining tie so the order is total and stable.
let naturalCompare (a: string) (b: string) : int =
    let rec go (x: string list) (y: string list) =
        match x, y with
        | [], [] -> 0
        | [], _ -> -1
        | _, [] -> 1
        | p :: ps, q :: qs ->
            let c =
                if isNumber p && isNumber q then
                    let p', q' = p.TrimStart('0'), q.TrimStart('0')
                    if p'.Length <> q'.Length then compare p'.Length q'.Length else String.CompareOrdinal(p', q')
                else
                    String.Compare(p, q, StringComparison.OrdinalIgnoreCase)

            if c <> 0 then c else go ps qs

    match go (chunks a) (chunks b) with
    | 0 -> String.CompareOrdinal(a, b)
    | c -> c

/// Report order of two paths: within a directory its README or index comes
/// first, then files and subdirectories together in natural order of name.
let comparePaths (a: string) (b: string) : int =
    let rec go (x: string list) (y: string list) =
        match x, y with
        | [], [] -> 0
        | [], _ -> -1
        | _, [] -> 1
        | [ p ], [ q ] when opens p <> opens q -> if opens p then -1 else 1
        | [ p ], _ :: _ :: _ when opens p -> -1
        | _ :: _ :: _, [ q ] when opens q -> 1
        | p :: ps, q :: qs ->
            match naturalCompare p q with
            | 0 -> go ps qs
            | c -> c

    go (segments a) (segments b)

/// Chooses and orders the report documents among the paths of a directory.
let discover (depth: Depth) (paths: string list) : Discovered =
    let markdown = paths |> List.filter isMarkdown |> List.distinct
    let decided = markdown |> List.map (fun p -> p, exclusionOf depth p)

    { Included = decided |> List.filter (snd >> Option.isNone) |> List.map fst |> List.sortWith comparePaths
      Excluded =
        decided
        |> List.choose (fun (p, reason) -> reason |> Option.map (fun r -> { Path = p; Reason = r }))
        |> List.sortWith (fun a b -> comparePaths a.Path b.Path) }

let private maxListedExclusions = 40

/// The report a directory listing describes: its configuration (or the
/// reason there is none) and the diagnostics a reader is shown.
let configure (source: GitHubSource) (title: string option) (brand: string) (depth: Depth) (listing: TreeListing) : Result<ReportConfig, Diagnostic list> * Diagnostic list =
    let discovered = discover depth (listing.Entries |> List.map _.Path)
    let place = if source.Root = "" then $"the root of {source.Owner}/{source.Repository}" else $"'{source.Root}' in {source.Owner}/{source.Repository}"

    let generatedTitle =
        match source.Root.Split('/') |> Array.filter ((<>) "") |> Array.tryLast with
        | Some directory -> directory
        | None -> source.Repository

    let truncated =
        if listing.Truncated then
            [ Diagnostic.warning "discovery-truncated" None "GitHub returned an incomplete listing of this directory, so some documents may be missing from the report." ]
        else
            []

    let excluded =
        (discovered.Excluded
         |> List.truncate maxListedExclusions
         |> List.map (fun e -> Diagnostic.info "discovery-excluded" (Some e.Path) $"'{e.Path}' is not part of the report: {e.Reason}."))
        @ (if discovered.Excluded.Length > maxListedExclusions then
               [ Diagnostic.info "discovery-excluded" None $"{discovered.Excluded.Length - maxListedExclusions} more Markdown files were left out for the same kinds of reason." ]
           else
               [])

    match discovered.Included with
    | [] ->
        let problem = Diagnostic.error "discovery-empty" None $"No Markdown documents were found in {place}."
        Error [ problem ], problem :: truncated @ excluded
    | included ->
        let note =
            $"Generated from {place}: {included.Length} Markdown document(s), found automatically and ordered by path. No report configuration file was used."
            + (if title.IsNone then " The title is the directory name." else "")

        let config = ReportConfig.directory source (title |> Option.defaultValue generatedTitle) note included brand
        Ok config, Diagnostic.info "discovery-generated" None note :: truncated @ excluded
