/// View projection: the single application state rendered as a semantic
/// element tree using Forma (screen) and Folio (print) vocabulary. Every
/// value shown is either source content or explicitly generated publication
/// structure; nothing is invented.
module Textus.App.Views

open Textus.Core
open Textus.Core.Html
open Textus.Core.Composition
open Textus.Core.ReportConfig
open Textus.App.Route
open Textus.App.State
open Textus.App.Update

let private shortSha (sha: string) = if sha.Length > 7 then sha.Substring(0, 7) else sha

let private button (event: string) (key: string) (classes: string) (attrs: (string * string) list) (label: string) =
    el "button" ([ attr "type" "button"; cls ("forma-button " + classes) ] @ onActivate event key @ attrs) [ text label ]

let private linkButton (href: string) (classes: string) (label: string) =
    el "a" [ attr "href" href; cls ("forma-button " + classes) ] [ text label ]

let private status (message: string) =
    el "p" [ cls "forma-spinner tx-loading"; attr "role" "status" ] [ el "span" [ cls "forma-spinner__indicator"; attr "aria-hidden" "true" ] []; el "span" [ cls "forma-spinner__label" ] [ text message ] ]

let private alert (tone: string) (title: string) (body: Node list) =
    el "div" [ cls "forma-alert tx-alert-box"; attr "role" (if tone = "danger" then "alert" else "status"); attr "data-tone" tone ] [ el "div" [] (el "p" [ cls "forma-alert__title" ] [ text title ] :: body) ]

// ---------------------------------------------------------------------------
// Identity

/// Forma's site-header identity: brand link (mark and name) and tagline.
/// The header names the application, Textus, and leads back to the opening
/// page. The publication's own brand is the line beside it; the report's
/// cover, footer and printed pages carry that brand in full.
let private identity (descriptor: string) =
    let app = Brand.textus

    el
        "div"
        [ cls "forma-site-header__identity" ]
        [ el
              "a"
              [ cls "forma-site-header__brand"; attr "href" (Route.toHash Route.Route.Home); attr "data-tx-home" "opening-page" ]
              [ yield!
                    app.Mark
                    |> Option.map (fun mark -> [ el "img" [ cls "forma-site-header__mark"; attr "src" mark; attr "alt" ""; attr "aria-hidden" "true" ] [] ])
                    |> Option.defaultValue []
                el "span" [ cls "forma-site-header__name" ] [ text app.Name ] ]
          el "p" [ cls "forma-site-header__tagline" ] [ text descriptor ] ]

let private brandAttrs (brand: Brand.BrandProfile) =
    [ attr "data-tx-brand" brand.Id ] @ (brand.FormaBrand |> Option.map (attr "data-forma-brand") |> Option.toList)

let private appRoot (brand: Brand.BrandProfile) (extraClass: string) (children: Node list) =
    el "div" ([ cls ("tx-app " + extraClass); attr "id" "tx-top"; attr "tabindex" "-1" ] @ brandAttrs brand) (el "a" [ cls "forma-skip-link"; attr "href" "#tx-main" ] [ text "Skip to content" ] :: children)

// ---------------------------------------------------------------------------
// Report context

type private ReportCtx =
    { Model: Model
      Session: Session
      Publication: Publication
      Source: Source
      Summary: Validation.Summary }

let private href (ctx: ReportCtx) view = Route.report ctx.Source view

let private assetUrl (ctx: ReportCtx) (repoPath: string) =
    match ctx.Source, ctx.Publication.Origin with
    | Source.Protected id, Some (Origin.GitHub (g, sha)) ->
        // The protected API addresses assets relative to the report root, at
        // the revision this session resolved.
        // A protected publication serves only what it declares, so a file
        // outside the report's directory has no address there.
        if g.Root = "" then
            $"{apiBase}/reports/{id}/assets/{Paths.encodePath repoPath}?rev={sha}"
        elif repoPath.StartsWith(g.Root + "/") then
            $"{apiBase}/reports/{id}/assets/{Paths.encodePath (repoPath.Substring(g.Root.Length + 1))}?rev={sha}"
        else
            "#"
    | Source.Protected _, _ -> "#"
    | _, Some (Origin.GitHub (g, sha)) when ctx.Model.Token.IsSome && Paths.isImage repoPath ->
        // With a reader's token an image is shown from memory, once it has
        // been read with that token; the address alone would be refused.
        match ctx.Model.Images.TryFind(imageKey g sha repoPath) with
        | Some (Remote.Ready data) -> Paths.imageDataUrl repoPath data
        | _ -> "#"
    | _, Some (Origin.GitHub (g, sha)) -> Provider.GitHub.rawUrl g.Owner g.Repository sha repoPath
    | _ -> "#"

/// How a report presents itself in its own output: the cover, the running
/// labels and the footers (TXT-129). The application's own name is not part
/// of a report. A report with the neutral brand, or with a logo of its own,
/// shows only what its project file gives; a report under a named brand
/// shows that brand.
type private OutputIdentity =
    { LogoUrl: string option
      /// Whether the logo is the report's own, shown at logo size, rather
      /// than a brand's square mark.
      OwnLogo: bool
      Heading: string option
      Tagline: string option
      FootLine: string option }

let private outputIdentity (ctx: ReportCtx) : OutputIdentity =
    let config = ctx.Publication.Config
    let brand = ctx.Publication.Brand

    let logo =
        match config.Logo, config.Source with
        | Some path, SourceConfig.GitHub g ->
            Paths.combine g.Root path |> Paths.normalize |> Result.toOption |> Option.map (assetUrl ctx) |> Option.filter ((<>) "#")
        | _ -> None

    match logo, brand.Id = Brand.textus.Id with
    | Some _, _ -> { LogoUrl = logo; OwnLogo = true; Heading = None; Tagline = None; FootLine = config.Print.Footer }
    | None, true -> { LogoUrl = None; OwnLogo = false; Heading = config.Organization; Tagline = None; FootLine = config.Print.Footer }
    | None, false ->
        { LogoUrl = brand.Mark
          OwnLogo = false
          Heading = Some brand.Name
          Tagline = Some brand.Descriptor
          FootLine = config.Print.Footer |> Option.orElse brand.FooterText }

/// The small label above a report's title: who it is from and what it is.
let private outputLabel (ctx: ReportCtx) (kind: string option) =
    let own = outputIdentity ctx
    [ own.Heading; kind |> Option.orElse own.Tagline ] |> List.choose id |> String.concat " · "

let private sourceUrl (ctx: ReportCtx) (repoPath: string) =
    match ctx.Source, ctx.Publication.Origin with
    | Source.Protected _, _ -> None
    | _, Some (Origin.GitHub (g, sha)) -> Some(Provider.GitHub.blobUrl g.Owner g.Repository sha repoPath)
    | _ -> None

let private renderContext (ctx: ReportCtx) (occurrence: Occurrence) mode shift documentHref : Render.Context =
    { Publication = ctx.Publication
      Occurrence = occurrence
      Mode = mode
      Shift = shift
      DocumentHref = documentHref
      AssetUrl = assetUrl ctx
      SourceUrl = sourceUrl ctx }

let private individualHref (ctx: ReportCtx) id anchor = href ctx (View.Document(id, anchor))

let private combinedHref (ctx: ReportCtx) id anchor =
    href ctx (View.Combined(Some(match anchor with Some a -> Ids.heading id a | None -> Ids.document id)))

/// The address itself names a commit: the report is a fixed snapshot
/// whatever its configuration says about following a branch.
let private pinnedByAddress (ctx: ReportCtx) =
    gitHubOf ctx.Source |> Option.exists (fun (_, _, gitRef) -> isCommitSha gitRef)

let private follows (ctx: ReportCtx) =
    ctx.Publication.Config.Refresh.Policy = RevisionPolicy.Living && not (pinnedByAddress ctx)

/// The same report at the commit now shown, as an address that never changes
/// (TXT-097). None when it is already pinned or cannot be addressed publicly.
let private snapshotHref (ctx: ReportCtx) =
    match follows ctx, ctx.Source, ctx.Publication.Origin with
    | true, Source.GitHubConfig (o, r, _, config), Some (Origin.GitHub (_, sha)) -> Some(Route.report (Source.GitHubConfig(o, r, sha, config)) View.Cover)
    | true, Source.GitHubSelection (o, r, _, root, files, title, brand), Some (Origin.GitHub (_, sha)) -> Some(Route.report (Source.GitHubSelection(o, r, sha, root, files, title, brand)) View.Cover)
    | true, Source.GitHubDirectory (o, r, _, root, brand, title, recursive), Some (Origin.GitHub (_, sha)) -> Some(Route.report (Source.GitHubDirectory(o, r, sha, root, brand, title, recursive)) View.Cover)
    | _ -> None

let private revisionText (ctx: ReportCtx) =
    match ctx.Publication.Origin with
    | Some (Origin.GitHub (g, sha)) ->
        let policy =
            if not (follows ctx) then "pinned commit"
            elif g.Ref = Route.defaultRef then "latest on the default branch"
            else $"latest on {g.Ref}"

        $"Revision {shortSha sha} ({policy})"
    | Some Origin.Supplied -> "Supplied content"
    | None -> "Revision not resolved"

let private revisionLink (ctx: ReportCtx) =
    match ctx.Source, ctx.Publication.Origin with
    | Source.Protected _, _ -> [ text (revisionText ctx) ]
    | _, Some (Origin.GitHub (g, sha)) -> [ el "a" [ attr "href" (Provider.GitHub.commitUrl g.Owner g.Repository sha); attr "rel" "noopener noreferrer" ] [ text (revisionText ctx) ] ]
    | _ -> [ text (revisionText ctx) ]

