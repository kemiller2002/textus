/// Full-text search over the documents of one report (TXT-019). Pure and
/// bounded: an index is derived from a parsed document, a query is answered
/// from the indexes that exist, and the answer always states how much of the
/// report it covers. Nothing here stores, fetches or transmits anything; the
/// index lives only in the application state of the current session, so it
/// covers exactly the documents the reader was authorized to load and is
/// discarded with them.
module Textus.Core.Search

open System
open System.Text.RegularExpressions
open Textus.Core.Composition

/// Longest query considered; the rest is ignored.
let maxQueryLength = 200

/// Most distinct terms considered.
let maxTerms = 8

/// Most hits returned for one query. The total is always reported.
let maxHits = 50

/// Characters of context shown around the first match.
let snippetLength = 200

/// The text under one heading of one document (or before its first heading).
type Section =
    { /// The heading's document-local anchor; None for text before any heading.
      Anchor: string option
      Heading: string
      Text: string }

type DocumentIndex =
    { /// The document the index was derived from; a different identity means
      /// the index is stale.
      Identity: DocumentIdentity
      Sections: Section list }

[<RequireQualifiedAccess>]
type Field =
    | Title
    | Heading
    | Body

/// A run of snippet text, marked when it matches a query term.
type Segment = { Text: string; Match: bool }

type Hit =
    { Occurrence: string
      Anchor: string option
      /// The section heading ("" for a title hit or text before any heading).
      Heading: string
      Field: Field
      Snippet: Segment list
      Score: int }

/// How much of the report an answer covers. An answer is complete only when
/// every selected document was searched.
type Coverage =
    { Selected: int
      Searched: int
      Loading: int
      Unavailable: int }

type Results =
    { Query: string
      Terms: string list
      /// The best hits, at most `maxHits`.
      Hits: Hit list
      /// Every match found, including those not returned.
      Total: int
      Coverage: Coverage }

let isComplete (coverage: Coverage) = coverage.Searched = coverage.Selected

// ---------------------------------------------------------------------------
// Indexing

let private whitespace = Regex(@"\s+", RegexOptions.Compiled)

let private squeeze (text: string) = whitespace.Replace(text, " ").Trim()

let rec private blockText (block: Block) : string =
    match block with
    | Block.Heading (_, _, content)
    | Block.Paragraph content -> Markdown.plainText content
    | Block.List (_, _, items) -> items |> List.collect (fun item -> item.Blocks |> List.map blockText) |> String.concat " "
    | Block.Quote blocks
    | Block.Alert (_, blocks) -> blocks |> List.map blockText |> String.concat " "
    | Block.Code (_, text) -> text
    | Block.Table (_, header, rows) -> (header :: rows) |> List.collect (List.map Markdown.plainText) |> String.concat " "
    | Block.ThematicBreak -> ""
    | Block.RawHtml html -> html
    | Block.Unsupported (_, raw) -> raw

type private Open =
    { Anchor: string option
      Heading: string
      Parts: string list }

let private close (section: Open) : Section =
    { Anchor = section.Anchor
      Heading = squeeze section.Heading
      Text = section.Parts |> List.rev |> String.concat " " |> squeeze }

/// Derives the searchable sections of a document: its text split at
/// top-level headings, then one section per footnote. Everything the
/// document shows is searchable, including code, tables, raw HTML shown as
/// text and unsupported blocks.
let index (document: Document) : DocumentIndex =
    let start = { Anchor = None; Heading = ""; Parts = [] }

    let current, finished =
        document.Blocks
        |> List.fold
            (fun (current: Open, finished: Open list) (block: SourceBlock) ->
                match block.Block with
                | Block.Heading (_, anchor, content) -> { Anchor = Some anchor; Heading = Markdown.plainText content; Parts = [] }, current :: finished
                | other -> { current with Parts = blockText other :: current.Parts }, finished)
            (start, [])

    let body =
        (current :: finished)
        |> List.rev
        |> List.map close
        |> List.filter (fun s -> s.Anchor.IsSome || s.Text <> "")

    let notes =
        document.Footnotes
        |> List.map (fun note ->
            { Section.Anchor = Some("fn:" + note.Label)
              Heading = $"Footnote {note.Label}"
              Text = note.Blocks |> List.map blockText |> String.concat " " |> squeeze })

    { Identity = document.Identity
      Sections = body @ notes }

