/// Projections of the typed document model into semantic element trees:
/// Forma screen markup and Folio print markup. Both projections consume the
/// same Document and the same link resolution; they differ only in
/// presentation vocabulary. No colour, font or spacing value is emitted here:
/// presentation comes from Forma/Folio classes and CSS custom properties.
module Textus.Core.Render

open Textus.Core.Html
open Textus.Core.Composition

[<RequireQualifiedAccess>]
type Mode =
    | Screen
    | Print

[<NoComparison; NoEquality>]
type Context =
    { Publication: Publication
      Occurrence: Occurrence
      Mode: Mode
      /// Heading-level shift: 0 in the individual view, 1 in combined/print.
      Shift: int
      /// href of a document (and optional anchor suffix) in the current projection.
      DocumentHref: string -> string option -> string
      /// Browser URL of a repository-relative asset at the report revision.
      AssetUrl: string -> string
      /// Human-readable source location of a repository-relative path.
      SourceUrl: string -> string option }

let private visuallyHidden s = el "span" [ cls "forma-visually-hidden" ] [ text s ]

let private marker (kind: string) (message: string) (content: Node list) =
    el "span" [ cls "tx-marker"; attr "data-tx-marker" kind ] (content @ [ el "span" [ cls "tx-marker__label" ] [ text $" [{message}]" ] ])

let private fileKind (path: string) =
    match Paths.extensionOf path with
    | "pdf" -> "PDF"
    | "" -> "file"
    | ext -> ext.ToUpperInvariant()

let headingId (ctx: Context) anchor = Ids.heading ctx.Occurrence.Entry.Id anchor

let rec inlines (ctx: Context) (content: Inline list) : Node list = content |> List.collect (inlineNode ctx)

and private link (ctx: Context) (target: Target) (title: string option) (content: Node list) : Node list =
    let titleAttr = title |> Option.map (attr "title") |> Option.toList

    match resolveLink ctx.Publication ctx.Occurrence.Entry.Id target with
    | LinkResolution.External url ->
        [ el "a" ([ attr "href" url; attr "rel" "noopener noreferrer external"; attr "data-tx-link" "external" ] @ titleAttr) (content @ [ visuallyHidden " (external link)" ]) ]
    | LinkResolution.Document (occurrenceId, anchor) ->
        [ el "a" ([ attr "href" (ctx.DocumentHref occurrenceId anchor); attr "data-tx-link" "document" ] @ titleAttr) content ]
    | LinkResolution.Asset (path, AssetState.Missing) -> [ marker "missing" $"missing: {path}" content ]
    | LinkResolution.Asset (path, state) ->
        let unverified = if state = AssetState.Unknown then " (unverified)" else ""

        [ el
              "a"
              ([ attr "href" (ctx.AssetUrl path); attr "data-tx-link" "evidence"; attr "rel" "noopener noreferrer" ] @ titleAttr)
              (content @ [ el "span" [ cls "tx-evidence-kind" ] [ text $" ({fileKind path}, original{unverified})" ] ]) ]
    | LinkResolution.OutsideReport (path, AssetState.Missing) -> [ marker "missing" $"missing document: {path}" content ]
    | LinkResolution.OutsideReport (path, _) ->
        match ctx.SourceUrl path with
        | Some url ->
            [ el "a" [ attr "href" url; attr "rel" "noopener noreferrer"; attr "data-tx-link" "outside" ] (content @ [ el "span" [ cls "tx-evidence-kind" ] [ text " (source document outside this report)" ] ]) ]
        | None -> [ marker "outside" $"outside this report: {path}" content ]
    | LinkResolution.Excluded path -> [ marker "excluded" $"excluded from this report: {path}" content ]
    | LinkResolution.Unresolved (raw, reason) -> [ marker "unresolved" $"unresolved reference '{raw}': {reason}" content ]

and private inlineNode (ctx: Context) (node: Inline) : Node list =
    match node with
    | Inline.Text t -> [ text t ]
    | Inline.Emphasis xs -> [ el "em" [] (inlines ctx xs) ]
    | Inline.Strong xs -> [ el "strong" [] (inlines ctx xs) ]
    | Inline.Strikethrough xs -> [ el "del" [] (inlines ctx xs) ]
    | Inline.Code c -> [ el "code" [] [ text c ] ]
    | Inline.LineBreak -> [ el "br" [] [] ]
    | Inline.SoftBreak -> [ text "\n" ]
    | Inline.RawHtml h -> [ el "code" [ cls "tx-raw-source"; attr "title" "HTML shown as source; not rendered" ] [ text h ] ]
    | Inline.Link (target, title, content) -> link ctx target title (inlines ctx content)
    | Inline.Image (target, alt, title) -> image ctx target alt title false
    | Inline.FootnoteRef (label, ordinal) ->
        let id = Ids.footnoteRef ctx.Occurrence.Entry.Id label
        let targetAnchor = "fn:" + label

        let href =
            match ctx.Mode with
            | Mode.Screen -> ctx.DocumentHref ctx.Occurrence.Entry.Id (Some targetAnchor)
            | Mode.Print -> "#" + Ids.footnote ctx.Occurrence.Entry.Id label

        [ el "sup" [ cls "tx-footnote-ref"; attr "id" id ] [ el "a" [ attr "href" href; attr "aria-label" $"Note {ordinal}" ] [ text (string ordinal) ] ] ]