let private stateLabel (state: DocState) =
    match state with
    | DocState.Loaded _ -> None
    | DocState.Pending
    | DocState.Loading -> Some "loading"
    | DocState.Failed _ -> Some "failed"
    | DocState.Absent -> Some "missing"

let private coverage (ctx: ReportCtx) =
    let s = ctx.Summary

    if s.Complete then
        el "p" [ cls "tx-coverage"; attr "data-tx-coverage" "complete" ] [ text $"All {s.Selected} documents loaded" ]
    else
        let problems = s.Failed.Length + s.MissingDocuments.Length

        el
            "p"
            [ cls "tx-coverage"; attr "data-tx-coverage" "partial"; attr "role" "status" ]
            [ text $"{s.Loaded} of {s.Selected} documents loaded"
              if problems > 0 then
                  el "a" [ attr "href" (href ctx View.Status) ] [ text $" - {problems} could not be loaded" ] ]

// ---------------------------------------------------------------------------
// Masthead and navigation

let private viewSwitch (ctx: ReportCtx) =
    let current = match ctx.Model.Route with Route.Route.Report (_, v) -> Some v | _ -> None

    let documentTarget =
        match current with
        | Some (View.Document (id, a)) -> View.Document(id, a)
        | _ -> ctx.Publication.Occurrences |> List.tryHead |> Option.map (fun o -> View.Document(o.Entry.Id, None)) |> Option.defaultValue View.Cover

    let combinedTarget =
        match current with
        | Some (View.Document (id, a)) -> View.Combined(Some(match a with Some x -> Ids.heading id x | None -> Ids.document id))
        | _ -> View.Combined None

    let isCombined = match current with Some (View.Combined _) -> true | _ -> false
    let isDocument = match current with Some (View.Document _) -> true | _ -> false

    [ yield ("By document", href ctx documentTarget, isDocument)
      if ctx.Publication.Config.Presentation.CombinedView then
          yield ("Complete report", href ctx combinedTarget, isCombined) ]

let private printTargetFor (ctx: ReportCtx) =
    match ctx.Model.Route with
    | Route.Route.Report (_, View.Document (id, _)) -> View.Print(PrintScope.Document id)
    | _ -> View.Print PrintScope.All

/// The report header is Forma's site header with its collapsible
/// navigation: one row on a phone (identity and a Menu toggle), the full
/// list of destinations from 48rem. The menu closes when the route changes.
let private masthead (ctx: ReportCtx) =
    let config = ctx.Publication.Config
    let isCover = match ctx.Model.Route with Route.Route.Report (_, View.Cover) -> true | _ -> false
    let isSearch = match ctx.Model.Route with Route.Route.Report (_, View.Search _) -> true | _ -> false

    let link (label: string, target: string, current: bool) (extra: (string * string) list) =
        el "li" [] [ el "a" ([ cls "forma-site-nav__link"; attr "href" target ] @ (if current then [ attr "aria-current" "page" ] else []) @ extra) [ text label ] ]

    el
        "header"
        [ cls "forma-site-header tx-chrome"; attr "data-forma-nav" "disclosure" ]
        [ el
              "div"
              [ cls "forma-site-header__inner" ]
              [ identity (if ctx.Publication.Brand.Id = Brand.textus.Id then Brand.textus.Descriptor else $"{ctx.Publication.Brand.Name} · {ctx.Publication.Brand.Descriptor}")
                el
                    "nav"
                    [ cls "forma-site-nav"; attr "aria-label" "Report" ]
                    [ el
                          "details"
                          [ cls "forma-site-nav__disclosure"; attr "data-tx-collapse-key" (Route.toHash ctx.Model.Route) ]
                          [ el "summary" [ cls "forma-site-nav__toggle" ] [ text "Menu" ]
                            el
                                "ul"
                                [ cls "forma-site-nav__list" ]
                                [ yield link ("Overview", href ctx View.Cover, isCover) []
                                  yield! viewSwitch ctx |> List.map (fun item -> link item [])
                                  yield link ("Search", href ctx (View.Search ""), isSearch) []
                                  if config.Print.Enabled then
                                      yield link ("Print", href ctx (printTargetFor ctx), false) [ attr "data-forma-variant" "action" ] ] ] ] ] ]

let private documentNav (ctx: ReportCtx) (currentId: string option) =
    let item (o: Occurrence) =
        let title, _ = displayTitle o
        let isCurrent = currentId = Some o.Entry.Id

        el
            "li"
            [ attr "data-tx-state" (stateLabel o.State |> Option.defaultValue "loaded") ]
            [ el
                  "a"
                  ([ attr "href" (individualHref ctx o.Entry.Id None) ] @ (if isCurrent then [ attr "aria-current" "page" ] else []))
                  [ el "span" [ cls "tx-nav__ordinal" ] [ text $"{o.Ordinal}" ]
                    el "span" [ cls "tx-nav__title" ] [ text title ]
                    yield! stateLabel o.State |> Option.map (fun s -> [ el "span" [ cls "tx-nav__state" ] [ text s ] ]) |> Option.defaultValue [] ] ]

    let list = el "ol" [ cls "tx-nav__list" ] (ctx.Publication.Occurrences |> List.map item)

    let extras =
        el
            "ul"
            [ cls "tx-nav__extras" ]
            [ el "li" [] [ el "a" [ attr "href" (href ctx View.Cover) ] [ text "Report overview" ] ]
              if ctx.Publication.Config.Presentation.CombinedView then
                  el "li" [] [ el "a" [ attr "href" (href ctx (View.Combined None)) ] [ text "Complete report" ] ]
              el "li" [] [ el "a" [ attr "href" (href ctx (View.Search "")) ] [ text "Search this report" ] ]
              el "li" [] [ el "a" [ attr "href" (href ctx View.Status) ] [ text "Report status and sources" ] ]
              el "li" [] [ el "a" [ attr "href" (Route.toHash Route.Route.Home) ] [ text "Open another report" ] ] ]

    el
        "nav"
        [ cls "forma-doc__nav tx-nav tx-chrome"; attr "aria-label" "Report contents" ]
        [ el
              "details"
              [ cls "tx-nav__disclosure"; attr "data-tx-disclosure" "contents" ]
              [ el "summary" [ cls "tx-nav__summary" ] [ text "Contents" ]
                el "p" [ cls "forma-eyebrow forma-doc__heading" ] [ text "Documents" ]
                list
                extras ] ]

let private footer (ctx: ReportCtx) =
    el
        "footer"
        [ cls "tx-footer tx-chrome" ]
        [ el
              "p"
              []
              [ yield! revisionLink ctx
                text " · "
                text (ctx.Session.ResolvedAt |> Option.map (fun t -> $"checked {t}") |> Option.defaultValue "")
                if follows ctx then
                    text " · "
                    button "refresh" "" "tx-link-button" [ attr "data-forma-variant" "tertiary" ] (if ctx.Model.Incoming.IsSome then "Checking..." else "Get latest")
                else
                    // A fixed snapshot is never refreshed (TXT-087).
                    text " · fixed snapshot: it does not follow later changes" ]
          yield! (outputIdentity ctx).FootLine |> Option.map (fun t -> [ el "p" [ cls "tx-footer__brand" ] [ text t ] ]) |> Option.defaultValue []
          el
              "p"
              [ cls "tx-footer__engine" ]
              [ text "Source documents are shown as authored; navigation and numbering are generated. "
                el "a" [ attr "href" (Route.toHash Route.Route.Home) ] [ text "Open another report" ] ] ]

let private noticeBar (model: Model) =
    match model.Notice with
    | Some notice ->
        [ el "div" [ cls "tx-notice tx-chrome"; attr "role" "status" ] [ el "p" [] [ text notice ]; button "dismiss-notice" "" "tx-link-button" [ attr "aria-label" "Dismiss message" ] "Dismiss" ] ]
    | None -> []

// ---------------------------------------------------------------------------
// Document pieces

let private sourceLine (ctx: ReportCtx) (o: Occurrence) =
    let repoPath = repositoryPath ctx.Publication.Config o.Entry.Path
    let title, titleSource = displayTitle o

    el
        "p"
        [ cls "tx-source-line" ]
        [ text "Source: "
          match sourceUrl ctx repoPath with
          | Some url -> el "a" [ attr "href" url; attr "rel" "noopener noreferrer" ] [ el "code" [] [ text o.Entry.Path ] ]
          | None -> el "code" [] [ text o.Entry.Path ]
          if titleSource = TitleSource.FileName then
              text $" · Title shown is the file name ({title}); the source has no title." ]

let private docStatePanel (ctx: ReportCtx) (o: Occurrence) =
    let title, _ = displayTitle o

    match o.State with
    | DocState.Pending
    | DocState.Loading -> [ status $"Loading {title}..." ]
    | DocState.Failed failure ->
        [ alert "danger" $"{title} could not be loaded" [ el "p" [] [ text $"The source was {Provider.describe failure}. Nothing has been substituted." ]; button "retry" o.Entry.Id "" [] "Try again" ] ]
    | DocState.Absent ->
        [ alert "danger" $"{title} is missing" [ el "p" [] [ text $"'{o.Entry.Path}' is not present at this revision. Nothing has been substituted." ] ] ]
    | DocState.Loaded _ -> []

let private diagnosticsPanel (doc: Document) =
    let notable = doc.Diagnostics |> List.filter (fun d -> d.Severity <> Severity.Info)

    if notable.IsEmpty then
        []
    else
        [ el
              "details"
              [ cls "tx-diagnostics tx-chrome" ]
              [ el "summary" [] [ text $"{notable.Length} source formatting note(s)" ]
                el "ul" [] (notable |> List.map (fun d -> el "li" [] [ text ((d.Line |> Option.map (fun l -> $"Line {l}: ") |> Option.defaultValue "") + d.Message) ])) ] ]

