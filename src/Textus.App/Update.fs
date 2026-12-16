/// Transitions of the single application state. `update` is pure: given the
/// current time (from the host), a message and the model it returns the next
/// model and the effects to perform.
module Textus.App.Update

open System
open Textus.Core
open Textus.Core.Provider
open Textus.Core.Composition
open Textus.Core.ReportConfig
open Textus.App.Route
open Textus.App.State

let maxInFlight = 4

// ---------------------------------------------------------------------------
// Source coordinates

let gitHubOf (source: Source) =
    match source with
    | Source.GitHubConfig (o, r, gitRef, _)
    | Source.GitHubSelection (o, r, gitRef, _, _, _, _)
    | Source.GitHubDirectory (o, r, gitRef, _, _, _, _) -> Some(o, r, gitRef)
    | Source.Protected _ -> None

let isProtected =
    function
    | Source.Protected _ -> true
    | _ -> false

let apiBase = "api"

/// The configuration of a session, when usable.
let configOf (session: Session) =
    match session.Config with
    | Remote.Ready (Ok config, _) -> Some config
    | _ -> None

let configDiagnostics (session: Session) =
    match session.Config with
    | Remote.Ready (_, diagnostics) -> diagnostics
    | _ -> []

/// The commit documents are read at. An immutable configuration pins it.
let effectiveSha (session: Session) =
    match configOf session, session.Sha with
    | Some config, _ when config.Refresh.Policy = RevisionPolicy.Immutable ->
        match config.Source with
        | SourceConfig.GitHub g when isCommitSha g.Ref -> Some g.Ref
        | _ -> Remote.toOption session.Sha
    | _, sha -> Remote.toOption sha

let publicationOf (session: Session) =
    configOf session
    |> Option.map (fun config ->
        let origin =
            match config.Source, effectiveSha session with
            | SourceConfig.GitHub g, Some sha -> Some(Origin.GitHub(g, sha))
            | SourceConfig.Supplied, _ -> Some Origin.Supplied
            | _ -> None

        compose config session.Documents origin (Remote.toOption session.Listing) (configDiagnostics session))

// ---------------------------------------------------------------------------
// Effects

let private request (model: Model) (purpose: Purpose) (req: Request) (credentials: bool) =
    let correlation = $"c{model.NextCorrelation}"

    // The reader's token accompanies reads of the report they asked for,
    // which includes a styling file the report keeps in its own repository.
    // The approved theme source is public and is always read without it.
    let req =
        match purpose with
        | Purpose.ThemeSha key
        | Purpose.ThemeFile (key, _) when not (Theme.isProjectFile key) -> req
        | _ -> GitHub.authorize model.Token req

    { model with
        NextCorrelation = model.NextCorrelation + 1
        Pending = model.Pending.Add(correlation, purpose) },
    Effect.Http(correlation, req, credentials)

// ---------------------------------------------------------------------------
// Runtime theme (TXT-109 to TXT-113)

/// The key of a report's own styling file (TXT-127): the path the project
/// file gives, taken from the report directory to a path in the repository.
/// A path that cannot be resolved is kept as written, so that the check of
/// the theme refuses it and says so, rather than the styling silently not
/// appearing.
let private projectThemeKey (config: ReportConfig) =
    match config.Theme, config.Source with
    | Some path, SourceConfig.GitHub g -> Paths.combine g.Root path |> Paths.normalize |> Result.defaultValue path |> Some
    | Some path, SourceConfig.Supplied -> Some path
    | None, _ -> None

/// The styling a report asks for, if any: the approved theme named after
/// its brand, otherwise the styling file its project file names.
let themeKeyOf (model: Model) =
    model.Session
    |> Option.bind configOf
    |> Option.bind (fun config -> snd (Theme.splitBrand config.Brand) |> Option.orElseWith (fun () -> projectThemeKey config))

/// An approved key is read from the approved theme source. A report's own
/// styling file is read from the repository the report itself is read from,
/// and from nowhere else: the project file gives a path, never a repository.
let themeLocation (model: Model) (key: string) : Result<Theme.Location, Diagnostic> =
    let readByBrowser = model.Session |> Option.exists (fun session -> match session.Source with Source.Protected _ -> false | _ -> true)

    match Theme.isProjectFile key, model.Session |> Option.bind configOf |> Option.map _.Source with
    | false, _ when Theme.validKey key -> Ok(Theme.approvedLocation key)
    | false, _ -> Error(Diagnostic.error "theme-key" None $"'{key}' is not a valid theme key. A key is lower-case letters, digits and hyphens.")
    | true, Some (SourceConfig.GitHub g) when readByBrowser ->
        match Paths.normalize key with
        | Ok path when path = key -> Ok(Theme.location g.Owner g.Repository g.Ref path)
        | _ -> Error(Diagnostic.error "theme-path" None $"The styling file '{key}' is outside the report's repository, so it was not read.")
    | true, _ -> Error(Diagnostic.error "theme-path" None $"The styling file '{key}' cannot be read: this report is not read from a GitHub repository by the browser.")

let private themePending (model: Model) (key: string) =
    model.Pending
    |> Map.exists (fun _ purpose ->
        match purpose with
        | Purpose.ThemeSha k -> k = key
        | Purpose.ThemeFile (k, _) -> k = key
        | _ -> false)

/// Checks the approved theme source for the named theme. The theme that is
/// applied stays applied until a complete valid replacement has been read.
/// No document is fetched or parsed.
let private checkTheme (model: Model) (key: string) : Model * Effect list =
    let previous = model.Theme |> Option.filter (fun (t: ThemeState) -> t.Key = key)

    let state: ThemeState =
        { Key = key
          Applied = previous |> Option.bind _.Applied
          Status = ThemeStatus.Checking
          CheckedAt = previous |> Option.bind _.CheckedAt }

    match themeLocation model key with
    | Error problem -> { model with Theme = Some { state with Applied = None; Status = ThemeStatus.Invalid [ problem ]; CheckedAt = Some model.Now } }, []
    | Ok source ->
        let model, effect = request { model with Theme = Some state } (Purpose.ThemeSha key) (GitHub.commitRequest source.Owner source.Repository source.Ref) false
        model, [ effect ]