// ---------------------------------------------------------------------------
// Querying

/// The distinct lower-cased terms of a query. A query wrapped in double
/// quotes is one phrase; otherwise terms are separated by white space.
let termsOf (query: string) : string list =
    let trimmed = (if isNull query then "" else query).Trim()
    let bounded = if trimmed.Length > maxQueryLength then trimmed.Substring(0, maxQueryLength) else trimmed

    if bounded.Length > 2 && bounded.StartsWith '"' && bounded.EndsWith '"' then
        [ bounded.Substring(1, bounded.Length - 2) |> squeeze |> _.ToLowerInvariant() ] |> List.filter ((<>) "")
    else
        bounded.Split([| ' '; '\t'; '\n'; '\r' |], StringSplitOptions.RemoveEmptyEntries)
        |> Array.map (fun term -> term.Trim('"').ToLowerInvariant())
        |> Array.filter ((<>) "")
        |> Array.distinct
        |> Array.truncate maxTerms
        |> List.ofArray

let private contains (text: string) (term: string) =
    text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0

/// Every range of `text` matching any term, merged and in order.
let private ranges (terms: string list) (text: string) : (int * int) list =
    let rec find (term: string) (from: int) (found: (int * int) list) =
        if from >= text.Length then
            found
        else
            match text.IndexOf(term, from, StringComparison.OrdinalIgnoreCase) with
            | -1 -> found
            | at -> find term (at + term.Length) ((at, at + term.Length) :: found)

    terms
    |> List.collect (fun term -> find term 0 [])
    |> List.sort
    |> List.fold
        (fun merged (first, last) ->
            match merged with
            | (previousFirst, previousLast) :: rest when first <= previousLast -> (previousFirst, max previousLast last) :: rest
            | _ -> (first, last) :: merged)
        []
    |> List.rev

/// Splits text[first..last) into matching and non-matching runs.
let private segments (text: string) (first: int) (last: int) (matches: (int * int) list) : Segment list =
    let clipped =
        matches
        |> List.choose (fun (a, b) ->
            let a, b = max a first, min b last
            if a < b then Some(a, b) else None)

    let cursor, runs =
        clipped
        |> List.fold
            (fun (cursor: int, runs: Segment list) (a, b) ->
                let before = if a > cursor then [ { Text = text.Substring(cursor, a - cursor); Match = false } ] else []
                b, { Text = text.Substring(a, b - a); Match = true } :: (before @ runs))
            (first, [])

    (if cursor < last then { Text = text.Substring(cursor, last - cursor); Match = false } :: runs else runs)
    |> List.rev

/// A window of `snippetLength` characters around the first match, with an
/// ellipsis where the text continues. Never splits a surrogate pair.
let snippet (terms: string list) (text: string) : Segment list =
    let matches = ranges terms text

    match matches with
    | [] when text.Length <= snippetLength -> if text = "" then [] else [ { Text = text; Match = false } ]
    | [] -> [ { Text = text.Substring(0, snippetLength); Match = false }; { Text = "…"; Match = false } ]
    | (firstMatch, _) :: _ ->
        let lead = snippetLength / 4
        let roughStart = max 0 (firstMatch - lead)

        // Begin at a word boundary when one is close.
        let start =
            if roughStart = 0 then
                0
            else
                match text.IndexOf(' ', roughStart, min 24 (firstMatch - roughStart)) with
                | -1 -> roughStart
                | space -> space + 1

        let start = if start < text.Length && Char.IsLowSurrogate text[start] then start + 1 else start
        let finish = min text.Length (start + snippetLength)
        let finish = if finish < text.Length && Char.IsLowSurrogate text[finish] then finish - 1 else finish

        [ if start > 0 then { Text = "…"; Match = false }
          yield! segments text start finish matches
          if finish < text.Length then { Text = "…"; Match = false } ]