let private outlineNav (ctx: ReportCtx) (o: Occurrence) (doc: Document) =
    let rctx = renderContext ctx o Render.Mode.Screen 0 (individualHref ctx)
    let entries = Render.outline rctx doc 3 |> List.filter (fun (h, _) -> h.Level > 1)

    if entries.IsEmpty || not ctx.Publication.Config.Presentation.TableOfContents then
        []
    else
        [ el
              "nav"
              [ cls "forma-doc__aside tx-outline tx-chrome"; attr "aria-label" "On this page" ]
              [ el
                    "details"
                    [ cls "tx-outline__disclosure"; attr "data-tx-disclosure" "outline" ]
                    [ el "summary" [] [ text "On this page" ]
                      el "ul" [] (entries |> List.map (fun (h, link) -> el "li" [ attr "data-tx-level" (string h.Level) ] [ el "a" [ attr "href" link ] [ text h.Text ] ])) ] ] ]

let private prevNext (ctx: ReportCtx) (id: string) =
    let previous, next = previousAndNext ctx.Publication id

    let link (label: string) (rel: string) (o: Occurrence option) =
        o
        |> Option.map (fun o ->
            let title, _ = displayTitle o
            el "a" [ cls ("tx-pager__" + rel); attr "href" (individualHref ctx o.Entry.Id None); attr "rel" rel ] [ el "span" [ cls "tx-pager__label" ] [ text label ]; el "span" [ cls "tx-pager__title" ] [ text title ] ])
        |> Option.toList

    el "nav" [ cls "tx-pager tx-chrome"; attr "aria-label" "Previous and next document" ] (link "Previous" "prev" previous @ link "Next" "next" next)

// ---------------------------------------------------------------------------
// Report views

let private reportLayout (ctx: ReportCtx) (currentId: string option) (main: Node list) (aside: Node list) =
    appRoot
        ctx.Publication.Brand
        "tx-report"
        [ masthead ctx
          yield! noticeBar ctx.Model
          el
              "div"
              [ cls "forma-site__main tx-body" ]
              [ el
                    "div"
                    [ cls "forma-doc tx-layout" ]
                    [ documentNav ctx currentId
                      el "main" [ cls "forma-doc__content tx-main"; attr "id" "tx-main"; attr "tabindex" "-1" ] main
                      yield! aside ] ]
          footer ctx ]

let private coverView (ctx: ReportCtx) =
    let config = ctx.Publication.Config

    let meta =
        [ config.Organization |> Option.map (fun v -> "Organization", v)
          config.Author |> Option.map (fun v -> "Author", v)
          config.Date |> Option.map (fun v -> "Report date", v) ]
        |> List.choose id

    let toc =
        el
            "ol"
            [ cls "tx-cover__contents" ]
            (ctx.Publication.Occurrences
             |> List.map (fun o ->
                 let title, _ = displayTitle o

                 el
                     "li"
                     []
                     [ el "a" [ attr "href" (individualHref ctx o.Entry.Id None) ] [ text title ]
                       yield! stateLabel o.State |> Option.map (fun s -> [ el "span" [ cls "tx-nav__state" ] [ text s ] ]) |> Option.defaultValue [] ]))

    reportLayout
        ctx
        None
        [ el
              "section"
              [ cls "tx-cover"; attr "aria-labelledby" "tx-cover-title" ]
              [ if outputLabel ctx None <> "" then
                    el "p" [ cls "forma-eyebrow tx-cover__kicker" ] [ text (outputLabel ctx None) ]
                el "h1" [ attr "id" "tx-cover-title" ] [ text config.Title ]
                yield! config.Subtitle |> Option.map (fun s -> [ el "p" [ cls "tx-cover__subtitle" ] [ text s ] ]) |> Option.defaultValue []
                yield! config.Description |> Option.map (fun s -> [ el "p" [ cls "tx-cover__description" ] [ text s ] ]) |> Option.defaultValue []
                if not meta.IsEmpty then
                    el "dl" [ cls "forma-key-value-list tx-cover__meta" ] (meta |> List.map (fun (k, v) -> el "div" [] [ el "dt" [] [ text k ]; el "dd" [] [ text v ] ]))
                el "p" [ cls "tx-cover__revision" ] (revisionLink ctx)
                coverage ctx
                el
                    "div"
                    [ cls "tx-cover__actions" ]
                    [ yield!
                          ctx.Publication.Occurrences
                          |> List.tryHead
                          |> Option.map (fun o -> [ linkButton (individualHref ctx o.Entry.Id None) "" "Start reading" ])
                          |> Option.defaultValue []
                      if config.Presentation.CombinedView then
                          el "a" [ cls "forma-button"; attr "href" (href ctx (View.Combined None)); attr "data-forma-variant" "secondary" ] [ text "Read complete report" ]
                      if config.Print.Enabled then
                          el "a" [ cls "forma-button"; attr "href" (href ctx (View.Print PrintScope.All)); attr "data-forma-variant" "secondary" ] [ text "Print or save as PDF" ] ]
                el "h2" [] [ text "Contents" ]
                toc ] ]
        []

let private documentView (ctx: ReportCtx) (id: string) =
    match tryOccurrence ctx.Publication id with
    | None ->
        reportLayout ctx None [ alert "danger" "Document not in this report" [ el "p" [] [ text $"This report has no document '{id}'." ]; el "a" [ attr "href" (href ctx View.Cover) ] [ text "Go to the report overview" ] ] ] []
    | Some o ->
        let title, _ = displayTitle o
        let rctx = renderContext ctx o Render.Mode.Screen 0 (individualHref ctx)

        let body, aside =
            match o.State with
            | DocState.Loaded doc -> diagnosticsPanel doc @ [ el "article" [ cls "forma-prose tx-article"; attr "aria-label" title ] (Render.documentBody rctx doc) ], outlineNav ctx o doc
            | _ -> docStatePanel ctx o, []

        reportLayout
            ctx
            (Some id)
            [ el "p" [ cls "forma-eyebrow tx-doc-kicker" ] [ text $"Document {o.Ordinal} of {ctx.Publication.Occurrences.Length}" ]
              sourceLine ctx o
              yield! body
              prevNext ctx id ]
            aside

let private combinedToc (ctx: ReportCtx) =
    el
        "nav"
        [ cls "tx-combined-toc"; attr "aria-labelledby" "tx-combined-toc-title" ]
        [ el "h2" [ attr "id" "tx-combined-toc-title" ] [ text "Contents" ]
          el
              "ol"
              []
              (ctx.Publication.Occurrences
               |> List.map (fun o ->
                   let title, _ = displayTitle o

                   let sub =
                       match o.State with
                       | DocState.Loaded doc ->
                           doc.Headings
                           |> List.filter (fun h -> h.Level = 2)
                           |> List.map (fun h -> el "li" [] [ el "a" [ attr "href" (combinedHref ctx o.Entry.Id (Some h.Anchor)) ] [ text h.Text ] ])
                       | _ -> []

                   el
                       "li"
                       []
                       [ el "a" [ attr "href" (combinedHref ctx o.Entry.Id None) ] [ text title ]
                         yield! stateLabel o.State |> Option.map (fun s -> [ el "span" [ cls "tx-nav__state" ] [ text s ] ]) |> Option.defaultValue []
                         if not sub.IsEmpty then el "ol" [] sub ])) ]

let private combinedView (ctx: ReportCtx) =
    let config = ctx.Publication.Config

    let section (o: Occurrence) =
        let title, _ = displayTitle o
        let rctx = renderContext ctx o Render.Mode.Screen 1 (combinedHref ctx)

        el
            "section"
            [ cls "tx-combined-section"; attr "id" (Ids.document o.Entry.Id); attr "aria-label" title; attr "data-tx-occurrence" o.Entry.Id ]
            [ el
                  "header"
                  [ cls "tx-boundary" ]
                  [ el "p" [ cls "forma-eyebrow" ] [ text $"Document {o.Ordinal} of {ctx.Publication.Occurrences.Length} · {title}" ]
                    sourceLine ctx o ]
              match o.State with
              | DocState.Loaded doc -> el "div" [ cls "forma-prose tx-article" ] (Render.documentBody rctx doc)
              | _ -> el "div" [] (docStatePanel ctx o) ]

    reportLayout
        ctx
        None
        [ el
              "header"
              [ cls "tx-combined-head" ]
              [ el "p" [ cls "forma-eyebrow" ] [ text (outputLabel ctx (Some "Complete report")) ]
                el "h1" [] [ text config.Title ]
                yield! config.Subtitle |> Option.map (fun s -> [ el "p" [ cls "tx-cover__subtitle" ] [ text s ] ]) |> Option.defaultValue []
                el "p" [ cls "tx-cover__revision" ] (revisionLink ctx)
                coverage ctx ]
          if config.Presentation.TableOfContents then combinedToc ctx
          yield! ctx.Publication.Occurrences |> List.map section ]
        []

// ---------------------------------------------------------------------------
// Print (Folio)