/// Keeps styling state in step with the displayed report: a report with a
/// theme has it checked once; a report without one has none, so a theme
/// never leaks from one publication into the next (TXT-104).
let private syncTheme (model: Model) : Model * Effect list =
    match themeKeyOf model, model.Theme with
    | None, None -> model, []
    | None, Some _ when model.Session |> Option.bind configOf |> Option.isSome -> { model with Theme = None }, []
    | None, Some _ -> model, []
    | Some key, Some theme when theme.Key = key && (theme.Status <> ThemeStatus.Checking || themePending model key) -> model, []
    | Some key, _ -> checkTheme model key

let private protectedRequest url =
    { Url = url; Accept = Some "application/json"; Bearer = None; Text = true }

let private shaRequest (model: Model) (session: Session) =
    match session.Source with
    | Source.Protected id -> request model (Purpose.ResolveSha session.Generation) (protectedRequest $"{apiBase}/reports/{id}/manifest") true
    | source ->
        let o, r, gitRef = (gitHubOf source).Value
        request model (Purpose.ResolveSha session.Generation) (GitHub.commitRequest o r gitRef) false

let newSession (model: Model) (source: Source) now =
    let generation = model.NextGeneration

    let session =
        { Generation = generation
          Source = source
          Sha = Remote.Pending
          Listing = Remote.Idle
          Config = Remote.Idle
          Documents = Map.empty
          Index = Map.empty
          ResolvedAt = Some now }

    let model = { model with NextGeneration = generation + 1 }

    match source with
    | Source.GitHubConfig (_, _, gitRef, _)
    | Source.GitHubSelection (_, _, gitRef, _, _, _, _)
    | Source.GitHubDirectory (_, _, gitRef, _, _, _, _) when isCommitSha gitRef ->
        // An immutable reference needs no resolution.
        { session with Sha = Remote.Ready gitRef }, model, []
    | _ ->
        let model, effect = shaRequest model session
        session, model, [ effect ]

/// After the revision is known: fetch the configuration (or build it).
let private afterSha (model: Model) (session: Session) =
    match session.Source, session.Sha with
    | Source.GitHubConfig (o, r, _, configPath), Remote.Ready sha when session.Config = Remote.Idle ->
        let model, effect = request model (Purpose.Config session.Generation) (GitHub.rawRequest o r sha configPath) false
        { session with Config = Remote.Pending }, model, [ effect ]
    | Source.GitHubSelection (o, r, gitRef, root, files, title, brand), Remote.Ready _ when session.Config = Remote.Idle ->
        let config = adhoc { Owner = o; Repository = r; Ref = gitRef; Root = root } title files brand
        { session with Config = Remote.Ready(Ok config, []) }, model, []
    | Source.GitHubDirectory (o, r, _, root, _, _, _), Remote.Ready sha when session.Listing = Remote.Idle ->
        // A directory has no configuration to fetch: its listing comes first
        // and the report is derived from it (see `afterListing`).
        let model, effect = request model (Purpose.Listing session.Generation) (GitHub.treeRequest o r sha root) false
        { session with Listing = Remote.Pending }, model, [ effect ]
    | _ -> session, model, []

/// The project file of a directory: `textus.report.yaml` directly in it.
let projectFileName = "textus.report.yaml"

let private projectFileIn (listing: TreeListing) =
    listing.Entries |> List.tryFind (fun e -> e.Path = projectFileName) |> Option.map (fun e -> e.Path)

/// A project file found in a directory is read for what the report contains
/// and in what order. Where it is read from stays the address the reader
/// opened: the file cannot point the report at another repository, revision
/// or directory. A brand or title given in the address still applies.
let pinToDirectory (source: Source) (outcome: ConfigOutcome) : ConfigOutcome =
    match source, outcome with
    | Source.GitHubDirectory (o, r, gitRef, root, brand, title, _), (Ok config, diagnostics) ->
        let pinned =
            { config with
                Source = SourceConfig.GitHub { Owner = o; Repository = r; Ref = gitRef; Root = root }
                Brand = (if brand = "textus" then config.Brand else brand)
                Title = title |> Option.defaultValue config.Title }

        Ok pinned, diagnostics
    | _ -> outcome

/// Markdown files the directory holds that its project file does not list
/// are named in report status, so leaving one out is never silent.
let noteUnlisted (source: Source) (listing: TreeListing option) (outcome: ConfigOutcome) : ConfigOutcome =
    match source, listing, outcome with
    | Source.GitHubDirectory _, Some listing, (Ok config, diagnostics) ->
        let listed = config.Documents |> List.map (fun (d: DocumentEntry) -> d.Path) |> Set.ofList
        let found = (Discovery.discover Discovery.Depth.Recursive (listing.Entries |> List.map (fun e -> e.Path))).Included

        let notes =
            found
            |> List.filter (fun path -> not (listed.Contains path))
            |> List.map (fun path -> Diagnostic.info "project-unlisted" (Some path) $"'{path}' is not part of the report: it is not listed in {projectFileName}.")

        Ok config, diagnostics @ notes
    | _ -> outcome

/// After a directory's listing: derive its report (TXT-069). The same
/// derivation runs on every refresh, so files added to or removed from the
/// directory join or leave the report with the new revision (TXT-073).
let private afterListing (model: Model) (session: Session) =
    match session.Source, session.Listing with
    | Source.GitHubDirectory (o, r, gitRef, root, brand, title, recursive), Remote.Ready listing when session.Config = Remote.Idle ->
        match projectFileIn listing, effectiveSha session with
        | Some file, Some sha ->
            // The directory has a project file: it names the documents and
            // their order, so it is read instead of deriving them (TXT-125).
            let path = if root = "" then file else $"{root}/{file}"
            let model, effect = request model (Purpose.Config session.Generation) (GitHub.rawRequest o r sha path) false
            { session with Config = Remote.Pending }, model, [ effect ]
        | _ ->
            let depth = if recursive then Discovery.Depth.Recursive else Discovery.Depth.TopLevel
            let outcome = Discovery.configure { Owner = o; Repository = r; Ref = gitRef; Root = root } title brand depth listing
            { session with Config = Remote.Ready outcome }, model, []
    | Source.GitHubDirectory _, Remote.Failed failure when session.Config = Remote.Idle -> { session with Config = Remote.Failed failure }, model, []
    | _ -> session, model, []