/// Images resolve against the source revision. Only raster images from the
/// report source are loaded; external and SVG images are never fetched
/// (no third-party requests, no active SVG) and are offered as links.
and image (ctx: Context) (target: Target) (alt: string) (title: string option) (asFigure: bool) : Node list =
    let altText = if alt = "" then "(no description in source)" else alt

    let caption =
        title
        |> Option.map (fun t -> [ el "figcaption" [] [ text t ] ])
        |> Option.defaultValue []

    let wrap (nodes: Node list) =
        if asFigure then
            let figure = el "figure" [ cls "tx-figure" ] (nodes @ caption)

            match ctx.Mode with
            | Mode.Print -> [ el "ef-print-figure" [] [ figure ] ]
            | Mode.Screen -> [ figure ]
        else
            nodes

    let embedded =
        match target with
        | Target.Unsafe raw when Paths.isEmbeddedRaster raw -> Some raw
        | _ -> None
    match embedded, resolveLink ctx.Publication ctx.Occurrence.Entry.Id target with
    | Some raw, _ ->
        wrap [ el "img" [ attr "src" raw; attr "alt" alt; attr "loading" (if ctx.Mode = Mode.Print then "eager" else "lazy"); attr "decoding" "async" ] [] ]
    | None, LinkResolution.Asset (path, AssetState.Missing) ->
        wrap [ el "span" [ cls "tx-missing-asset"; attr "role" "img"; attr "aria-label" $"Missing image: {altText}" ] [ el "strong" [] [ text "Image missing at this revision" ]; text $" - {path}"; el "br" [] []; text $"Source description: {altText}" ] ]
    | None, LinkResolution.Asset (path, state) when Paths.isImage path ->
        let url = ctx.AssetUrl path

        let img =
            el "img" [ attr "src" url; attr "alt" alt; attr "loading" (if ctx.Mode = Mode.Print then "eager" else "lazy"); attr "decoding" "async"; attr "referrerpolicy" "no-referrer" ] []

        let original =
            match ctx.Mode with
            | Mode.Screen ->
                [ el "a" [ cls "tx-original-link"; attr "href" url; attr "rel" "noopener noreferrer"; attr "data-tx-link" "evidence" ] [ text ("Open original image" + (if state = AssetState.Unknown then " (unverified)" else "")) ] ]
            | Mode.Print -> []

        if asFigure then wrap (img :: original) else [ img ]
    | None, LinkResolution.Asset (path, _) ->
        wrap [ el "span" [ cls "tx-unsupported-asset" ] [ text $"Image format not displayed inline ({fileKind path}). "; yield! link ctx target None [ text $"Open original: {altText}" ] ] ]
    | None, LinkResolution.External url ->
        wrap [ el "span" [ cls "tx-unsupported-asset" ] [ text $"External image not loaded ({altText}). "; el "a" [ attr "href" url; attr "rel" "noopener noreferrer external" ] [ text url ] ] ]
    | _ -> wrap (link ctx target title [ text altText ])

let private headingTag level = $"h{min 6 (max 1 level)}"