let private printDocument (ctx: ReportCtx) (chosen: Occurrence list) (scopeLabel: string) (incomplete: bool) =
    let config = ctx.Publication.Config
    let printHref id anchor = "#" + (match anchor with Some a -> Ids.heading id a | None -> Ids.document id)

    let own = outputIdentity ctx

    let incompleteWords =
        "INCOMPLETE OUTPUT: one or more selected documents or required assets could not be loaded. "
        + (if config.Print.PreserveSourceReferences then "See the source register at the end of this document." else "Each one is marked where it would have appeared.")

    let pageType (o: Occurrence) =
        loadedDocument o |> Option.map (fun d -> (Markdown.pagePresentation d).PageType)
    let authoredCover = chosen |> List.tryHead |> Option.filter (fun o -> pageType o = Some "cover")
    let contentDocuments = chosen |> List.filter (fun o -> authoredCover |> Option.forall (fun cover -> cover.Entry.Id <> o.Entry.Id))
    let dividerContents = contentDocuments |> List.filter (fun o -> List.contains (pageType o) [ Some "section_divider"; Some "back_page" ])
    let tocDocuments =
        if incomplete || dividerContents.IsEmpty then contentDocuments else dividerContents

    let authoredTitlePage (o: Occurrence) =
        let rctx = renderContext ctx o Render.Mode.Print 0 printHref
        el "ef-print-title-page" [ cls "tx-print-authored-cover"; attr "id" (Ids.document o.Entry.Id); attr "data-tx-occurrence" o.Entry.Id ]
            [ match o.State with
              | DocState.Loaded doc -> yield! Render.documentBody rctx doc
              | _ -> ()
              if incomplete then el "p" [ cls "tx-print-incomplete" ] [ text incompleteWords ] ]

    let titlePage =
        el
            "ef-print-title-page"
            [ cls "tx-print-cover" ]
            [ if own.LogoUrl.IsSome || own.Heading.IsSome then
                  el
                      "div"
                      [ cls "tx-print-cover__identity" ]
                      [ yield! own.LogoUrl |> Option.map (fun m -> [ el "img" [ cls (if own.OwnLogo then "tx-print-cover__logo" else "tx-identity__mark"); attr "src" m; attr "alt" "" ] [] ]) |> Option.defaultValue []
                        yield! own.Heading |> Option.map (fun name -> [ el "span" [ cls "tx-identity__name" ] [ text name ] ]) |> Option.defaultValue []
                        yield! own.Tagline |> Option.map (fun words -> [ el "span" [ cls "tx-identity__descriptor" ] [ text words ] ]) |> Option.defaultValue [] ]
              el "h1" [] [ text config.Title ]
              yield! config.Subtitle |> Option.map (fun s -> [ el "p" [ cls "tx-print-cover__subtitle" ] [ text s ] ]) |> Option.defaultValue []
              el
                  "dl"
                  [ cls "tx-print-cover__meta" ]
                  ([ config.Organization |> Option.map (fun v -> "Organization", v)
                     config.Author |> Option.map (fun v -> "Author", v)
                     config.Date |> Option.map (fun v -> "Report date", v)
                     Some("Contents", scopeLabel)
                     (if config.Print.PreserveSourceReferences then Some("Source revision", revisionText ctx) else None) ]
                   |> List.choose id
                   |> List.collect (fun (k, v) -> [ el "dt" [] [ text k ]; el "dd" [] [ text v ] ]))
              if incomplete then
                  el "p" [ cls "tx-print-incomplete" ] [ text incompleteWords ]
              // The footer line belongs to the pages after the cover; the
              // cover carries it only when the project file asks (TXT-130).
              if config.Print.FooterOnCover then
                  yield! own.FootLine |> Option.map (fun t -> [ el "ef-print-footer" [] [ el "span" [ attr "slot" "left" ] [ text t ] ] ]) |> Option.defaultValue [] ]

    let toc =
        el
            "ef-print-toc"
            []
            [ el "h2" [] [ text "Contents" ]
              el
                  "ol"
                  []
                  (tocDocuments
                   |> List.map (fun o ->
                       let title, _ = displayTitle o
                       el "li" [] [ el "a" [ attr "href" (printHref o.Entry.Id None) ] [ text title ] ])) ]

    let section (o: Occurrence) =
        let title, _ = displayTitle o
        let rctx = renderContext ctx o Render.Mode.Print 1 printHref

        el
            "ef-print-section"
            ([ attr "break-before" "page"; attr "id" (Ids.document o.Entry.Id); attr "data-tx-occurrence" o.Entry.Id ]
             @ (if pageType o = Some "section_divider" then [ cls "tx-print-divider-page" ] else []))
            [ // A printed document starts with its own title. The "Document n
              // of N" counter is a screen aid and is not printed (TXT-128).
              if config.Print.PreserveSourceReferences && pageType o <> Some "section_divider" then
                  el "header" [ cls "tx-boundary" ] [ el "p" [ cls "tx-source-line" ] [ text $"Source: {o.Entry.Path}" ] ]
              match o.State with
              | DocState.Loaded doc ->
                  // Two columns are for running text: a narrative page takes its
                  // own `columns`, else the report's `print.columns`.
                  let meta = Markdown.pagePresentation doc
                  let columns =
                      if meta.PageType = "narrative" && (meta.Columns |> Option.defaultValue config.Print.Columns) = 2 then [ attr "data-tx-columns" "2" ] else []
                  el "div" (cls "tx-article" :: columns) (Render.documentBody rctx doc)
              | _ -> el "p" [ cls "tx-print-incomplete" ] [ text $"""NOT INCLUDED: {title} could not be loaded ({stateLabel o.State |> Option.defaultValue "unknown"}). Nothing has been substituted.""" ] ]

    let register =
        el
            "ef-print-section"
            [ attr "break-before" "page"; cls "tx-print-register" ]
            [ el "h2" [] [ text "Source register" ]
              el "p" [] [ text "Generated by Textus from the report configuration. Each document is reproduced from the source file named below, at the stated revision." ]
              el
                  "ef-print-table"
                  []
                  [ el
                        "table"
                        []
                        [ el "thead" [] [ el "tr" [] [ el "th" [ attr "scope" "col" ] [ text "#" ]; el "th" [ attr "scope" "col" ] [ text "Document" ]; el "th" [ attr "scope" "col" ] [ text "Source file" ]; el "th" [ attr "scope" "col" ] [ text "State" ] ] ]
                          el
                              "tbody"
                              []
                              (chosen
                               |> List.map (fun o ->
                                   let title, _ = displayTitle o
                                   el "tr" [] [ el "td" [] [ text (string o.Ordinal) ]; el "td" [] [ text title ]; el "td" [] [ el "code" [] [ text o.Entry.Path ] ]; el "td" [] [ text (stateLabel o.State |> Option.defaultValue "included") ] ])) ] ]
              el "p" [] [ text (revisionText ctx) ]
              yield! ctx.Summary.RevisionNote |> Option.map (fun n -> [ el "p" [] [ text n ] ]) |> Option.defaultValue []
              el "p" [ cls "tx-print-versions" ] [ text $"Textus {versions.Textus} · Forma {versions.Forma} · Folio {versions.Folio} · parser {versions.Parser}. Page numbers appear only where the browser supports CSS page-margin boxes." ] ]

    el
        "ef-print-document"
        ([ cls "tx-print"; attr "data-tx-print-scope" scopeLabel ] @ (if incomplete then [ attr "data-tx-incomplete" "true" ] else []))
        [ match authoredCover with
          | Some o -> authoredTitlePage o
          | None when config.Print.CoverPage -> titlePage
          | None -> ()
          if config.Print.TableOfContents && contentDocuments.Length > 1 then toc
          yield! contentDocuments |> List.map section
          if config.Print.PreserveSourceReferences then register ]