/// After the configuration: fetch the source listing at the effective revision.
let private afterConfig (model: Model) (session: Session) =
    match configOf session, effectiveSha session, session.Listing, session.Source with
    | Some config, Some sha, Remote.Idle, source when not (isProtected source) ->
        match config.Source with
        | SourceConfig.GitHub g ->
            let model, effect = request model (Purpose.Listing session.Generation) (GitHub.treeRequest g.Owner g.Repository sha g.Root) false
            { session with Listing = Remote.Pending }, model, [ effect ]
        | SourceConfig.Supplied -> session, model, []
    | _, _, Remote.Ready _, _
    | _, _, Remote.Failed _, _ -> session, model, []
    | Some _, _, Remote.Idle, _ -> session, model, []
    | _ -> session, model, []

let private advance model session =
    let session, model, e1 = afterSha model session
    let session, model, e2 = afterListing model session
    let session, model, e3 = afterConfig model session
    session, model, e1 @ e2 @ e3

let cacheKey (session: Session) (config: ReportConfig) (entry: DocumentEntry) =
    match isProtected session.Source, config.Source with
    | true, _ -> None
    | false, SourceConfig.GitHub g ->
        let blob =
            session.Listing
            |> Remote.toOption
            |> Option.bind (fun l -> l.Entries |> List.tryFind (fun e -> e.Path = entry.Path))

        match blob, effectiveSha session with
        | Some b, _ -> Some $"blob:{g.Owner}/{g.Repository}:{b.BlobSha}:{Markdown.parserVersion}"
        | None, Some sha -> Some $"commit:{g.Owner}/{g.Repository}:{sha}:{entry.Path}:{Markdown.parserVersion}"
        | None, None -> None
    | false, SourceConfig.Supplied -> None

/// Initial document states once the listing has settled: cached documents
/// appear immediately, documents absent from a complete listing are Absent.
let private seedDocuments (model: Model) (session: Session) =
    match configOf session, session.Listing with
    | Some config, (Remote.Ready _ | Remote.Failed _) ->
        let listing = Remote.toOption session.Listing
        let sha = effectiveSha session |> Option.defaultValue ""

        let state (entry: DocumentEntry) =
            match session.Documents.TryFind entry.Id with
            | Some existing -> existing
            | None ->
                let inListing = listing |> Option.map (fun l -> l.Entries |> List.exists (fun e -> e.Path = entry.Path), l.Truncated)

                match inListing with
                | Some (false, false) -> DocState.Absent
                | _ ->
                    match cacheKey session config entry |> Option.bind model.Cache.TryFind with
                    | Some doc -> DocState.Loaded { doc with Identity = { doc.Identity with Revision = Revision.Commit sha } }
                    | None -> DocState.Pending

        { session with Documents = included config |> List.map (fun e -> e.Id, state e) |> Map.ofList }
    | Some _, (Remote.Idle | Remote.Pending) when isProtected session.Source -> session
    | _ -> session

let private priority (route: Route) (config: ReportConfig) =
    let ids = included config |> List.map _.Id

    match route with
    | Route.Route.Report (_, View.Document (id, _))
    | Route.Route.Report (_, View.Print (PrintScope.Document id)) -> id :: (ids |> List.filter ((<>) id))
    | Route.Route.Report (_, View.Print (PrintScope.Selected picks)) -> picks @ (ids |> List.filter (fun i -> not (List.contains i picks)))
    | _ -> ids

/// Requests pending documents of the displayed session, current view first,
/// bounded to `maxInFlight` concurrent requests.
let schedule (model: Model) : Model * Effect list =
    match model.Session with
    | None -> model, []
    | Some session ->
        let settled = Remote.isSettled session.Listing || isProtected session.Source

        match configOf session, effectiveSha session, settled with
        | Some config, Some sha, true ->
            let inFlight =
                model.Pending
                |> Map.filter (fun _ p -> match p with Purpose.Document (g, _, _) -> g = session.Generation | _ -> false)
                |> Map.count

            let wanted =
                priority model.Route config
                |> List.filter (fun id -> session.Documents.TryFind id = Some DocState.Pending)
                |> List.truncate (max 0 (maxInFlight - inFlight))

            let entries = config.Documents |> List.map (fun e -> e.Id, e) |> Map.ofList

            wanted
            |> List.fold
                (fun (m: Model, effects) id ->
                    let entry = entries[id]
                    let repoPath = repositoryPath config entry.Path

                    let req, credentials =
                        match session.Source, config.Source with
                        | Source.Protected reportId, _ -> protectedRequest $"{apiBase}/reports/{reportId}/documents/{Paths.encodePath entry.Path}?rev={sha}", true
                        | _, SourceConfig.GitHub g -> GitHub.rawRequest g.Owner g.Repository sha repoPath, false
                        | _, SourceConfig.Supplied -> protectedRequest "", false

                    let m, effect = request m (Purpose.Document(session.Generation, id, repoPath)) req credentials
                    let s = m.Session.Value
                    { m with Session = Some { s with Documents = s.Documents.Add(id, DocState.Loading) } }, effects @ [ effect ])
                (model, [])
        | _ -> model, []

// ---------------------------------------------------------------------------
// Images of a report read with a reader's token

let maxImagesInFlight = 4

let imageKey (g: GitHubSource) (sha: string) (path: string) = $"{g.Owner}/{g.Repository}:{sha}:{path}"