let private occurrencesIn (terms: string list) (text: string) = ranges terms text |> List.length

let private sectionHit (terms: string list) (occurrence: string) (section: Section) : Hit option =
    let everywhere = section.Heading + " " + section.Text

    if terms |> List.forall (contains everywhere) then
        let inHeading = terms |> List.forall (contains section.Heading)
        let bodyMatches = occurrencesIn terms section.Text

        Some
            { Occurrence = occurrence
              Anchor = section.Anchor
              Heading = section.Heading
              Field = (if inHeading then Field.Heading else Field.Body)
              Snippet = (if bodyMatches > 0 then snippet terms section.Text else snippet terms section.Heading)
              Score = (if inHeading then 50 else 0) + min 20 bodyMatches }
    else
        None

let private titleHit (terms: string list) (occurrence: string) (title: string) : Hit option =
    if terms |> List.forall (contains title) then
        Some
            { Occurrence = occurrence
              Anchor = None
              Heading = ""
              Field = Field.Title
              Snippet = snippet terms title
              Score = 100 }
    else
        None

let private coverageOf (publication: Publication) (indexes: Map<string, DocumentIndex>) : Coverage =
    let count predicate = publication.Occurrences |> List.filter predicate |> List.length

    { Selected = publication.Occurrences.Length
      Searched = count (fun o -> indexes.ContainsKey o.Entry.Id)
      Loading =
        count (fun o ->
            match o.State with
            | DocState.Pending
            | DocState.Loading -> true
            | _ -> false)
      Unavailable =
        count (fun o ->
            match o.State with
            | DocState.Failed _
            | DocState.Absent -> true
            | _ -> false) }

/// Answers a query from the indexes available now. Every term must occur in
/// the same section (or in the document title). Hits are ordered by score,
/// then by report order.
let run (publication: Publication) (indexes: Map<string, DocumentIndex>) (query: string) : Results =
    let terms = termsOf query

    let hits =
        if terms.IsEmpty then
            []
        else
            publication.Occurrences
            |> List.collect (fun occurrence ->
                match indexes.TryFind occurrence.Entry.Id with
                | None -> []
                | Some documentIndex ->
                    let title, _ = displayTitle occurrence

                    (titleHit terms occurrence.Entry.Id title |> Option.toList)
                    @ (documentIndex.Sections |> List.choose (sectionHit terms occurrence.Entry.Id)))
            // A stable sort keeps report order within one score.
            |> List.sortBy (fun hit -> -hit.Score)

    { Query = (if isNull query then "" else query.Trim())
      Terms = terms
      Hits = hits |> List.truncate maxHits
      Total = hits.Length
      Coverage = coverageOf publication indexes }

/// Keeps an index map in step with the loaded documents of a publication:
/// builds what is missing, drops what is no longer loaded or was derived from
/// a different document. Returns the same map when nothing changed.
let synchronize (documents: Map<string, DocState>) (indexes: Map<string, DocumentIndex>) : Map<string, DocumentIndex> =
    let loaded =
        documents
        |> Map.toList
        |> List.choose (fun (id, state) ->
            match state with
            | DocState.Loaded document -> Some(id, document)
            | _ -> None)

    let current (id: string, document: Document) =
        indexes |> Map.tryFind id |> Option.exists (fun existing -> existing.Identity = document.Identity)

    if loaded.Length = indexes.Count && loaded |> List.forall current then
        indexes
    else
        loaded
        |> List.map (fun (id, document) ->
            match indexes.TryFind id with
            | Some existing when existing.Identity = document.Identity -> id, existing
            | _ -> id, index document)
        |> Map.ofList