let private printView (ctx: ReportCtx) (scope: PrintScope) =
    let all = ctx.Publication.Occurrences
    let config = ctx.Publication.Config

    let chosen, label =
        match scope with
        | PrintScope.All -> all, "Complete report"
        | PrintScope.Document id ->
            let found = all |> List.filter (fun o -> o.Entry.Id = id)
            found, (found |> List.tryHead |> Option.map (fun o -> "Document: " + fst (displayTitle o)) |> Option.defaultValue "Document not found")
        | PrintScope.Selected ids -> all |> List.filter (fun o -> List.contains o.Entry.Id ids), "Selected documents"

    let ids = chosen |> List.map _.Entry.Id
    let loaded = Validation.printReadyFor ctx.Publication ids
    let waiting = chosen |> List.exists (fun o -> match o.State with DocState.Pending | DocState.Loading -> true | _ -> false)

    // A partial print is held to the same standard as the complete report:
    // a missing required asset that a chosen document references blocks it.
    let missingForChosen =
        if scope = PrintScope.All then [] else Validation.missingRequiredAssetsFor ctx.Publication ids

    let blockedByAssets =
        loaded && ((scope = PrintScope.All && not ctx.Summary.PrintReady) || not missingForChosen.IsEmpty)

    // Print waits for the report's styling as it waits for its content: a
    // themed report is not printed in its brand's built-in styling merely
    // because the theme had not arrived yet (TXT-113).
    let themeState =
        themeKeyOf ctx.Model |> Option.map (fun key -> key, ctx.Model.Theme |> Option.filter (fun (t: ThemeState) -> t.Key = key))

    let stylingPending =
        match themeState with
        | Some (_, None) -> true
        | Some (_, Some t) ->
            match t.Status, t.Applied with
            | ThemeStatus.Checking, None -> true
            | _ -> false
        | None -> false

    // When the theme could not be used, print says which styling it has.
    let stylingNotice =
        let shortSha (sha: string) = if sha.Length > 7 then sha.Substring(0, 7) else sha
        let notice (words: string) = [ el "p" [ cls "tx-print-styling"; attr "data-tx-print-styling" "fallback"; attr "role" "status" ] [ text words ] ]

        match themeState with
        | Some (key, Some t) ->
            match t.Status, t.Applied with
            | (ThemeStatus.Invalid _ | ThemeStatus.Unavailable _), None -> notice $"Theme '{key}' could not be applied. This print uses the built-in styling of the brand."
            | (ThemeStatus.Invalid _ | ThemeStatus.Unavailable _), Some applied -> notice $"The latest version of theme '{key}' could not be applied. This print uses the last valid styling, revision {shortSha applied.Sha}."
            | _ -> []
        | _ -> []

    let ready = loaded && not blockedByAssets && not chosen.IsEmpty && not stylingPending
    let policyAllows = ctx.Publication.Config.Print.Incomplete = IncompletePolicy.AllowLabelled
    let accepted = ctx.Model.AcceptIncomplete
    let canPrint = ready || (accepted && not waiting && not stylingPending && not chosen.IsEmpty)
    let incomplete = not ready

    let readiness =
        if not ctx.Publication.Config.Print.Enabled then
            alert "attention" "Printing is disabled for this report" []
        elif chosen.IsEmpty then
            alert "attention" "No documents selected" [ el "p" [] [ text "Choose at least one document below." ] ]
        elif waiting then
            status $"Preparing print: {chosen |> List.filter (fun o -> match o.State with DocState.Loaded _ -> true | _ -> false) |> List.length} of {chosen.Length} documents loaded..."
        elif stylingPending then
            status "Preparing print: reading the report's styling..."
        elif ready then
            el "p" [ cls "tx-print-ready"; attr "role" "status" ] [ text $"Ready to print: {chosen.Length} document(s), all content loaded." ]
        else
            let reasons =
                [ yield! chosen |> List.choose (fun o -> match o.State with DocState.Loaded _ -> None | _ -> Some $"""{fst (displayTitle o)}: {stateLabel o.State |> Option.defaultValue "unavailable"}""")
                  if blockedByAssets && scope = PrintScope.All then yield! (ctx.Summary.MissingAssets |> List.map _.Message)
                  yield! missingForChosen |> List.map (fun path -> $"Asset '{path}' is missing at this revision.") ]

            alert
                "danger"
                "Formal print is blocked: content is missing"
                [ el "ul" [] (reasons |> List.map (fun r -> el "li" [] [ text r ]))
                  if accepted then
                      el "p" [] [ text "You accepted incomplete output. It will be clearly labelled as incomplete." ]
                  else
                      el
                          "p"
                          []
                          [ text (if policyAllows then "You may print anyway; the output will be labelled incomplete. " else "This report's policy blocks incomplete output by default. You may still produce a draft that is clearly labelled incomplete. ")
                            button "accept-incomplete" "" "" [ attr "data-forma-variant" "secondary" ] "Print anyway, labelled incomplete" ] ]

    let picker =
        match scope with
        | PrintScope.Selected picks ->
            [ el
                  "fieldset"
                  [ cls "tx-print-picker" ]
                  [ el "legend" [] [ text "Documents to print" ]
                    yield!
                        all
                        |> List.map (fun o ->
                            let id = $"pick-{o.Entry.Id}"

                            el
                                "div"
                                [ cls "forma-checkbox" ]
                                [ el "input" ([ attr "type" "checkbox"; attr "id" id ] @ onActivate "print-pick" o.Entry.Id @ (if List.contains o.Entry.Id picks then [ attr "checked" "" ] else [])) []
                                  el "label" [ attr "for" id ] [ text (fst (displayTitle o)) ] ]) ] ]
        | _ -> []

    let scopeLinks =
        el
            "nav"
            [ cls "tx-print-scopes"; attr "aria-label" "Print scope" ]
            [ el "a" ([ attr "href" (href ctx (View.Print PrintScope.All)) ] @ (if scope = PrintScope.All then [ attr "aria-current" "page" ] else [])) [ text "Complete report" ]
              el "a" ([ attr "href" (href ctx (View.Print(PrintScope.Selected(match scope with PrintScope.Selected p -> p | PrintScope.Document d -> [ d ] | PrintScope.All -> ids)))) ] @ (match scope with PrintScope.Selected _ -> [ attr "aria-current" "page" ] | _ -> [])) [ text "Selected documents" ]
              yield!
                  all
                  |> List.tryFind (fun o -> scope = PrintScope.Document o.Entry.Id)
                  |> Option.map (fun o -> [ el "a" [ attr "href" (href ctx (View.Print(PrintScope.Document o.Entry.Id))); attr "aria-current" "page" ] [ text ("This document: " + fst (displayTitle o)) ] ])
                  |> Option.defaultValue [] ]

    appRoot
        ctx.Publication.Brand
        (if canPrint then "tx-print-view" else "tx-print-view tx-print-blocked")
        [ el
              "div"
              [ cls "tx-print-toolbar tx-chrome" ]
              [ identity (if ctx.Publication.Brand.Id = Brand.textus.Id then Brand.textus.Descriptor else $"{ctx.Publication.Brand.Name} · {ctx.Publication.Brand.Descriptor}")
                el "h1" [ cls "tx-print-toolbar__title" ] [ text $"Print: {label}" ]
                scopeLinks
                yield! picker
                readiness
                yield! stylingNotice
                el
                    "div"
                    [ cls "tx-print-toolbar__actions" ]
                    [ button "print" "" "" ([ attr "data-forma-variant" "primary" ] @ (if canPrint then [] else [ attr "disabled" ""; attr "aria-disabled" "true" ])) "Print or save as PDF"
                      el "a" [ cls "forma-button"; attr "href" (href ctx View.Cover); attr "data-forma-variant" "tertiary" ] [ text "Back to report" ] ]
                el "p" [ cls "tx-print-capability" ] [ text "Uses your browser's print dialog (choose \"Save as PDF\" to create a file). Pagination is the browser's; page numbers print where CSS page-margin boxes are supported (Chromium-based browsers)." ] ]
          el
              "main"
              [ cls "tx-print-stage"; attr "id" "tx-main"; attr "tabindex" "-1"; attr "aria-label" "Print preview" ]
              [ // Shown only when the browser prints while printing is blocked
                // (for example from the browser menu): nothing incomplete is
                // printed unlabelled.
                el "p" [ cls "tx-print-blocked-note" ] [ text $"Printing of \"{config.Title}\" is blocked because content is still loading or missing. Open the report in Textus to see what is unavailable." ]
                printDocument ctx chosen label incomplete ] ]

// ---------------------------------------------------------------------------
// Status / validation

/// Styling is reported apart from content: its own source, revision, last
/// check and outcome, and its own refresh (TXT-112, TXT-113).
let private stylingSection (ctx: ReportCtx) =
    let shortSha (sha: string) = if sha.Length > 7 then sha.Substring(0, 7) else sha
    let paragraph (name: string) (words: string) = el "p" [ attr "data-tx-styling" name ] [ text words ]

    let sourceWords (key: string) =
        match themeLocation ctx.Model key with
        | Ok source when Theme.isProjectFile key -> $"Styling file: {source.Path} in {source.Owner}/{source.Repository}, named by the report's project file."
        | Ok source -> $"Theme source: {source.Owner}/{source.Repository}, file {source.Path}."
        | Error _ -> "The styling has no source that can be read."

    let body =
        match themeKeyOf ctx.Model, ctx.Model.Theme with
        | Some key, Some theme when theme.Key = key ->
            let applied =
                match theme.Applied with
                | Some a -> $"Theme '{key}' at styling revision {shortSha a.Sha}: {a.Declarations.Length} token(s), applied {a.AppliedAt}."
                | None -> $"Theme '{key}' is not applied. The built-in styling of the brand is shown."

            let outcome, problems =
                match theme.Status, theme.Applied with
                | ThemeStatus.Checking, _ -> "Checking the theme source...", []
                | ThemeStatus.Current, _ -> "The styling is current.", []
                | ThemeStatus.Changed, _ -> "Newer styling was found and applied.", []
                | ThemeStatus.Unchanged, _ -> "The styling has not changed.", []
                | ThemeStatus.Invalid diagnostics, Some _ -> "The newer theme is not valid and was not applied. The last valid styling is still shown.", diagnostics |> List.map _.Message
                | ThemeStatus.Invalid diagnostics, None -> "The theme is not valid and was not applied.", diagnostics |> List.map _.Message
                | ThemeStatus.Unavailable failure, Some _ -> $"The theme source could not be read ({Provider.describe failure}). The last valid styling is still shown.", []
                | ThemeStatus.Unavailable failure, None -> $"The theme source could not be read ({Provider.describe failure}).", []

            let statusName =
                match theme.Status with
                | ThemeStatus.Checking -> "checking"
                | ThemeStatus.Current -> "current"
                | ThemeStatus.Changed -> "changed"
                | ThemeStatus.Unchanged -> "unchanged"
                | ThemeStatus.Invalid _ -> "invalid"
                | ThemeStatus.Unavailable _ -> "unavailable"

            [ paragraph "revision" applied
              el "p" [ attr "data-tx-styling" "status"; attr "data-tx-styling-status" statusName; attr "role" "status" ] [ text outcome ] ]
            @ (if problems.IsEmpty then [] else [ el "ul" [ attr "data-tx-styling" "problems" ] (problems |> List.map (fun p -> el "li" [] [ text p ])) ])
            @ [ paragraph "checked" (theme.CheckedAt |> Option.map (fun t -> $"Styling last checked {t}.") |> Option.defaultValue "Styling has not been checked yet.")
                paragraph "source" $"{sourceWords key} Content and styling are checked separately; getting the latest styling does not re-read any document."
                button "refresh-theme" "" "" [ attr "data-forma-variant" "secondary" ] "Get latest styling"
                button "refresh-all" "" "" [ attr "data-forma-variant" "secondary" ] "Get latest all" ]
        | Some key, _ -> [ paragraph "status" $"Reading theme '{key}'..." ]
        | None, _ ->
            [ paragraph "status" "This report uses the built-in styling of its brand. An approved theme is named after the brand, for example brand: helix-note@theme-key. A report can also name a styling file of its own in its project file: theme: branding/variables.css." ]

    el "section" [ cls "tx-status-group"; attr "id" "tx-styling" ] (el "h2" [] [ text "Styling" ] :: body)