/// Every image the displayed report shows: its logo and the figures of its
/// loaded documents, as paths in the repository.
let private reportImages (session: Session) : (string * Request) list =
    match session.Source, publicationOf session with
    | Source.Protected _, _
    | _, None -> []
    | _, Some publication ->
        match publication.Origin with
        | Some (Origin.GitHub (g, sha)) ->
            let logo =
                publication.Config.Logo
                |> Option.bind (fun path -> Paths.combine g.Root path |> Paths.normalize |> Result.toOption)
                |> Option.toList

            let figures =
                publication.Occurrences
                |> List.collect (fun occurrence ->
                    loadedDocument occurrence
                    |> Option.map documentTargets
                    |> Option.defaultValue []
                    |> List.choose (fun (_, (target, isImage)) ->
                        match isImage, resolveLink publication occurrence.Entry.Id target with
                        | true, LinkResolution.Asset (path, state) when state <> AssetState.Missing && Paths.isImage path -> Some path
                        | _ -> None))

            logo @ figures
            |> List.distinct
            |> List.map (fun path -> imageKey g sha path, GitHub.rawRequest g.Owner g.Repository sha path)
        | _ -> []

/// With a reader's token, the browser cannot load a private repository's
/// images by address: the raw host takes no token from a page. They are
/// read through the GitHub API like the documents, a few at a time, and
/// kept in memory. Without a token nothing is requested here and images
/// load by address as before.
let private scheduleImages (model: Model) : Model * Effect list =
    match model.Token, model.Session with
    | Some _, Some session ->
        let inFlight =
            model.Pending
            |> Map.toList
            |> List.choose (fun (_, purpose) ->
                match purpose with
                | Purpose.Image key -> Some key
                | _ -> None)

        reportImages session
        |> List.filter (fun (key, _) ->
            match model.Images.TryFind key with
            | Some (Remote.Ready _)
            | Some (Remote.Failed _) -> false
            | _ -> not (List.contains key inFlight))
        |> List.truncate (max 0 (maxImagesInFlight - inFlight.Length))
        |> List.fold
            (fun (m: Model, effects) (key, req) ->
                let m, effect = request { m with Images = m.Images.Add(key, Remote.Pending) } (Purpose.Image key) req false
                m, effects @ [ effect ])
            (model, [])
    | _ -> model, []

// ---------------------------------------------------------------------------
// Reveal targets

let private revealFor (route: Route) =
    match route with
    | Route.Route.Report (_, View.Document (id, Some anchor)) -> Some(Ids.heading id anchor)
    | Route.Route.Report (_, View.Document _)
    | Route.Route.Report (_, View.Search _) -> Some "tx-main"
    | Route.Route.Report (_, View.Combined (Some id)) -> Some id
    | Route.Route.Report (_, View.Combined None)
    | Route.Route.Report (_, View.Cover)
    | Route.Route.Report (_, View.Status)
    | Route.Route.Report (_, View.Print _) -> Some "tx-top"
    | Route.Route.Anchor id -> Some id
    | Route.Route.Home
    | Route.Route.Select _ -> Some "tx-top"
    | Route.Route.Unknown _ -> None

let private withReveal (model: Model) (target: string option) =
    match target with
    | Some id ->
        let seq = model.Reveal |> Option.map snd |> Option.defaultValue 0
        { model with Reveal = Some(id, seq + 1) }
    | None -> model

let currentUrl (model: Model) (route: Route) = model.Location.Path + Route.toHash route

// ---------------------------------------------------------------------------
// Browse (source selection)

let private browseKey owner repository gitRef path = $"{owner}/{repository}@{gitRef}:{path}"

let private startBrowse (model: Model) owner repository (gitRef: string option) (path: string option) =
    let gitRef = gitRef |> Option.defaultValue "main"
    let path = path |> Option.bind (fun p -> Paths.normalize p |> Result.toOption) |> Option.defaultValue ""
    let key = browseKey owner repository gitRef path

    match model.Browse with
    | Some b when b.Key = key -> model, []
    | _ ->
        let browse =
            { Key = key
              Owner = owner
              Repository = repository
              Ref = gitRef
              Path = path
              Sha = Remote.Pending
              Listing = Remote.Idle
              Selected = []
              Title = $"{repository} report"
              Brand = "helix-note" }

        let model, effect = request { model with Browse = Some browse } (Purpose.BrowseSha key) (GitHub.commitRequest owner repository gitRef) false
        model, [ effect ]

// ---------------------------------------------------------------------------
// Answers

let private decodeFailure (answer: HttpAnswer) =
    match answer with
    | HttpAnswer.Failed f -> Error f
    | HttpAnswer.Response (status, body, headers) ->
        match GitHub.classify status headers with
        | Some failure -> Error failure
        | None -> Ok body

/// GitHub answers 422 ("No commit found for SHA"), not 404, when a ref does
/// not exist. For revision resolution that is "not found": it is what lets
/// an address such as tree/feature/x/docs try the next path segment as
/// part of the branch name. Found by running against real GitHub.
let private decodeRevision (answer: HttpAnswer) =
    match answer with
    | HttpAnswer.Response (422L, _, _) -> Error FetchFailure.NotFound
    | other -> decodeFailure other

let private unknownReference (answer: HttpAnswer) =
    match answer with
    | HttpAnswer.Response (422L, _, _) -> true
    | _ -> false

let private parseProtectedManifest (body: string) =
    try
        use doc = Text.Json.JsonDocument.Parse body
        let root = doc.RootElement
        let sha = root.GetProperty("sha").GetString()
        let configYaml = root.GetProperty("configuration").GetString()
        let listing = GitHub.parseTree (root.GetProperty("listing").GetRawText())
        Ok(sha, configYaml, listing)
    with ex ->
        Error(FetchFailure.InvalidData(ex.GetType().Name))

let private updateSession (model: Model) generation (f: Session -> Session) =
    match model.Session, model.Incoming with
    | Some s, _ when s.Generation = generation -> { model with Session = Some(f s) }
    | _, Some s when s.Generation = generation -> { model with Incoming = Some(f s) }
    | _ -> model

let private sessionByGeneration (model: Model) generation =
    [ model.Session; model.Incoming ] |> List.choose id |> List.tryFind (fun s -> s.Generation = generation)

let private shortSha (sha: string) = if sha.Length > 7 then sha.Substring(0, 7) else sha

