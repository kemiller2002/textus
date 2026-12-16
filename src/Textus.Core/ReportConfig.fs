/// The versioned report configuration contract (textus.report.yaml, version 1).
/// Configuration is data: it selects and orders documents and chooses a
/// trusted brand by identifier. It can never grant access, supply CSS or
/// script, or carry credentials.
module Textus.Core.ReportConfig

open System
open System.Text.RegularExpressions

[<RequireQualifiedAccess>]
type Visibility =
    | Public
    | Private

[<RequireQualifiedAccess>]
type RevisionPolicy =
    /// Resolve the moving ref on load and on refresh.
    | Living
    /// The ref is a full commit SHA; the publication never moves.
    | Immutable

[<RequireQualifiedAccess>]
type ViewKind =
    | Individual
    | Combined

[<RequireQualifiedAccess>]
type IncompletePolicy =
    /// Formal print/snapshot is blocked while required content is missing.
    | Block
    /// Incomplete output may be produced, clearly labelled, after explicit acceptance.
    | AllowLabelled

[<RequireQualifiedAccess>]
type Numbering =
    /// Source-authored numbering only (default).
    | Source
    /// Add generated section numbers, visibly distinguished from the source.
    | Generated

type GitHubSource =
    { Owner: string
      Repository: string
      Ref: string
      /// Document and asset paths are relative to this directory ("" = repository root).
      Root: string }

[<RequireQualifiedAccess>]
type SourceConfig =
    | GitHub of GitHubSource
    /// Markdown supplied directly to Textus Core (no provider).
    | Supplied

type DocumentEntry =
    { Id: string
      /// Path relative to the source root.
      Path: string
      Title: string option
      Include: bool
      Required: bool }

type AssetEntry =
    { Path: string
      Title: string option
      Required: bool }

type Presentation =
    { DefaultView: ViewKind
      CombinedView: bool
      TableOfContents: bool
      SourceReferences: bool
      Numbering: Numbering }

type Refresh =
    { Policy: RevisionPolicy
      CacheDurationSeconds: int }

type Print =
    { Enabled: bool
      CoverPage: bool
      TableOfContents: bool
      /// Whether print names where the report came from: the source file
      /// under each document, the source revision on the cover, and the
      /// source register at the end. Off unless the project file asks for it
      /// (TXT-128); the printed report is then the report alone.
      PreserveSourceReferences: bool
      Incomplete: IncompletePolicy
      PageSize: string
      /// A line printed at the foot of every page after the cover, for
      /// example the client's name or a confidentiality notice (TXT-129).
      /// Plain text.
      Footer: string option
      /// Whether that line is also printed on the cover. Off unless the
      /// project file asks for it (TXT-130).
      FooterOnCover: bool
      /// Text columns for narrative pages in print (1 or 2); a page's own `columns` wins.
      Columns: int }

type ReportConfig =
    { Version: int
      Id: string
      Title: string
      Subtitle: string option
      Description: string option
      Author: string option
      Organization: string option
      Date: string option
      Brand: string
      /// A styling file of the report's own (TXT-127): a path to a file of
      /// CSS custom-property definitions, relative to the source root. It is
      /// read from the report's repository and validated like any theme.
      Theme: string option
      /// The report's own logo for the printed cover (TXT-129): a path to a
      /// raster image, relative to the source root, in the report's repository.
      Logo: string option
      /// A Markdown index that decides the report's documents and their
      /// order (TXT-132): a path relative to the source root. When given,
      /// it takes the place of the `documents` list.
      Index: string option
      Visibility: Visibility
      Source: SourceConfig
      Documents: DocumentEntry list
      Assets: AssetEntry list
      /// Directories (relative to the source root) whose images and
      /// attachments belong to the report. A protected deployment serves an
      /// asset only when it is listed in `Assets` or lies under one of these.
      AssetRoots: string list
      Presentation: Presentation
      Refresh: Refresh
      Print: Print }

let supportedVersion = 1