let private statusView (ctx: ReportCtx) =
    let s = ctx.Summary

    let group (title: string) (problems: Validation.Problem list) =
        el
            "section"
            [ cls "tx-status-group"; attr "data-tx-count" (string problems.Length) ]
            [ el "h2" [] [ text $"{title} ({problems.Length})" ]
              if problems.IsEmpty then
                  el "p" [ cls "tx-status-none" ] [ text "None." ]
              else
                  el
                      "ul"
                      []
                      (problems
                       |> List.map (fun p ->
                           el
                               "li"
                               []
                               [ yield! p.Occurrence |> Option.map (fun o -> [ el "a" [ attr "href" (individualHref ctx o None) ] [ text o ]; text ": " ]) |> Option.defaultValue []
                                 text p.Message
                                 yield! p.Line |> Option.map (fun l -> [ text $" (line {l})" ]) |> Option.defaultValue [] ])) ]

    let config =
        ctx.Publication.ConfigDiagnostics
        |> List.map (fun d -> ({ Occurrence = None; Path = d.Path; Line = d.Line; Message = d.Message }: Validation.Problem))

    let readiness =
        if s.PrintReady then
            el "p" [ cls "tx-status-verdict"; attr "data-tx-verdict" "ready" ] [ text "Ready for formal print: every selected document and required asset is present." ]
        else
            el "p" [ cls "tx-status-verdict"; attr "data-tx-verdict" "draft" ] [ text "Draft only: formal print and snapshots are blocked until the problems below are resolved, or incomplete output is explicitly accepted." ]

    reportLayout
        ctx
        None
        [ el "h1" [] [ text "Report status and sources" ]
          el "dl" [ cls "forma-key-value-list tx-status-counts" ] [ el "dt" [] [ text "Selected documents" ]; el "dd" [] [ text (string s.Selected) ]; el "dt" [] [ text "Loaded" ]; el "dd" [] [ text (string s.Loaded) ]; el "dt" [] [ text "Still loading" ]; el "dd" [] [ text (string s.Pending) ]; el "dt" [] [ text "Excluded by configuration" ]; el "dd" [] [ text (string ctx.Publication.Excluded.Length) ]; el "dt" [] [ text "Brand" ]; el "dd" [] [ text ctx.Publication.Brand.Id ] ]
          readiness
          el "p" [] (revisionLink ctx @ (s.RevisionNote |> Option.map (fun n -> [ text (" - " + n) ]) |> Option.defaultValue []))
          group "Documents that could not be loaded" s.Failed
          group "Missing documents" s.MissingDocuments
          group "Missing assets" s.MissingAssets
          group "Assets not verified" s.UnverifiedAssets
          group "Broken or unresolved references" s.BrokenReferences
          group "Parsing errors" s.ParseErrors
          group "Unsupported content shown as source" s.Unsupported
          group "Configuration and branding" config
          el
              "section"
              [ cls "tx-status-group" ]
              [ el "h2" [] [ text "Snapshot manifest" ]
                el "p" [] [ text "Records the exact sources, revision, configuration and versions behind this view. It does not claim more than the recorded identities support." ]
                yield!
                    snapshotHref ctx
                    |> Option.map (fun href ->
                        [ el
                              "p"
                              [ cls "tx-snapshot-link" ]
                              [ el "a" [ attr "href" href ] [ text "Open this revision as a fixed snapshot" ]
                                text " - a separate address that keeps showing exactly this revision, in this order, when the source moves on. It stays available only as long as GitHub keeps that commit." ] ])
                    |> Option.defaultValue []
                button "copy-snapshot" "" "" [ attr "data-forma-variant" "secondary" ] "Copy manifest"
                el "pre" [ cls "tx-manifest"; attr "tabindex" "0"; attr "aria-label" "Snapshot manifest" ] [ el "code" [] [ text (snapshotText ctx.Model |> Option.defaultValue "") ] ] ]
          stylingSection ctx
          el
              "section"
              [ cls "tx-status-group"; attr "id" "tx-configuration" ]
              [ el "h2" [] [ text "Keep this report" ]
                el
                    "p"
                    []
                    [ text "This is the complete definition of the report: its documents, their order, titles, brand and print settings. To keep it, save this text as a file named " 
                      el "code" [] [ text "textus.report.yaml" ]
                      text " beside the documents in the repository; anyone can then open the report from that file, and it follows the documents as they change. It holds no passwords or tokens." ]
                button "copy-configuration" "" "" [ attr "data-forma-variant" "secondary" ] "Copy configuration"
                el "pre" [ cls "tx-manifest tx-configuration"; attr "tabindex" "0"; attr "aria-label" "Report configuration" ] [ el "code" [] [ text (configurationText ctx.Model |> Option.defaultValue "") ] ] ] ]
        []

// ---------------------------------------------------------------------------
// Session-level states (before a publication exists)

/// A repository path shown relative to the folder being browsed.
// ---------------------------------------------------------------------------
// Search (TXT-019)

let private searchCoverage (coverage: Search.Coverage) =
    if Search.isComplete coverage then
        el "p" [ cls "tx-search__coverage"; attr "data-tx-search-coverage" "complete"; attr "role" "status" ] [ text $"All {coverage.Selected} documents were searched." ]
    else
        let waiting = if coverage.Loading > 0 then [ $"{coverage.Loading} still loading" ] else []
        let unavailable = if coverage.Unavailable > 0 then [ $"{coverage.Unavailable} could not be loaded" ] else []
        let detail = waiting @ unavailable |> String.concat ", "

        el
            "div"
            [ cls "tx-search__coverage"; attr "data-tx-search-coverage" "partial"; attr "role" "status" ]
            [ el "p" [] [ el "strong" [] [ text "Partial results. " ]; text $"{coverage.Searched} of {coverage.Selected} documents searched"; text (if detail = "" then "." else $" ({detail}).") ]
              if coverage.Loading > 0 then
                  el "progress" [ attr "max" $"{coverage.Selected}"; attr "value" $"{coverage.Searched}"; attr "aria-label" "Documents indexed for search" ] [] ]

let private searchView (ctx: ReportCtx) (query: string) =
    let results = Search.run ctx.Publication ctx.Session.Index query
    let titles = ctx.Publication.Occurrences |> List.map (fun o -> o.Entry.Id, (fst (displayTitle o), o.Ordinal)) |> Map.ofList

    let form =
        el
            "form"
            ([ cls "forma-search tx-search__form"; attr "role" "search"; attr "aria-label" "Search this report" ] @ onActivate "search-submit" "")
            [ el "label" [ cls "forma-search__label"; attr "for" "tx-search-query" ] [ text "Search the documents of this report" ]
              el
                  "div"
                  [ cls "forma-search__control" ]
                  [ el "input" [ attr "id" "tx-search-query"; attr "name" "q"; attr "type" "search"; attr "autocomplete" "off"; attr "spellcheck" "false"; attr "value" results.Query; attr "placeholder" "Words or a \"quoted phrase\"" ] []
                    el "button" [ attr "type" "submit"; cls "forma-button"; attr "data-forma-variant" "primary" ] [ text "Search" ] ] ]

    let hit (h: Search.Hit) =
        let title, ordinal = titles |> Map.tryFind h.Occurrence |> Option.defaultValue (h.Occurrence, 0)
        let anchor = match h.Field with Search.Field.Title -> None | _ -> h.Anchor

        let place =
            match h.Field, h.Heading with
            | Search.Field.Title, _ -> "Document title"
            | _, "" -> "Opening text"
            | _, heading -> heading

        el
            "li"
            [ cls "tx-search__hit"; attr "data-tx-occurrence" h.Occurrence ]
            [ el
                  "a"
                  [ cls "tx-search__link"; attr "href" (individualHref ctx h.Occurrence anchor) ]
                  [ el "span" [ cls "tx-search__place" ] [ text place ]
                    el "span" [ cls "tx-search__document" ] [ text $"{ordinal}. {title}" ] ]
              el "p" [ cls "tx-search__snippet" ] (h.Snippet |> List.map (fun s -> if s.Match then el "mark" [] [ text s.Text ] else text s.Text)) ]

    let outcome =
        match results.Terms, results.Hits with
        | [], _ -> [ el "p" [ cls "tx-search__hint" ] [ text "Enter one or more words. Every word must appear in the same section; put a phrase in double quotes to match it exactly. Titles, headings, text, tables, code and footnotes are searched." ] ]
        | _, [] ->
            [ el "p" [ cls "tx-search__count"; attr "role" "status" ] [ text $"No matches for \"{results.Query}\" in the {results.Coverage.Searched} documents searched." ] ]
        | _, hits ->
            [ el
                  "p"
                  [ cls "tx-search__count"; attr "role" "status" ]
                  [ text (
                        if results.Total > hits.Length then $"Showing the first {hits.Length} of {results.Total} matches for \"{results.Query}\"."
                        elif results.Total = 1 then $"1 match for \"{results.Query}\"."
                        else $"{results.Total} matches for \"{results.Query}\"."
                    ) ]
              el "ol" [ cls "tx-search__results" ] (hits |> List.map hit) ]

    reportLayout
        ctx
        None
        [ el "h1" [] [ text "Search" ]
          form
          yield! (if results.Terms.IsEmpty && Search.isComplete results.Coverage then [] else [ searchCoverage results.Coverage ])
          yield! outcome ]
        []