/// Swaps a settled refresh into place atomically, or discards it when the
/// source has not moved.
let private settleIncoming (model: Model) =
    match model.Incoming, model.Session with
    | Some incoming, Some current when Remote.isSettled incoming.Sha && Remote.isSettled incoming.Config && (Remote.isSettled incoming.Listing || isProtected incoming.Source || incoming.Sha |> function Remote.Failed _ -> true | _ -> false) ->
        match incoming.Sha, incoming.Config with
        | Remote.Failed failure, _ ->
            { model with
                Incoming = None
                Notice = Some $"""Could not check for source changes: {describe failure}. Showing revision {current.Sha |> Remote.toOption |> Option.map shortSha |> Option.defaultValue "-"}.""" },
            []
        | Remote.Ready sha, _ when Remote.toOption current.Sha = Some sha && current.Config = incoming.Config ->
            { model with
                Incoming = None
                Session = Some { current with ResolvedAt = incoming.ResolvedAt }
                Notice = Some $"No source changes: still at revision {shortSha sha} (checked {model.Now})." },
            []
        | Remote.Ready sha, _ ->
            let cancellations =
                model.Pending
                |> Map.toList
                |> List.choose (fun (c, p) -> match p with Purpose.Document (g, _, _) when g = current.Generation -> Some c | _ -> None)

            let seeded = seedDocuments model incoming

            { model with
                Session = Some seeded
                Incoming = None
                Pending = cancellations |> List.fold (fun p c -> p.Remove c) model.Pending
                Notice = Some $"Updated to revision {shortSha sha} (checked {model.Now})." },
            cancellations |> List.map Effect.Cancel
        | _ -> model, []
    | _ -> model, []

/// A session's configuration has arrived (or failed): carry on from it.
let private settleConfig (model: Model) (generation: int) (session: Session) (config: Remote<ConfigOutcome>) : Model * Effect list =
    let session, model, effects = advance model { session with Config = config }
    // A directory's listing is already here when its project file arrives.
    let session = if model.Session |> Option.exists (fun s -> s.Generation = generation) then seedDocuments model session else session
    updateSession model generation (fun _ -> session), effects