let rec block (ctx: Context) (node: Block) : Node list =
    match node with
    | Block.Heading (level, anchor, content) ->
        let shifted = level + ctx.Shift

        let extra =
            if shifted > 6 then [ attr "aria-level" (string shifted); attr "data-tx-level" (string shifted) ] else []

        [ el (headingTag shifted) ([ attr "id" (headingId ctx anchor); attr "data-tx-source-level" (string level) ] @ extra) (inlines ctx content) ]
    | Block.Paragraph [ Inline.Image (target, alt, title) ] -> image ctx target alt title true
    | Block.Paragraph content -> [ el "p" [] (inlines ctx content) ]
    | Block.List (ordered, start, items) ->
        let tag = if ordered then "ol" else "ul"

        let startAttr =
            match start with
            | Some n when ordered && n <> 1 -> [ attr "start" (string n) ]
            | _ -> []

        let hasTasks = items |> List.exists (fun i -> i.Task.IsSome)

        let item (i: ListItem) =
            let content = i.Blocks |> List.collect (block ctx)

            match i.Task with
            | Some isDone ->
                let box =
                    el "input" ([ attr "type" "checkbox"; attr "disabled" ""; attr "aria-label" (if isDone then "Completed" else "Not completed") ] @ (if isDone then [ attr "checked" "" ] else [])) []

                el "li" [ cls "tx-task"; attr "data-tx-task" (if isDone then "done" else "open") ] (box :: content)
            | None -> el "li" [] content

        [ el tag (startAttr @ (if hasTasks then [ cls "tx-task-list" ] else [])) (items |> List.map item) ]
    | Block.Quote blocks -> [ el "blockquote" [] (blocks |> List.collect (block ctx)) ]
    | Block.Code (info, code) ->
        let lang = info |> Option.map (fun i -> i.Split(' ').[0]) |> Option.filter ((<>) "")
        let pre = el "pre" [ cls "tx-code" ] [ el "code" (lang |> Option.map (attr "data-language") |> Option.toList) [ text code ] ]

        match ctx.Mode with
        | Mode.Print -> [ el "ef-print-code" [] [ pre ] ]
        | Mode.Screen ->
            // Long lines scroll horizontally; a tab stop lets keyboard users scroll them.
            [ el "pre" [ cls "tx-code"; attr "tabindex" "0" ] [ el "code" (lang |> Option.map (attr "data-language") |> Option.toList) [ text code ] ] ]
    | Block.Table (alignments, header, rows) ->
        let alignAttr i =
            match List.tryItem i alignments with
            | Some Alignment.Right -> [ attr "data-forma-align" "end"; attr "data-align" "number" ]
            | Some Alignment.Center -> [ attr "data-tx-align" "center" ]
            | _ -> []

        // A short identifier ("F-1", "2026-04-30") stays on one line; the
        // author's words are unchanged, only where the line may break.
        let tokenAttr (content: Inline list) =
            let plain = (Markdown.plainText content).Trim()
            if plain <> "" && plain.Length <= 12 && not (plain |> Seq.exists System.Char.IsWhiteSpace) then [ attr "data-tx-cell" "token" ] else []

        let cell tag (rowAttrs: (string * string) list) i (content: Inline list) = el tag (rowAttrs @ alignAttr i @ tokenAttr content) (inlines ctx content)

        let table =
            el
                "table"
                [ cls "forma-table tx-table" ]
                [ if not header.IsEmpty then
                      el "thead" [] [ el "tr" [] (header |> List.mapi (cell "th" [ attr "scope" "col" ])) ]
                  el "tbody" [] (rows |> List.map (fun r -> el "tr" [] (r |> List.mapi (cell "td" [])))) ]

        match ctx.Mode with
        | Mode.Print -> [ el "ef-print-table" [] [ table ] ]
        | Mode.Screen ->
            let label = header |> List.map Markdown.plainText |> String.concat ", "
            [ el "div" [ cls "forma-table-region tx-table-region"; attr "role" "region"; attr "tabindex" "0"; attr "aria-label" $"Table: {label}" ] [ table ] ]
    | Block.ThematicBreak -> [ el "hr" [] [] ]
    | Block.Alert (kind, blocks) ->
        let label, tone =
            match kind with
            | AlertKind.Note -> "Note", None
            | AlertKind.Tip -> "Tip", None
            | AlertKind.Important -> "Important", Some "decision"
            | AlertKind.Warning -> "Warning", Some "caution"
            | AlertKind.Caution -> "Caution", Some "caution"

        let body = el "p" [ cls "forma-callout__label tx-alert-label" ] [ text label ] :: (blocks |> List.collect (block ctx))

        match ctx.Mode with
        | Mode.Screen ->
            [ el "aside" ([ cls "forma-callout tx-alert"; attr "data-tx-alert" (label.ToLowerInvariant()) ] @ (tone |> Option.map (attr "data-forma-callout") |> Option.toList)) body ]
        | Mode.Print -> [ el "ef-print-callout" [ attr "data-tx-alert" (label.ToLowerInvariant()) ] body ]
    | Block.RawHtml raw ->
        [ el "figure" [ cls "tx-unsupported" ] [ el "figcaption" [] [ text "HTML in the source is shown as text and not rendered." ]; el "pre" [] [ el "code" [] [ text raw ] ] ] ]
    | Block.Unsupported (kind, raw) ->
        [ el "figure" [ cls "tx-unsupported" ] [ el "figcaption" [] [ text $"Unsupported content ({kind}) is shown as source text." ]; el "pre" [] [ el "code" [] [ text raw ] ] ] ]