let private relativeTo (folder: string) (path: string) =
    if folder <> "" && path.StartsWith(folder + "/") then path.Substring(folder.Length + 1) else path

let private plainPage (brand: Brand.BrandProfile) (title: string) (body: Node list) =
    appRoot
        brand
        "tx-plain"
        [ el "header" [ cls "forma-site-header tx-chrome" ] [ el "div" [ cls "forma-site-header__inner" ] [ identity Brand.textus.Descriptor ] ]
          el "main" [ cls "tx-plain__main"; attr "id" "tx-main"; attr "tabindex" "-1" ] (el "h1" [] [ text title ] :: body) ]

/// GitHub answers "not found" for a private repository read without access,
/// so the reader is told what to do rather than left to guess.
let private privateHint (model: Model) (failure: Provider.FetchFailure) =
    match failure, model.Token with
    | (Provider.FetchFailure.NotFound | Provider.FetchFailure.Forbidden), None ->
        [ el "p" [ attr "data-tx-private-hint" "no-token" ] [ text "If this is a private repository, enter a GitHub token on the opening page, then open the address again. A token is forgotten whenever the tab is reloaded." ] ]
    | (Provider.FetchFailure.NotFound | Provider.FetchFailure.Forbidden), Some _ ->
        [ el "p" [ attr "data-tx-private-hint" "no-access" ] [ text "The token in use does not give read access to this repository. Check that the token includes it with read-only Contents access." ] ]
    | Provider.FetchFailure.Unauthorized, Some _ ->
        [ el "p" [ attr "data-tx-private-hint" "rejected" ] [ text "GitHub rejected the token in use. It may have expired or been revoked. Forget it on the opening page and enter a current one." ] ]
    | _ -> []

let private sessionState (model: Model) (session: Session) =
    let retry = button "retry" "" "" [] "Try again"

    let directory =
        match session.Source with
        | Source.GitHubDirectory _ -> true
        | _ -> false

    let another = el "p" [] [ el "a" [ attr "href" "#/" ] [ text "Open another address" ] ]

    match session.Sha, session.Config with
    | Remote.Ready _, Remote.Failed failure when directory ->
        plainPage Brand.textus "The directory could not be read" [ alert "danger" "Directory unavailable" [ el "p" [] [ text $"GitHub reports that the directory is {Provider.describe failure}. Check the address, the branch and the spelling of the path." ]; yield! privateHint model failure; retry ]; another ]
    | _, Remote.Ready (Error errors, _) when directory ->
        plainPage
            Brand.textus
            "There is nothing to publish here"
            [ alert "warning" "No documents" [ el "ul" [] (errors |> List.map (fun d -> el "li" [] [ text d.Message ])) ]
              el "p" [] [ text "A report is made from the Markdown files (.md or .markdown) in the directory and its subdirectories. Add one to the repository, or open a different directory. No Textus deployment is needed." ]
              another ]
    | Remote.Failed failure, _ ->
        plainPage Brand.textus "The report source could not be reached" [ alert "danger" "Source revision could not be resolved" [ el "p" [] [ text $"The provider reports that the source is {Provider.describe failure}." ]; yield! privateHint model failure; retry ]; el "p" [] [ el "a" [ attr "href" "#/" ] [ text "Open a different report" ] ] ]
    | _, Remote.Failed failure ->
        plainPage Brand.textus "The report configuration could not be loaded" [ alert "danger" "Configuration unavailable" [ el "p" [] [ text $"The configuration file is {Provider.describe failure}." ]; retry ] ]
    | _, Remote.Ready (Error errors, _) ->
        plainPage
            Brand.textus
            "The report configuration is not valid"
            [ alert "danger" "Configuration errors" [ el "ul" [] (errors |> List.map (fun d -> el "li" [] [ text d.Message ])) ]
              el "p" [] [ text "Nothing is displayed until the configuration is corrected in the source repository. No Textus deployment is needed after correcting it." ] ]
    | _ ->
        let phase =
            match session.Sha with
            | Remote.Pending -> "Resolving the source revision..."
            | _ when directory -> "Reading the directory..."
            | _ -> "Loading the report configuration..."

        el "div" [ cls "tx-app tx-plain"; attr "id" "tx-top"; attr "tabindex" "-1" ] [ el "main" [ cls "tx-plain__main"; attr "id" "tx-main" ] [ status phase ] ]

// ---------------------------------------------------------------------------
// Home and source selection

/// Entering, and forgetting, the reader's own GitHub token. The token is
/// never projected: once accepted the field is replaced by a notice.
let private tokenSection (model: Model) =
    let body =
        match model.Token with
        | Some _ ->
            [ el
                  "div"
                  [ cls "tx-token"; attr "data-tx-token" "set"; attr "role" "status" ]
                  [ el "p" [] [ text "A GitHub token is in use in this tab. It is sent only to GitHub's API, and it is forgotten when the tab is closed or reloaded." ]
                    button "token-forget" "" "" [ attr "data-forma-variant" "secondary" ] "Forget token" ] ]
        | None ->
            [ el
                  "form"
                  ([ cls "forma-form tx-token"; attr "data-tx-token" "unset"; attr "aria-label" "Use a GitHub token"; attr "autocomplete" "off" ] @ onActivate "token-set" "")
                  [ el
                        "div"
                        [ cls "forma-form-row" ]
                        [ el "label" [ attr "for" "tx-token" ] [ text "GitHub personal access token" ]
                          el "input" [ attr "id" "tx-token"; attr "name" "token"; attr "type" "password"; attr "autocomplete" "off"; attr "spellcheck" "false"; attr "placeholder" "github_pat_..."; attr "required" "" ] [] ]
                    yield! model.TokenError |> Option.map (fun e -> [ el "p" [ cls "forma-validation-message"; attr "role" "alert" ] [ text e ] ]) |> Option.defaultValue []
                    el "div" [ cls "tx-home-actions" ] [ el "button" [ attr "type" "submit"; cls "forma-button"; attr "data-forma-variant" "secondary" ] [ text "Use token in this tab" ] ] ] ]

    [ el "h2" [] [ text "Private repositories" ]
      el "p" [] [ text "To read a private repository of your own, enter a fine-grained personal access token that has read-only Contents access to that repository and nothing else. Then open the repository's address above." ]
      yield! body
      el
          "p"
          [ cls "tx-fine-print" ]
          [ text "The token stays in this tab's memory only. It is never stored, never placed in an address and never sent anywhere but api.github.com. Addresses you share do not carry it, so other readers cannot open a private report with your link. Images in a private repository are read with the token and shown from memory; attachments are not offered in this mode." ] ]

let private homeView (model: Model) (baseHref: string) =
    let demo = Route.report (Source.GitHubConfig("kemiller2002", "textus", "main", "examples/helix-note-synthetic/textus.report.yaml")) View.Cover
    let demoHarbor = Route.report (Source.GitHubConfig("kemiller2002", "textus", "main", "examples/helix-note-synthetic/textus.report.harbor.yaml")) View.Cover
    ignore baseHref

    plainPage
        Brand.textus
        "Open a report"
        [ el "p" [ cls "tx-lead" ] [ text "Textus presents Markdown documents from a GitHub repository as a navigable, printable report. Documents are read at runtime and never modified." ]
          el
              "form"
              ([ cls "forma-form tx-home-form"; attr "aria-label" "Open a repository" ] @ onActivate "home-submit" "")
              [ el "div" [ cls "forma-form-row" ] [ el "label" [ attr "for" "tx-repo" ] [ text "Repository or directory address" ]; el "input" ([ attr "id" "tx-repo"; attr "name" "repo"; attr "type" "url"; attr "inputmode" "url"; attr "autocomplete" "off"; attr "spellcheck" "false"; attr "placeholder" "https://github.com/owner/repository/tree/main/reports"; attr "value" model.HomeInput; attr "required" "" ] @ onActivate "home-repo" "") [] ]
                el "div" [ cls "forma-form-row" ] [ el "label" [ attr "for" "tx-ref" ] [ text "Branch, tag or commit (optional)" ]; el "input" ([ attr "id" "tx-ref"; attr "name" "ref"; attr "type" "text"; attr "autocomplete" "off"; attr "spellcheck" "false"; attr "placeholder" "the default branch"; attr "value" model.HomeRef ] @ onActivate "home-ref" "") [] ]
                el
                    "div"
                    [ cls "forma-form-row" ]
                    [ el "label" [ attr "for" "tx-home-brand" ] [ text "Brand" ]
                      el
                          "select"
                          [ attr "id" "tx-home-brand"; attr "name" "brand" ]
                          (Brand.registry |> List.map (fun b -> el "option" ([ attr "value" b.Id ] @ (if b.Id = Brand.textus.Id then [ attr "selected" "" ] else [])) [ text b.Name ])) ]
                yield! model.HomeError |> Option.map (fun e -> [ el "p" [ cls "forma-validation-message"; attr "role" "alert" ] [ text e ] ]) |> Option.defaultValue []
                el
                    "div"
                    [ cls "tx-home-actions" ]
                    [ el "button" [ attr "type" "submit"; cls "forma-button"; attr "data-forma-variant" "primary" ] [ text "Open as a report" ]
                      button "home-choose" "" "" [ attr "data-forma-variant" "secondary" ] "Choose documents" ]
                el "p" [ cls "tx-fine-print" ] [ text "Paste the address of a repository or of a directory in it. Every Markdown document there becomes a chapter, in file-name order; nothing needs to be added to the repository. Use Choose documents to pick and order them yourself." ] ]
          el "h2" [] [ text "Demonstration reports" ]
          el "p" [] [ text "A synthetic HelixNote-shaped case report (all content fictional), read live from this project's repository:" ]
          el
              "ul"
              [ cls "tx-demo-list" ]
              [ el "li" [] [ el "a" [ attr "href" demo ] [ text "Water Damage Review - HelixNote brand" ] ]
                el "li" [] [ el "a" [ attr "href" demoHarbor ] [ text "The same report - Example Harbor brand" ] ] ]
          el "p" [ cls "tx-fine-print" ] [ text "Without a token, Textus reads only public repositories, directly from GitHub, with no credentials." ]
          yield! tokenSection model ]