let private answer (model: Model) (purpose: Purpose) (result: HttpAnswer) : Model * Effect list =
    match purpose with
    | Purpose.ResolveSha generation ->
        match sessionByGeneration model generation with
        | None -> model, []
        | Some session ->
            match session.Source, decodeRevision result with
            | Source.Protected _, Ok body ->
                match parseProtectedManifest body with
                | Ok (sha, configYaml, listing) ->
                    let session =
                        { session with
                            Sha = Remote.Ready sha
                            Config = Remote.Ready(ReportConfig.parse configYaml)
                            Listing = (match listing with Ok l -> Remote.Ready l | Error f -> Remote.Failed f) }

                    updateSession model generation (fun _ -> seedDocuments model session), []
                | Error failure -> updateSession model generation (fun s -> { s with Sha = Remote.Failed failure }), []
            | _, Ok body ->
                match GitHub.parseCommitSha body with
                | Ok sha ->
                    let session, model, effects = advance model { session with Sha = Remote.Ready sha }
                    updateSession model generation (fun _ -> session), effects
                | Error failure -> updateSession model generation (fun s -> { s with Sha = Remote.Failed failure }), []
            | Source.GitHubDirectory (o, r, gitRef, root, brand, title, recursive), Error FetchFailure.NotFound when root <> "" && unknownReference result && model.Session |> Option.exists (fun s -> s.Generation = generation) ->
                // Only an unknown reference (422) is retried this way. A 404
                // means the repository itself is missing or private, and the
                // address is left as the reader gave it.
                // A pasted address ".../tree/feature/x/docs" does not say where
                // the branch name ends. When the reference is unknown, its
                // next path segment may belong to it: try that, one segment at
                // a time, until the reference resolves or the path runs out.
                let head, rest =
                    match root.IndexOf '/' with
                    | -1 -> root, ""
                    | i -> root.Substring(0, i), root.Substring(i + 1)

                let source = Source.GitHubDirectory(o, r, $"{gitRef}/{head}", rest, brand, title, recursive)

                let view =
                    match model.Route with
                    | Route.Route.Report (_, view) -> view
                    | _ -> View.Cover

                model, [ Effect.Navigate(true, currentUrl model (Route.Route.Report(source, view))) ]
            | _, Error failure -> updateSession model generation (fun s -> { s with Sha = Remote.Failed failure }), []
    | Purpose.Config generation ->
        match sessionByGeneration model generation with
        | None -> model, []
        | Some session ->
            match decodeFailure result, session.Source with
            | Error failure, _ -> settleConfig model generation session (Remote.Failed failure)
            // A Markdown file in the configuration's place is an
            // authoritative index of the report (TXT-132).
            | Ok body, Source.GitHubConfig (o, r, gitRef, path) when Paths.isMarkdown path ->
                settleConfig model generation session (Remote.Ready(reportFromIndex o r gitRef path body))
            | Ok body, _ ->
                let parsed = ReportConfig.parse body |> pinToDirectory session.Source

                match parsed, effectiveSha { session with Config = Remote.Ready parsed } with
                | (Ok ({ ReportConfig.Index = Some index; Source = SourceConfig.GitHub g }), diagnostics), Some sha ->
                    // The project file names an index: the documents come
                    // from it, so the configuration waits until it is read.
                    match Paths.combine g.Root index |> Paths.normalize with
                    | Ok path when Paths.isWithin g.Root path ->
                        let model, effect = request model (Purpose.Index(generation, path, parsed)) (GitHub.rawRequest g.Owner g.Repository sha path) false
                        model, [ effect ]
                    | _ ->
                        let problem = Diagnostic.error "index-unavailable" None $"The index '{index}' named by the project file is not inside the report's directory."
                        settleConfig model generation session (Remote.Ready(Error [ problem ], diagnostics @ [ problem ]))
                | _ -> settleConfig model generation session (Remote.Ready(parsed |> noteUnlisted session.Source (Remote.toOption session.Listing)))
    | Purpose.Index (generation, path, pending) ->
        match sessionByGeneration model generation with
        | None -> model, []
        | Some session ->
            let outcome: ConfigOutcome =
                match decodeFailure result, pending with
                | Ok body, (Ok ({ ReportConfig.Source = SourceConfig.GitHub g } as config), diagnostics) -> withIndex config diagnostics g path body
                | Ok _, _ -> pending
                | Error failure, (_, diagnostics) ->
                    let problem = Diagnostic.error "index-unavailable" (Some path) $"The index '{path}' named by the project file is {describe failure}."
                    Error [ problem ], diagnostics @ [ problem ]

            settleConfig model generation session (Remote.Ready outcome)
    | Purpose.Listing generation ->
        match sessionByGeneration model generation with
        | None -> model, []
        | Some session ->
            let listing =
                match decodeFailure result with
                | Ok body ->
                    match GitHub.parseTree body with
                    | Ok l -> Remote.Ready l
                    | Error f -> Remote.Failed f
                | Error failure -> Remote.Failed failure

            let session, model, effects = advance model { session with Listing = listing }
            let session = if model.Session |> Option.exists (fun s -> s.Generation = generation) then seedDocuments model session else session
            updateSession model generation (fun _ -> session), effects
    | Purpose.Document (generation, id, repoPath) ->
        match model.Session with
        | Some session when session.Generation = generation ->
            let state, cache =
                match decodeFailure result with
                | Ok body ->
                    let config = (configOf session).Value
                    let sha = effectiveSha session |> Option.defaultValue ""

                    let sourceId =
                        match config.Source with
                        | SourceConfig.GitHub g -> $"github:{g.Owner}/{g.Repository}"
                        | SourceConfig.Supplied -> "supplied"

                    let identity = { Source = SourceId sourceId; Revision = Revision.Commit sha; Path = repoPath }
                    let doc = Markdown.parse (sourceRoot config) identity body
                    let entry = config.Documents |> List.find (fun e -> e.Id = id)

                    let cache =
                        match cacheKey session config entry with
                        | Some key -> model.Cache.Add(key, doc)
                        | None -> model.Cache

                    DocState.Loaded doc, cache
                | Error FetchFailure.NotFound -> DocState.Absent, model.Cache
                | Error failure -> DocState.Failed failure, model.Cache

            { model with
                Cache = cache
                Session = Some { session with Documents = session.Documents.Add(id, state) } },
            []
        | _ -> model, [] // stale: an older session's answer is ignored
    | Purpose.Image key ->
        let state =
            match decodeFailure result with
            | Ok body when isBase64 body -> Remote.Ready body
            | Ok _ -> Remote.Failed(FetchFailure.Unavailable "the image could not be read")
            | Error failure -> Remote.Failed failure

        { model with Images = model.Images.Add(key, state) }, []
    | Purpose.ThemeSha key ->
        match model.Theme with
        | Some theme when theme.Key = key ->
            match decodeRevision result |> Result.bind (GitHub.parseCommitSha >> Result.mapError id) with
            | Ok sha ->
                match theme.Applied with
                | Some applied when applied.Sha = sha -> { model with Theme = Some { theme with Status = ThemeStatus.Unchanged; CheckedAt = Some model.Now } }, []
                | _ ->
                    match themeLocation model key with
                    | Ok source ->
                        let model, effect = request model (Purpose.ThemeFile(key, sha)) (GitHub.rawRequest source.Owner source.Repository sha source.Path) false
                        model, [ effect ]
                    | Error problem -> { model with Theme = Some { theme with Status = ThemeStatus.Invalid [ problem ]; CheckedAt = Some model.Now } }, []
            | Error failure -> { model with Theme = Some { theme with Status = ThemeStatus.Unavailable failure; CheckedAt = Some model.Now } }, []
        | _ -> model, [] // a theme that is no longer wanted
    | Purpose.ThemeFile (key, sha) ->
        match model.Theme with
        | Some theme when theme.Key = key ->
            let settled (status: ThemeStatus) (applied: AppliedTheme option) : Model * Effect list =
                { model with Theme = Some { theme with Status = status; Applied = applied; CheckedAt = Some model.Now } }, []

            let fresh (declarations: Theme.Declaration list) : AppliedTheme = { Sha = sha; Declarations = declarations; AppliedAt = model.Now }

            match decodeFailure result with
            | Error failure -> settled (ThemeStatus.Unavailable failure) theme.Applied
            | Ok text ->
                match Theme.parse text, theme.Applied with
                | Error problems, previous -> settled (ThemeStatus.Invalid problems) previous
                // The source moved but this theme's definitions did not.
                | Ok declarations, Some previous when previous.Declarations = declarations -> settled ThemeStatus.Unchanged (Some { previous with Sha = sha })
                | Ok declarations, Some _ -> settled ThemeStatus.Changed (Some(fresh declarations))
                | Ok declarations, None -> settled ThemeStatus.Current (Some(fresh declarations))
        | _ -> model, []
    | Purpose.BrowseSha key ->
        match model.Browse with
        | Some b when b.Key = key ->
            match decodeFailure result |> Result.bind (GitHub.parseCommitSha >> Result.mapError id) with
            | Ok sha ->
                let model, effect =
                    request { model with Browse = Some { b with Sha = Remote.Ready sha; Listing = Remote.Pending } } (Purpose.BrowseListing key) (GitHub.treeRequest b.Owner b.Repository sha b.Path) false

                model, [ effect ]
            | Error failure -> { model with Browse = Some { b with Sha = Remote.Failed failure } }, []
        | _ -> model, []
    | Purpose.BrowseListing key ->
        match model.Browse with
        | Some b when b.Key = key ->
            let listing =
                match decodeFailure result |> Result.bind GitHub.parseTree with
                | Ok l -> Remote.Ready l
                | Error f -> Remote.Failed f

            { model with Browse = Some { b with Listing = listing } }, []
        | _ -> model, []

// ---------------------------------------------------------------------------
// Navigation