let footnotes (ctx: Context) (notes: Footnote list) : Node list =
    if notes.IsEmpty then
        []
    else
        let item (f: Footnote) =
            let backHref =
                match ctx.Mode with
                | Mode.Screen -> ctx.DocumentHref ctx.Occurrence.Entry.Id (Some("fnref:" + f.Label))
                | Mode.Print -> "#" + Ids.footnoteRef ctx.Occurrence.Entry.Id f.Label

            el
                "li"
                [ attr "id" (Ids.footnote ctx.Occurrence.Entry.Id f.Label); attr "data-tx-footnote-label" f.Label ]
                [ yield! f.Blocks |> List.collect (block ctx)
                  if ctx.Mode = Mode.Screen then
                      el "a" [ cls "tx-footnote-back"; attr "href" backHref; attr "aria-label" $"Back to reference {f.Ordinal}" ] [ text "Back to text" ] ]

        let list = el "ol" [ cls "tx-footnote-list" ] (notes |> List.map item)
        let heading = el "p" [ cls "tx-footnotes-heading" ] [ text "Notes" ]

        match ctx.Mode with
        | Mode.Screen ->
            // Each document's notes are their own landmark, named after the
            // document so landmarks stay distinguishable in the combined view.
            let title, _ = displayTitle ctx.Occurrence
            [ el "section" [ cls "tx-footnotes"; attr "aria-label" $"Notes to {title}" ] [ heading; list ] ]
        | Mode.Print -> [ el "ef-print-note" [ cls "tx-footnotes" ] [ heading; list ] ]

/// Source presentation intent is a projection, never a change to the parsed document.
let documentBody (ctx: Context) (doc: Document) : Node list =
    let meta = Markdown.pagePresentation doc
    let title, _ = displayTitle ctx.Occurrence
    let firstH1 = doc.Blocks |> List.tryFind (fun b -> match b.Block with Block.Heading (1, _, _) -> true | _ -> false)
    let omitTitle = not meta.ShowTitle || meta.PageType = "section_divider"
    let titleAnchor =
        firstH1 |> Option.bind (fun b -> match b.Block with Block.Heading (_, anchor, _) -> Some anchor | _ -> None)
    let remaining =
        doc.Blocks
        |> List.filter (fun b -> not (omitTitle && (firstH1 |> Option.exists (fun h -> h.Line = b.Line))))
        |> List.collect (fun b -> block ctx b.Block)
    let notes = footnotes ctx doc.Footnotes

    match meta.PageType, meta.Section, meta.Title with
    | "section_divider", Some section, Some subtitle ->
        let headingAttrs =
            titleAnchor |> Option.map (fun a -> [ attr "id" (headingId ctx a) ]) |> Option.defaultValue []
        let brand =
            if meta.Branding = Some "helixnote" then
                [ el "div" [ cls "tx-divider-brand"; attr "data-tx-generated" "branding" ] [ text "HelixNote • Echelon Foundry" ] ]
            else []
        let credit =
            if meta.Branding = Some "helixnote" then
                [ el "footer" [ cls "tx-divider-credit"; attr "data-tx-generated" "branding" ] [ text "Created by HelixNote, an Echelon Foundry initiative." ] ]
            else []
        [ el "div" [ cls "tx-page-divider"; attr "data-tx-page-type" "section_divider" ]
              ([ el "div" [ cls "tx-divider-header" ]
                    (brand @ [ el "div" [ cls "tx-divider-code" ] [ text ("Section " + section) ]
                               el (headingTag (1 + ctx.Shift)) (cls "tx-divider-title" :: headingAttrs) [ text subtitle ]
                               el "div" [ cls "tx-divider-description" ] remaining ]) ]
               @ credit @ notes) ]
    | _ ->
        let generatedTitle =
            if firstH1.IsSome || not meta.ShowTitle then []
            else [ el (headingTag (1 + ctx.Shift)) [ attr "id" (headingId ctx "title"); attr "data-tx-generated" "title" ] [ text title ] ]
        let hiddenAnchor =
            if omitTitle then
                titleAnchor |> Option.map (fun a -> [ el "span" [ attr "id" (headingId ctx a); cls "forma-visually-hidden" ] [ text title ] ]) |> Option.defaultValue []
            else []
        let body = hiddenAnchor @ generatedTitle @ remaining @ notes
        if meta.PageType = "cover" then
            [ el "div" [ cls "tx-authored-cover"; attr "data-tx-page-type" "cover" ] body ]
        elif List.contains meta.PageType [ "photographic_exhibit"; "document_exhibit"; "exhibit_register"; "table_of_contents"; "back_page" ] then
            // The page type is carried to the stylesheet, which lays the
            // page out (TXT-133, TXT-135); the content is unchanged.
            [ el "div" [ attr "data-tx-page-type" meta.PageType ] body ]
        else body

/// The heading outline of a document as table-of-contents entries.
let outline (ctx: Context) (doc: Document) (maxLevel: int) =
    doc.Headings
    |> List.filter (fun h -> h.Level <= maxLevel)
    |> List.map (fun h -> h, ctx.DocumentHref ctx.Occurrence.Entry.Id (Some h.Anchor))