let private selectView (model: Model) (browse: Browse) =
    let listingState =
        match browse.Sha, browse.Listing with
        | Remote.Failed f, _
        | _, Remote.Failed f -> [ alert "danger" "The repository could not be read" [ el "p" [] [ text $"GitHub reports that it is {Provider.describe f}." ]; el "a" [ attr "href" "#/" ] [ text "Try another repository" ] ] ]
        | Remote.Ready _, Remote.Ready listing ->
            let prefix = if browse.Path = "" then "" else browse.Path + "/"
            let markdown = listing.Entries |> List.filter (fun e -> Paths.isMarkdown e.Path) |> List.map (fun e -> prefix + e.Path)

            let configs =
                listing.Entries
                |> List.filter (fun e -> let n = Paths.fileNameOf e.Path in n.StartsWith "textus.report" && (n.EndsWith ".yaml" || n.EndsWith ".yml"))
                |> List.map (fun e -> prefix + e.Path)

            let configList =
                if configs.IsEmpty then
                    []
                else
                    [ el "h2" [] [ text "Report configurations found" ]
                      el "ul" [ cls "tx-config-list" ] (configs |> List.map (fun c -> el "li" [] [ el "a" [ attr "href" (Route.report (Source.GitHubConfig(browse.Owner, browse.Repository, browse.Ref, c)) View.Cover) ] [ text $"Open {c}" ] ])) ]

            let selectedList =
                browse.Selected
                |> List.mapi (fun i p ->
                    el
                        "li"
                        [ cls "tx-selected" ]
                        [ el "span" [ cls "tx-selected__order" ] [ text $"{i + 1}." ]
                          el "code" [ cls "tx-selected__path" ] [ text (relativeTo browse.Path p) ]
                          el
                              "span"
                              [ cls "tx-selected__actions" ]
                              [ button "select-up" p "" ([ attr "aria-label" $"Move {relativeTo browse.Path p} earlier"; attr "data-forma-variant" "tertiary" ] @ (if i = 0 then [ attr "disabled" "" ] else [])) "Up"
                                button "select-down" p "" ([ attr "aria-label" $"Move {relativeTo browse.Path p} later"; attr "data-forma-variant" "tertiary" ] @ (if i = browse.Selected.Length - 1 then [ attr "disabled" "" ] else [])) "Down"
                                button "select-toggle" p "" [ attr "aria-label" $"Remove {relativeTo browse.Path p}"; attr "data-forma-variant" "tertiary" ] "Remove" ] ])

            configList
            @ [ el "h2" [] [ text $"Markdown documents ({markdown.Length})" ]
                if listing.Truncated then
                    alert "attention" "The listing is incomplete" [ el "p" [] [ text "GitHub truncated this repository listing. Enter a sub-directory to see every file." ] ]
                el
                    "fieldset"
                    [ cls "tx-file-picker" ]
                    [ el "legend" [] [ text "Choose documents in reading order" ]
                      yield!
                          markdown
                          |> List.mapi (fun i p ->
                              let id = $"file-{i}"

                              el
                                  "div"
                                  [ cls "forma-checkbox" ]
                                  [ el "input" ([ attr "type" "checkbox"; attr "id" id ] @ onActivate "select-toggle" p @ (if List.contains p browse.Selected then [ attr "checked" "" ] else [])) []
                                    el "label" [ attr "for" id ] [ el "code" [] [ text (relativeTo browse.Path p) ] ] ]) ]
                el
                    "form"
                    ([ cls "forma-form tx-select-form"; attr "aria-label" "Report settings" ] @ onActivate "select-open" "")
                    [ el "h2" [] [ text $"Report order ({browse.Selected.Length} selected)" ]
                      if browse.Selected.IsEmpty then el "p" [] [ text "No documents selected yet." ] else el "ol" [ cls "tx-selected-list" ] selectedList
                      el "div" [ cls "forma-form-row" ] [ el "label" [ attr "for" "tx-title" ] [ text "Report title" ]; el "input" ([ attr "id" "tx-title"; attr "name" "title"; attr "type" "text"; attr "value" browse.Title ] @ onActivate "select-title" "") [] ]
                      el
                          "div"
                          [ cls "forma-form-row" ]
                          [ el "label" [ attr "for" "tx-brand" ] [ text "Brand" ]
                            el
                                "select"
                                ([ attr "id" "tx-brand"; attr "name" "brand" ] @ onActivate "select-brand" "")
                                (Brand.registry |> List.map (fun b -> el "option" ([ attr "value" b.Id ] @ (if b.Id = browse.Brand then [ attr "selected" "" ] else [])) [ text b.Name ])) ]
                      el "button" ([ attr "type" "submit"; cls "forma-button"; attr "data-forma-variant" "primary" ] @ (if browse.Selected.IsEmpty then [ attr "disabled" "" ] else [])) [ text "Open report" ] ] ]
        | _ -> [ status $"Reading {browse.Owner}/{browse.Repository} at {browse.Ref}..." ]

    plainPage
        Brand.textus
        $"{browse.Owner}/{browse.Repository}"
        [ el "p" [ cls "tx-lead" ] [ text $"Branch, tag or commit: {browse.Ref}"; (if browse.Path = "" then text "" else text $" · folder {browse.Path}") ]
          yield! noticeBar model
          yield! listingState ]

// ---------------------------------------------------------------------------

/// The page title for the browser tab.
let title (model: Model) =
    match model.Route, model.Session |> Option.bind publicationOf with
    | Route.Route.Report (_, View.Document (id, _)), Some p ->
        tryOccurrence p id |> Option.map (fun o -> $"{fst (displayTitle o)} - {p.Config.Title}") |> Option.defaultValue p.Config.Title
    | Route.Route.Report (_, View.Print _), Some p -> $"{p.Config.Title} (print)"
    | Route.Route.Report (_, View.Search _), Some p -> $"Search - {p.Config.Title}"
    | Route.Route.Report _, Some p -> p.Config.Title
    | Route.Route.Select (o, r, _, _), _ -> $"{o}/{r} - Textus"
    | _ -> "Textus"

/// Hands the validated theme of the displayed report to the adapter as data
/// on the report root. A report without an applied theme carries none, so
/// the adapter clears whatever the previous report had.
let private withTheme (model: Model) (node: Node) : Node =
    match node, themeKeyOf model, model.Theme with
    | Element (tag, attributes, children), Some key, Some theme when theme.Key = key ->
        match theme.Applied with
        | Some applied -> Element(tag, attributes @ [ "data-tx-theme-key", key; "data-tx-theme-revision", applied.Sha; "data-tx-theme", Theme.encode applied.Declarations ], children)
        | None -> node
    | _ -> node

/// Hands the footer line of a printed report to the adapter as data on the
/// report root (TXT-130). The browser prints it at the foot of every page
/// after the cover, beside the page number; it is plain text and is never
/// part of the page's own content.
let private withRunningFooter (model: Model) (node: Node) : Node =
    match node, model.Route, model.Session |> Option.bind publicationOf with
    | Element (tag, attributes, children), Route.Route.Report (_, View.Print _), Some publication ->
        let config = publication.Config

        let line =
            match config.Print.Footer with
            | Some line -> Some line
            | None when publication.Brand.Id <> Brand.textus.Id && config.Logo.IsNone -> publication.Brand.FooterText
            | None -> None

        match line with
        | Some line -> Element(tag, attributes @ [ "data-tx-print-footer", line ], children)
        | None -> node
    | _ -> node

let private viewOf (model: Model) : Node =
    match model.Route, model.Session with
    | Route.Route.Report (source, view), Some session ->
        match publicationOf session with
        | Some publication when Remote.isSettled session.Listing || isProtected source ->
            let ctx =
                { Model = model
                  Session = session
                  Publication = publication
                  Source = source
                  Summary = Validation.summarize publication }

            match view with
            | View.Cover -> coverView ctx
            | View.Document (id, _) -> documentView ctx id
            | View.Combined _ -> combinedView ctx
            | View.Print scope -> printView ctx scope
            | View.Status -> statusView ctx
            | View.Search query -> searchView ctx query
        | Some _ -> el "div" [ cls "tx-app tx-plain"; attr "id" "tx-top" ] [ el "main" [ cls "tx-plain__main"; attr "id" "tx-main" ] [ status "Reading the source listing..." ] ]
        | None -> sessionState model session
    | Route.Route.Select _, _ ->
        match model.Browse with
        | Some browse -> selectView model browse
        | None -> plainPage Brand.textus "Choose documents" [ status "Reading repository..." ]
    | Route.Route.Unknown hash, _ -> plainPage Brand.textus "Page not found" [ el "p" [] [ text $"Textus does not recognize the address '{hash}'." ]; el "a" [ attr "href" "#/" ] [ text "Open a report" ] ]
    | _ -> homeView model model.Location.Path

let view (model: Model) : Node =
    match model.Route with
    | Route.Route.Report _ -> viewOf model |> withTheme model |> withRunningFooter model
    | _ -> viewOf model