let private enterRoute (model: Model) (route: Route) now =
    match route with
    | Route.Route.Report (source, view) ->
        let sameSource = model.Session |> Option.exists (fun s -> s.Source = source)

        let acceptIncomplete =
            match model.Route, view with
            | Route.Route.Report (_, View.Print a), View.Print b when a = b -> model.AcceptIncomplete
            | _ -> false

        let model = { model with Route = route; AcceptIncomplete = acceptIncomplete }

        if sameSource then
            model, []
        else
            let cancellations = model.Pending |> Map.toList |> List.map fst
            let model = { model with Pending = Map.empty; Incoming = None; Notice = None }
            let session, model, effects = newSession model source now
            let session, model, more = advance model session
            { model with Session = Some session }, (cancellations |> List.map Effect.Cancel) @ effects @ more
    | Route.Route.Select (owner, repository, gitRef, path) -> startBrowse { model with Route = route } owner repository gitRef path
    | Route.Route.Home
    | Route.Route.Unknown _ -> { model with Route = route }, []
    | Route.Route.Anchor _ -> model, []

// ---------------------------------------------------------------------------
// Activation (UI semantic events)

let private toggle item list =
    if List.contains item list then list |> List.filter ((<>) item) else list @ [ item ]

let private move delta item (list: string list) =
    match List.tryFindIndex ((=) item) list with
    | Some i when i + delta >= 0 && i + delta < list.Length ->
        let arr = List.toArray list
        let t = arr[i]
        arr[i] <- arr[i + delta]
        arr[i + delta] <- t
        List.ofArray arr
    | _ -> list

let private navigate (model: Model) (route: Route) = [ Effect.Navigate(false, currentUrl model route) ]

let snapshotText (model: Model) =
    model.Session
    |> Option.bind publicationOf
    |> Option.map (fun p -> Snapshot.manifest versions model.Now p (Validation.summarize p))

/// Begins checking the source for a newer revision. The displayed session
/// stays in place until the check settles (see `settleIncoming`).
let private startRefresh (model: Model) (session: Session) now =
    let incoming, model, effects = newSession model session.Source now
    let incoming, model, more = advance model incoming
    { model with Incoming = Some incoming; Notice = Some "Checking the source for changes..." }, effects @ more

/// True when a living report's revision was resolved longer ago than its
/// configured cache duration (TXT-009). A duration of zero disables the
/// automatic check; pinned reports never go stale. Unreadable clock values
/// are treated as fresh: a reader can always check manually.
let isStale (now: string) (session: Session) =
    let instant (text: string) =
        match DateTimeOffset.TryParse(text, Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.RoundtripKind) with
        | true, value -> Some value
        | _ -> None

    match configOf session, session.ResolvedAt |> Option.bind instant, instant now with
    | Some config, Some resolved, Some current when config.Refresh.Policy = RevisionPolicy.Living && config.Refresh.CacheDurationSeconds > 0 ->
        (current - resolved).TotalSeconds >= float config.Refresh.CacheDurationSeconds
    | _ -> false

/// The report definition as YAML, for keeping a report assembled in the
/// browser. Only the reader who already has the report sees it; it is never
/// placed in an address.
let configurationText (model: Model) =
    model.Session |> Option.bind publicationOf |> Option.map (fun p -> ReportConfig.toYaml p.Config)

/// The model with no report or listing in it and nothing in flight.
let private withoutSource (model: Model) : Model * Effect list =
    { model with
        Session = None
        Incoming = None
        Browse = None
        Pending = Map.empty },
    model.Pending |> Map.toList |> List.map (fst >> Effect.Cancel)