let isCommitSha (value: string) =
    not (isNull value) && Regex.IsMatch(value, "^[0-9a-f]{40}$")

let private idPattern = Regex("^[a-z0-9][a-z0-9-]{0,63}$")

/// A stable occurrence id derived from a path: file name without extension,
/// lower-cased, non-alphanumerics to hyphens.
let deriveId (path: string) =
    let name = Paths.fileNameOf path
    let stem = match name.LastIndexOf '.' with -1 -> name | i -> name.Substring(0, i)
    let s = Regex.Replace(stem.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-')
    if s = "" then "document" else (if s.Length > 64 then s.Substring(0, 64) else s)

/// A path-qualified occurrence id: every directory and the file name without
/// its extension ("evidence/notes.md" -> "evidence-notes"). Used when two
/// documents share a file name, so that neither id depends on list order.
let derivePathId (path: string) =
    let stem =
        match path.LastIndexOf '.' with
        | i when i > path.LastIndexOf '/' + 1 -> path.Substring(0, i)
        | _ -> path

    let s = Regex.Replace(stem.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-')
    // Keep the end of a long path: it holds the file name.
    let s = if s.Length > 64 then s.Substring(s.Length - 64).TrimStart('-') else s
    if s = "" then "document" else s

let defaultPresentation =
    { DefaultView = ViewKind.Individual
      CombinedView = true
      TableOfContents = true
      SourceReferences = true
      Numbering = Numbering.Source }

let defaultPrint =
    { Enabled = true
      CoverPage = true
      TableOfContents = true
      PreserveSourceReferences = false
      Incomplete = IncompletePolicy.Block
      PageSize = "Letter"
      Footer = None
      FooterOnCover = false
      Columns = 1 }

let defaultRefreshSeconds = 300

// ---------------------------------------------------------------------------
// Reading. Each reader returns its value and the diagnostics it produced.

type private Reader<'a> = YamlValue -> 'a * Diagnostic list

let private configPath = Some "textus.report.yaml"
let private err code message = Diagnostic.error code configPath message
let private warn code message = Diagnostic.warning code configPath message

let private unknownKeys (section: string) (allowed: string list) (fields: (string * YamlValue) list) =
    fields
    |> List.map fst
    |> List.filter (fun k -> not (List.contains k allowed))
    |> List.map (fun k -> warn "config-unknown-key" $"Unknown setting '{section}{k}' is ignored.")

let private mappingOf section value =
    match value with
    | YamlValue.Mapping fields -> fields, []
    | YamlValue.Null -> [], []
    | _ -> [], [ err "config-shape" $"'{section}' must be a mapping." ]

let private text name fields = Yaml.field name fields |> Option.bind Yaml.scalar |> Option.map (fun s -> s.Trim()) |> Option.filter ((<>) "")

let private flag name fallback fields =
    match Yaml.field name fields with
    | None
    | Some YamlValue.Null -> fallback, []
    | Some (YamlValue.Scalar s) ->
        match s.Trim().ToLowerInvariant() with
        | "true" | "yes" | "on" -> true, []
        | "false" | "no" | "off" -> false, []
        | _ -> fallback, [ err "config-boolean" $"'{name}' must be true or false." ]
    | Some _ -> fallback, [ err "config-boolean" $"'{name}' must be true or false." ]

let private integer name fallback fields =
    match text name fields with
    | None -> fallback, []
    | Some s ->
        match Int32.TryParse s with
        | true, n -> n, []
        | _ -> fallback, [ err "config-integer" $"'{name}' must be a whole number." ]

let private choice name (options: (string * 'a) list) fallback fields =
    match text name fields with
    | None -> fallback, []
    | Some s ->
        match options |> List.tryFind (fst >> (=) (s.ToLowerInvariant())) with
        | Some (_, v) -> v, []
        | None ->
            let names = options |> List.map fst |> String.concat ", "
            fallback, [ err "config-choice" $"'{name}' must be one of: {names}." ]

let private validRelativePath (field: string) (path: string) =
    match Paths.normalize path with
    | Error reason -> None, [ err "config-path" $"{field} '{path}': {reason}." ]
    | Ok "" -> None, [ err "config-path" $"{field} is empty." ]
    | Ok normalized -> Some normalized, []

let private readSource (fields: (string * YamlValue) list) =
    let unknown = unknownKeys "source." [ "provider"; "owner"; "repository"; "ref"; "root" ] fields
    let segment = Regex("^[A-Za-z0-9_.-]{1,100}$")

    match text "provider" fields |> Option.map _.ToLowerInvariant() with
    | Some "supplied" -> SourceConfig.Supplied, unknown
    | Some "github"
    | None ->
        let owner = text "owner" fields |> Option.defaultValue ""
        let repository = text "repository" fields |> Option.defaultValue ""
        let gitRef = text "ref" fields |> Option.defaultValue "main"

        let root, rootDiags =
            match text "root" fields with
            | None -> "", []
            | Some r ->
                match Paths.normalize r with
                | Ok n -> n, []
                | Error reason -> "", [ err "config-path" $"source.root: {reason}." ]

        let diags =
            [ if not (segment.IsMatch owner) then err "config-source" "source.owner is required and must be a GitHub owner name."
              if not (segment.IsMatch repository) then err "config-source" "source.repository is required and must be a repository name."
              if gitRef.Contains ".." || gitRef.StartsWith '/' || gitRef.Length > 200 then err "config-source" "source.ref is not a valid Git reference." ]

        SourceConfig.GitHub
            { Owner = owner
              Repository = repository
              Ref = gitRef
              Root = root },
        unknown @ rootDiags @ diags
    | Some other -> SourceConfig.Supplied, [ err "config-source" $"Unsupported source provider '{other}'." ]

let private readDocument index (value: YamlValue) =
    match value with
    | YamlValue.Scalar path ->
        let normalized, diags = validRelativePath $"documents[{index}]" path
        normalized |> Option.map (fun p -> { Id = deriveId p; Path = p; Title = None; Include = true; Required = true }, false), diags
    | YamlValue.Mapping fields ->
        let unknown = unknownKeys $"documents[{index}]." [ "path"; "title"; "id"; "include"; "exclude"; "required" ] fields

        match text "path" fields with
        | None -> None, unknown @ [ err "config-document" $"documents[{index}] has no path." ]
        | Some path ->
            let normalized, pathDiags = validRelativePath $"documents[{index}].path" path
            let includeFlag, d1 = flag "include" true fields
            let excludeFlag, d2 = flag "exclude" false fields
            let required, d3 = flag "required" true fields

            let id, idDiags =
                match text "id" fields with
                | Some id when idPattern.IsMatch id -> id, []
                | Some id -> deriveId id, [ warn "config-id" $"documents[{index}].id '{id}' is not a valid identifier; '{deriveId id}' is used." ]
                | None -> deriveId path, []

            normalized
            |> Option.map (fun p ->
                { Id = id
                  Path = p
                  Title = text "title" fields
                  Include = includeFlag && not excludeFlag
                  Required = required },
                (text "id" fields).IsSome),
            unknown @ pathDiags @ d1 @ d2 @ d3 @ idDiags
    | _ -> None, [ err "config-document" $"documents[{index}] must be a path or a mapping." ]

/// Ensures occurrence ids are unique. A repeated path without its own id is
/// an accidental duplicate chapter and is reported; repeated ids get suffixes.
let private uniqueOccurrences (entries: DocumentEntry list) =
    let folder (seen: Map<string, int>, acc, diags) (entry: DocumentEntry) =
        match Map.tryFind entry.Id seen with
        | None -> seen.Add(entry.Id, 1), entry :: acc, diags
        | Some n ->
            let id = $"{entry.Id}-{n + 1}"
            let duplicatePath = acc |> List.exists (fun (e: DocumentEntry) -> e.Path = entry.Path)

            let diag =
                if duplicatePath then
                    err "config-duplicate-document" $"'{entry.Path}' is listed more than once. Give each repeat an explicit unique id to include it intentionally."
                else
                    warn "config-duplicate-id" $"Document id '{entry.Id}' is used more than once; this occurrence is '{id}'."

            seen.Add(entry.Id, n + 1), { entry with Id = id } :: acc, diag :: diags

    let _, acc, diags = entries |> List.fold folder (Map.empty, [], [])
    List.rev acc, List.rev diags

/// Documents in different directories that share a file name would derive
/// the same id, and a positional suffix would change when the list is
/// reordered. Such documents get path-qualified ids instead. Entries with an
/// explicit id (the flag) are never changed.
let private qualifyDerived (entries: (DocumentEntry * bool) list) =
    let colliding =
        entries
        |> List.filter (snd >> not)
        |> List.map fst
        |> List.distinctBy _.Path
        |> List.countBy _.Id
        |> List.filter (fun (_, count) -> count > 1)
        |> List.map fst
        |> Set.ofList

    entries
    |> List.map (fun (entry, explicitId) -> if not explicitId && colliding.Contains entry.Id then { entry with Id = derivePathId entry.Path } else entry)

let private readDocuments value =
    match value with
    | Some (YamlValue.Sequence items) ->
        let results = items |> List.mapi readDocument
        let entries = results |> List.choose fst |> qualifyDerived
        let unique, dupDiags = uniqueOccurrences entries
        unique, (results |> List.collect snd) @ dupDiags
    | None
    | Some YamlValue.Null -> [], [ err "config-documents" "documents must list at least one Markdown file." ]
    | Some _ -> [], [ err "config-documents" "documents must be a list." ]

let private readAssets value =
    match value with
    | Some (YamlValue.Sequence items) ->
        items
        |> List.mapi (fun i item ->
            match item with
            | YamlValue.Scalar path ->
                let n, d = validRelativePath $"assets[{i}]" path
                n |> Option.map (fun p -> { Path = p; Title = None; Required = true }), d
            | YamlValue.Mapping fields ->
                let unknown = unknownKeys $"assets[{i}]." [ "path"; "title"; "required" ] fields

                match text "path" fields with
                | None -> None, unknown @ [ err "config-asset" $"assets[{i}] has no path." ]
                | Some path ->
                    let n, d = validRelativePath $"assets[{i}].path" path
                    let required, d2 = flag "required" true fields
                    n |> Option.map (fun p -> { Path = p; Title = text "title" fields; Required = required }), unknown @ d @ d2
            | _ -> None, [ err "config-asset" $"assets[{i}] must be a path or a mapping." ])
        |> fun results -> results |> List.choose fst, results |> List.collect snd
    | None
    | Some YamlValue.Null -> [], []
    | Some _ -> [], [ err "config-assets" "assets must be a list." ]

let private readAssetRoots value =
    match value with
    | Some (YamlValue.Sequence items) ->
        items
        |> List.mapi (fun i item ->
            match item with
            | YamlValue.Scalar path -> validRelativePath $"assetRoots[{i}]" path
            | _ -> None, [ err "config-asset-root" $"assetRoots[{i}] must be a directory path." ])
        |> fun results -> results |> List.choose fst |> List.distinct, results |> List.collect snd
    | None
    | Some YamlValue.Null -> [], []
    | Some _ -> [], [ err "config-asset-root" "assetRoots must be a list of directory paths." ]

let private section name (root: (string * YamlValue) list) =
    Yaml.field name root |> Option.map (mappingOf name) |> Option.defaultValue ([], [])

// A report's own logo (TXT-129): a relative path to a raster image. No
// leading slash, scheme, query, fragment or backslash, so it can only name a file in the
// report's repository. SVG is not accepted, as for images in documents.
let private logoPattern = Regex(@"^[^:\\?#\s/][^:\\?#]{0,254}\.(?i:png|jpe?g|gif|webp|avif)$")

let maxFooterLength = 200

// A report's own styling file: a relative path to a .css file. No leading
// slash (so nothing that reads as a host or a root), no scheme,
// query, fragment or backslash, so it can only ever name a file in the
// report's repository.
let private indexPattern = Regex(@"^[^:\\?#\s/][^:\\?#]{0,254}\.(?i:md|markdown)$")
let private themePattern = Regex(@"^[^:\\?#\s/][^:\\?#]{0,254}\.css$")

// A trusted brand identifier, optionally followed by '@' and the key of an
// approved runtime theme (see Theme.fs).
let private brandPattern = Regex("^[a-z0-9][a-z0-9-]{0,63}(@[a-z0-9][a-z0-9-]{0,62})?$")

/// Reads a parsed configuration tree. Returns the configuration when it is
/// usable, with every diagnostic. Errors make the configuration unusable.
let ofYaml (value: YamlValue) : Result<ReportConfig, Diagnostic list> * Diagnostic list =
    match value with
    | YamlValue.Mapping root ->
        let topUnknown = unknownKeys "" [ "version"; "report"; "source"; "documents"; "index"; "assets"; "assetRoots"; "presentation"; "refresh"; "print" ] root
        let version, vDiags = integer "version" 0 root

        let versionDiags =
            if version = supportedVersion then []
            elif version = 0 then [ err "config-version" "version is required (supported: 1)." ]
            else [ err "config-version" $"Configuration version {version} is not supported (supported: 1)." ]

        let report, rDiags = section "report" root
        let reportUnknown = unknownKeys "report." [ "id"; "title"; "subtitle"; "description"; "author"; "organization"; "date"; "brand"; "theme"; "logo"; "visibility" ] report
        let source, sDiags = section "source" root
        let sourceConfig, sourceDiags = readSource source
        let index, indexDiags =
            match text "index" root with
            | None -> None, []
            | Some path when indexPattern.IsMatch path -> Some path, []
            | Some path -> None, [ warn "config-index" $"index '{path}' is not used: it must be the path of a Markdown file in the report's repository, relative to the report directory." ]

        // With an index, the index lists the documents: `documents` is not needed.
        let documents, dDiags =
            match index, Yaml.field "documents" root with
            | Some _, (None | Some YamlValue.Null) -> [], []
            | _, listed -> readDocuments listed

        let assets, aDiags = readAssets (Yaml.field "assets" root)
        let assetRoots, arDiags = readAssetRoots (Yaml.field "assetRoots" root)
        let presentation, pDiags = section "presentation" root
        let presentationUnknown = unknownKeys "presentation." [ "defaultView"; "combinedView"; "tableOfContents"; "sourceReferences"; "numbering" ] presentation
        let defaultView, dv = choice "defaultView" [ "individual", ViewKind.Individual; "combined", ViewKind.Combined ] ViewKind.Individual presentation
        let combined, cv = flag "combinedView" true presentation
        let toc, tv = flag "tableOfContents" true presentation
        let sourceRefs, sv = flag "sourceReferences" true presentation
        let numbering, nv = choice "numbering" [ "source", Numbering.Source; "generated", Numbering.Generated ] Numbering.Source presentation
        let refresh, fDiags = section "refresh" root
        let refreshUnknown = unknownKeys "refresh." [ "mode"; "policy"; "cacheDurationSeconds" ] refresh
        let cacheSeconds, cs = integer "cacheDurationSeconds" defaultRefreshSeconds refresh

        let sourceRef =
            match sourceConfig with
            | SourceConfig.GitHub g -> Some g.Ref
            | SourceConfig.Supplied -> None

        let policy, pv =
            match text "policy" refresh with
            | Some "immutable" when sourceRef |> Option.exists (isCommitSha >> not) ->
                RevisionPolicy.Immutable, [ err "config-revision" "An immutable report must pin source.ref to a full 40-character commit SHA." ]
            | Some "immutable" -> RevisionPolicy.Immutable, []
            | Some "living" -> RevisionPolicy.Living, []
            | Some other -> RevisionPolicy.Living, [ err "config-choice" $"refresh.policy '{other}' must be living or immutable." ]
            | None -> (if sourceRef |> Option.exists isCommitSha then RevisionPolicy.Immutable else RevisionPolicy.Living), []

        let modeDiags =
            match text "mode" refresh with
            | None
            | Some "on-demand" -> []
            | Some other -> [ warn "config-choice" $"refresh.mode '{other}' is not supported; on-demand refresh is used." ]

        let print, prDiags = section "print" root
        let printUnknown = unknownKeys "print." [ "enabled"; "coverPage"; "tableOfContents"; "preserveSourceReferences"; "incomplete"; "pageSize"; "footer"; "footerOnCover"; "columns" ] print
        let pEnabled, p1 = flag "enabled" true print
        let pCover, p2 = flag "coverPage" true print
        let pToc, p3 = flag "tableOfContents" true print
        let pRefs, p4 = flag "preserveSourceReferences" false print
        let pIncomplete, p5 = choice "incomplete" [ "block", IncompletePolicy.Block; "allow-labelled", IncompletePolicy.AllowLabelled; "allow-labeled", IncompletePolicy.AllowLabelled ] IncompletePolicy.Block print
        let pSize, p6 = choice "pageSize" [ "letter", "Letter"; "a4", "A4"; "legal", "Legal" ] "Letter" print

        let pFooter, p7 =
            match text "footer" print with
            | Some line when line.Length > maxFooterLength -> None, [ warn "config-print-footer" $"print.footer is not used: it is longer than {maxFooterLength} characters." ]
            | line -> line, []

        let pFooterOnCover, p8 = flag "footerOnCover" false print
        let pColumns, p9 = choice "columns" [ "1", 1; "2", 2 ] 1 print

        let logo, logoDiags =
            match text "logo" report with
            | None -> None, []
            | Some path when logoPattern.IsMatch path -> Some path, []
            | Some path -> None, [ warn "config-logo" $"report.logo '{path}' is not used: it must be the path of a PNG, JPEG, GIF, WebP or AVIF image in the report's repository, relative to the report directory." ]

        let title = text "title" report

        let id, idDiags =
            match text "id" report with
            | Some id when idPattern.IsMatch id -> id, []
            | Some id -> deriveId id, [ warn "config-id" $"report.id '{id}' is not a valid identifier; '{deriveId id}' is used." ]
            | None -> (title |> Option.map deriveId |> Option.defaultValue "report"), []

        let brand, brandDiags =
            match text "brand" report with
            | None -> "textus", []
            | Some b when brandPattern.IsMatch b -> b, []
            | Some b -> "textus", [ err "config-brand" $"report.brand '{b}' is not a valid brand identifier." ]

        let theme, themeDiags =
            match text "theme" report with
            | None -> None, []
            | Some t when themePattern.IsMatch t -> Some t, []
            | Some t -> None, [ warn "config-theme" $"report.theme '{t}' is not used: it must be the path of a .css file in the report's repository, relative to the report directory." ]

        let visibility, visDiags = choice "visibility" [ "public", Visibility.Public; "private", Visibility.Private ] Visibility.Private report

        let titleDiags =
            match title with
            | Some _ -> []
            | None -> [ err "config-title" "report.title is required." ]

        let diagnostics =
            topUnknown @ vDiags @ versionDiags @ rDiags @ reportUnknown @ sDiags @ sourceDiags @ indexDiags @ dDiags @ aDiags @ arDiags
            @ pDiags @ presentationUnknown @ dv @ cv @ tv @ sv @ nv @ fDiags @ refreshUnknown @ cs @ pv @ modeDiags
            @ prDiags @ printUnknown @ p1 @ p2 @ p3 @ p4 @ p5 @ p6 @ p7 @ p8 @ p9 @ logoDiags @ idDiags @ brandDiags @ themeDiags @ visDiags @ titleDiags

        let errors = diagnostics |> List.filter (fun d -> d.Severity = Severity.Error)

        let config =
            { Version = version
              Id = id
              Title = title |> Option.defaultValue ""
              Subtitle = text "subtitle" report
              Description = text "description" report
              Author = text "author" report
              Organization = text "organization" report
              Date = text "date" report
              Brand = brand
              Theme = theme
              Logo = logo
              Index = index
              Visibility = visibility
              Source = sourceConfig
              Documents = documents
              Assets = assets
              AssetRoots = assetRoots
              Presentation =
                { DefaultView = defaultView
                  CombinedView = combined
                  TableOfContents = toc
                  SourceReferences = sourceRefs
                  Numbering = numbering }
              Refresh = { Policy = policy; CacheDurationSeconds = max 0 cacheSeconds }
              Print =
                { Enabled = pEnabled
                  CoverPage = pCover
                  TableOfContents = pToc
                  PreserveSourceReferences = pRefs
                  Incomplete = pIncomplete
                  PageSize = pSize
                  Footer = pFooter
                  FooterOnCover = pFooterOnCover
                  Columns = pColumns } }

        (if errors.IsEmpty then Ok config else Error errors), diagnostics
    | _ ->
        let d = err "config-shape" "The report configuration must be a YAML mapping."
        Error [ d ], [ d ]

let parse (text: string) =
    match Yaml.parse text with
    | Ok value -> ofYaml value
    | Error message ->
        let d = err "config-yaml" message
        Error [ d ], [ d ]

/// Builds an ad hoc configuration for documents chosen interactively from a
/// repository (no configuration file). Order is the selection order.
let adhoc (source: GitHubSource) (title: string) (paths: string list) (brand: string) =
    let entries =
        paths
        |> List.choose (fun p -> Paths.normalize p |> Result.toOption)
        |> List.filter ((<>) "")
        |> List.map (fun p -> { Id = deriveId p; Path = p; Title = None; Include = true; Required = true }, false)
        |> qualifyDerived
        |> uniqueOccurrences
        |> fst

    { Version = supportedVersion
      Id = deriveId title
      Title = title
      Subtitle = None
      Description = None
      Author = None
      Organization = None
      Date = None
      Brand = brand
      Theme = None
      Logo = None
      Index = None
      Visibility = Visibility.Public
      Source = SourceConfig.GitHub source
      Documents = entries
      Assets = []
      AssetRoots = []
      Presentation = defaultPresentation
      Refresh =
        { Policy = (if isCommitSha source.Ref then RevisionPolicy.Immutable else RevisionPolicy.Living)
          CacheDurationSeconds = defaultRefreshSeconds }
      Print = defaultPrint }

/// A YAML double-quoted scalar: every value is quoted, so no title, path or
/// date is ever reinterpreted as a number, boolean or mapping.
let private quoted (value: string) =
    let escape (c: char) =
        match c with
        | '\\' -> "\\\\"
        | '"' -> "\\\""
        | '\n' -> "\\n"
        | '\r' -> "\\r"
        | '\t' -> "\\t"
        | c when c < ' ' -> $"\\x{int c:X2}"
        | c -> string c

    "\"" + String.collect escape value + "\""

/// Writes a configuration as the YAML document `parse` reads back to the
/// same value. This is how a report assembled interactively is kept: the
/// text is committed beside the documents (or stored anywhere else) and
/// opened again by path. It never contains credentials; there is no field
/// that could hold one.
let toYaml (config: ReportConfig) : string =
    let optional key (value: string option) = value |> Option.map (fun v -> $"  {key}: {quoted v}") |> Option.toList
    let flag (value: bool) = if value then "true" else "false"

    let source =
        match config.Source with
        | SourceConfig.GitHub g ->
            [ "source:"
              "  provider: github"
              $"  owner: {quoted g.Owner}"
              $"  repository: {quoted g.Repository}"
              $"  ref: {quoted g.Ref}" ]
            @ (if g.Root = "" then [] else [ $"  root: {quoted g.Root}" ])
        | SourceConfig.Supplied -> [ "source:"; "  provider: supplied" ]

    let document (d: DocumentEntry) =
        [ $"  - path: {quoted d.Path}"; $"    id: {quoted d.Id}" ]
        @ (d.Title |> Option.map (fun t -> $"    title: {quoted t}") |> Option.toList)
        @ (if d.Include then [] else [ "    include: false" ])
        @ (if d.Required then [] else [ "    required: false" ])

    let asset (a: AssetEntry) =
        [ $"  - path: {quoted a.Path}" ]
        @ (a.Title |> Option.map (fun t -> $"    title: {quoted t}") |> Option.toList)
        @ (if a.Required then [] else [ "    required: false" ])

    let block key (lines: string list) = if lines.IsEmpty then [] else key :: lines

    [ [ $"version: {config.Version}"; "report:"; $"  id: {quoted config.Id}"; $"  title: {quoted config.Title}" ]
      optional "subtitle" config.Subtitle
      optional "description" config.Description
      optional "author" config.Author
      optional "organization" config.Organization
      optional "date" config.Date
      [ $"  brand: {quoted config.Brand}" ]
      optional "theme" config.Theme
      optional "logo" config.Logo
      [ (match config.Visibility with
         | Visibility.Public -> "  visibility: public"
         | Visibility.Private -> "  visibility: private") ]
      source
      block "documents:" (config.Documents |> List.collect document)
      block "assets:" (config.Assets |> List.collect asset)
      block "assetRoots:" (config.AssetRoots |> List.map (fun r -> $"  - {quoted r}"))
      [ "presentation:"
        (match config.Presentation.DefaultView with
         | ViewKind.Individual -> "  defaultView: individual"
         | ViewKind.Combined -> "  defaultView: combined")
        $"  combinedView: {flag config.Presentation.CombinedView}"
        $"  tableOfContents: {flag config.Presentation.TableOfContents}"
        $"  sourceReferences: {flag config.Presentation.SourceReferences}"
        (match config.Presentation.Numbering with
         | Numbering.Source -> "  numbering: source"
         | Numbering.Generated -> "  numbering: generated")
        "refresh:"
        (match config.Refresh.Policy with
         | RevisionPolicy.Living -> "  policy: living"
         | RevisionPolicy.Immutable -> "  policy: immutable")
        $"  cacheDurationSeconds: {config.Refresh.CacheDurationSeconds}"
        "print:"
        $"  enabled: {flag config.Print.Enabled}"
        $"  coverPage: {flag config.Print.CoverPage}"
        $"  tableOfContents: {flag config.Print.TableOfContents}"
        $"  preserveSourceReferences: {flag config.Print.PreserveSourceReferences}"
        (match config.Print.Incomplete with
         | IncompletePolicy.Block -> "  incomplete: block"
         | IncompletePolicy.AllowLabelled -> "  incomplete: allow-labelled")
        $"  pageSize: {config.Print.PageSize.ToLowerInvariant()}" ]
      (config.Print.Footer |> Option.map (fun line -> $"  footer: {quoted line}") |> Option.toList)
      (if config.Print.FooterOnCover then [ "  footerOnCover: true" ] else [])
      (if config.Print.Columns = 2 then [ "  columns: 2" ] else []) ]
    |> List.concat
    |> String.concat "\n"
    |> fun text -> text + "\n"

/// Builds the configuration of a report discovered from a directory (no
/// configuration file). `paths` are already in report order. Every identity
/// comes from the full relative path, so adding or removing one file never
/// changes the address of another (TXT-071).
let directory (source: GitHubSource) (title: string) (description: string) (paths: string list) (brand: string) =
    let entries =
        paths
        |> List.map (fun p -> { Id = derivePathId p; Path = p; Title = None; Include = true; Required = true })
        |> uniqueOccurrences
        |> fst

    { adhoc source title [] brand with
        Description = Some description
        Documents = entries }

/// The documents that appear in the report, in authoritative order.
let included (config: ReportConfig) =
    config.Documents |> List.filter _.Include