let private activate (model: Model) name (key: string) (value: string option) (fields: Map<string, string>) now : Model * Effect list =
    match name with
    | "home-submit" ->
        let input = fields.TryFind "repo" |> Option.defaultValue ""
        let gitRef = fields.TryFind "ref" |> Option.map _.Trim() |> Option.filter ((<>) "")

        let brand = fields.TryFind "brand" |> Option.filter (fun v -> Brand.registry |> List.exists (fun r -> r.Id = v)) |> Option.defaultValue Brand.textus.Id

        match GitHub.parseLocation input with
        | Ok location ->
            // Opening an address opens everything in it: a directory becomes
            // a report of all its Markdown documents, a single file a report
            // of that file. Nobody is asked to tick files one by one.
            let gitRef = gitRef |> Option.orElse location.Ref
            let reference = gitRef |> Option.defaultValue Route.defaultRef
            let path = location.Path |> Option.defaultValue ""

            let source =
                if Discovery.isMarkdown path then
                    let root, file =
                        match path.LastIndexOf '/' with
                        | -1 -> "", path
                        | i -> path.Substring(0, i), path.Substring(i + 1)

                    Source.GitHubSelection(location.Owner, location.Repository, reference, root, [ file ], file, brand)
                else
                    Source.GitHubDirectory(location.Owner, location.Repository, reference, path, brand, None, true)

            { model with HomeError = None; HomeInput = input; HomeRef = gitRef |> Option.defaultValue "" }, navigate model (Route.Route.Report(source, View.Cover))
        | Error message -> { model with HomeError = Some message; HomeInput = input }, []
    | "token-set" ->
        match GitHub.parseToken (fields.TryFind "token" |> Option.defaultValue "") with
        // What was read, or failed to be read, without the token is dropped,
        // so the next address is asked of GitHub afresh.
        | Ok token -> let model, cancelled = withoutSource model in { model with Token = Some token; TokenError = None; Images = Map.empty }, cancelled
        | Error message -> { model with TokenError = Some message }, []
    | "token-forget" ->
        // Everything read with the token leaves memory with it.
        let model, cancelled = withoutSource model
        { model with Token = None; TokenError = None; Cache = Map.empty; Images = Map.empty }, cancelled
    | "home-repo" -> { model with HomeInput = value |> Option.defaultValue model.HomeInput }, []
    | "home-ref" -> { model with HomeRef = value |> Option.defaultValue model.HomeRef }, []
    | "home-choose" ->
        // The curated route: pick and order individual documents.
        match GitHub.parseLocation model.HomeInput with
        | Ok location ->
            let gitRef = Some(model.HomeRef.Trim()) |> Option.filter ((<>) "") |> Option.orElse location.Ref
            { model with HomeError = None }, navigate model (Route.Route.Select(location.Owner, location.Repository, gitRef, location.Path))
        | Error message -> { model with HomeError = Some message }, []
    | "select-toggle" ->
        { model with Browse = model.Browse |> Option.map (fun b -> { b with Selected = toggle key b.Selected }) }, []
    | "select-up" -> { model with Browse = model.Browse |> Option.map (fun b -> { b with Selected = move -1 key b.Selected }) }, []
    | "select-down" -> { model with Browse = model.Browse |> Option.map (fun b -> { b with Selected = move 1 key b.Selected }) }, []
    | "select-title" -> { model with Browse = model.Browse |> Option.map (fun b -> { b with Title = value |> Option.defaultValue b.Title }) }, []
    | "select-brand" ->
        let brand = value |> Option.filter (fun v -> Brand.registry |> List.exists (fun r -> r.Id = v))
        { model with Browse = model.Browse |> Option.map (fun b -> { b with Brand = brand |> Option.defaultValue b.Brand }) }, []
    | "select-open" ->
        match model.Browse with
        | Some b when not b.Selected.IsEmpty ->
            let gitRef = b.Ref
            let title = fields.TryFind "title" |> Option.map _.Trim() |> Option.filter ((<>) "") |> Option.defaultValue b.Title
            let brand = fields.TryFind "brand" |> Option.filter (fun v -> Brand.registry |> List.exists (fun r -> r.Id = v)) |> Option.defaultValue b.Brand
            let relative = b.Selected |> List.map (fun p -> if b.Path = "" then p else p.Substring(b.Path.Length + 1))
            let source = Source.GitHubSelection(b.Owner, b.Repository, gitRef, b.Path, relative, title, brand)
            model, navigate model (Route.Route.Report(source, View.Cover))
        | _ -> { model with Notice = Some "Choose at least one Markdown document." }, []
    | "refresh" ->
        match model.Session with
        | Some session when model.Incoming.IsNone -> startRefresh model session now
        | _ -> model, []
    | "refresh-theme" ->
        // Styling only: the theme source is re-resolved now, whatever its
        // age, and no document is fetched or parsed (TXT-112).
        match themeKeyOf model with
        | Some key when not (themePending model key) -> checkTheme model key
        | _ -> model, []
    | "refresh-all" ->
        // Content and styling are checked independently; each reports its
        // own outcome.
        let model, content =
            match model.Session with
            | Some session when model.Incoming.IsNone -> startRefresh model session now
            | _ -> model, []

        let model, styling =
            match themeKeyOf model with
            | Some key when not (themePending model key) -> checkTheme model key
            | _ -> model, []

        model, content @ styling
    | "retry" ->
        match model.Session with
        | Some session when key <> "" ->
            { model with Session = Some { session with Documents = session.Documents.Add(key, DocState.Pending) } }, []
        | Some session ->
            let cancellations = model.Pending |> Map.toList |> List.map fst
            let model = { model with Pending = Map.empty }
            let fresh, model, effects = newSession model session.Source now
            let fresh, model, more = advance model fresh
            { model with Session = Some fresh }, (cancellations |> List.map Effect.Cancel) @ effects @ more
        | None -> model, []
    | "accept-incomplete" -> { model with AcceptIncomplete = true }, []
    | "print" -> { model with PrintRequest = model.PrintRequest + 1 }, []
    | "print-pick" ->
        match model.Route with
        | Route.Route.Report (source, View.Print (PrintScope.Selected picks)) ->
            let ordered =
                model.Session
                |> Option.bind configOf
                |> Option.map (fun c -> included c |> List.map _.Id |> List.filter (fun id -> List.contains id (toggle key picks)))
                |> Option.defaultValue (toggle key picks)

            model, [ Effect.Navigate(true, currentUrl model (Route.Route.Report(source, View.Print(PrintScope.Selected ordered)))) ]
        | _ -> model, []
    | "copy-snapshot" ->
        match snapshotText model with
        | Some text -> { model with Notice = Some "Snapshot manifest copied to the clipboard." }, [ Effect.Copy text ]
        | None -> model, []
    | "copy-configuration" ->
        match configurationText model with
        | Some text -> { model with Notice = Some "Report configuration copied to the clipboard." }, [ Effect.Copy text ]
        | None -> model, []
    | "search-submit" ->
        match model.Route with
        | Route.Route.Report (source, _) ->
            let query = fields.TryFind "q" |> Option.map _.Trim() |> Option.defaultValue ""
            let query = if query.Length > Search.maxQueryLength then query.Substring(0, Search.maxQueryLength) else query
            model, navigate model (Route.Route.Report(source, View.Search query))
        | _ -> model, []
    | "dismiss-notice" -> { model with Notice = None }, []
    | _ -> model, []

// ---------------------------------------------------------------------------

let update (now: string) (msg: Msg) (model: Model) : Model * Effect list =
    let model = { model with Now = now }

    let model, effects =
        match msg with
        | Msg.Located hash ->
            match Route.parse hash with
            | Route.Route.Anchor id ->
                // An in-page anchor (skip link, print fragment): bring it into
                // view and restore the shareable route in the address bar.
                withReveal model (Some id), [ Effect.Navigate(true, currentUrl model model.Route) ]
            | route ->
                let previous = model.Route
                let model, effects = enterRoute model route now
                let reveal = if previous <> route then revealFor route else None
                let model = withReveal model reveal

                // Navigating within a living report whose revision is older
                // than its cache duration revalidates the source (TXT-009).
                match model.Session with
                | Some session when model.Incoming.IsNone && isStale now session ->
                    let model, more = startRefresh model session now
                    model, effects @ more
                | _ -> model, effects
        | Msg.Answered (correlation, result) ->
            match model.Pending.TryFind correlation with
            | None -> model, [] // cancelled or stale
            | Some purpose -> answer { model with Pending = model.Pending.Remove correlation } purpose result
        | Msg.Activated (name, key, value, fields) -> activate model name key value fields now
        | Msg.Rendered -> model, []

    let model, settled = settleIncoming model
    let model, scheduled = schedule model
    let model, images = scheduleImages model
    let model, styling = syncTheme model

    // The search index follows the loaded documents of the displayed session.
    let model =
        match model.Session with
        | Some session ->
            let index = Search.synchronize session.Documents session.Index
            if obj.ReferenceEquals(index, session.Index) then model else { model with Session = Some { session with Index = index } }
        | None -> model

    model, effects @ settled @ scheduled @ images @ styling
