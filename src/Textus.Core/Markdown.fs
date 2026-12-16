/// Markdown interpretation: Markdig (CommonMark + GFM extensions) parses the
/// bytes; this module converts Markdig's syntax tree into the Textus model.
/// No source content is rewritten, summarized or dropped: anything Textus does
/// not model becomes a visible Unsupported/RawHtml node with a diagnostic.
module Textus.Core.Markdown

open System
open System.Text
open Markdig
open Markdig.Syntax
open Markdig.Syntax.Inlines
open Markdig.Extensions.Tables
open Markdig.Extensions.TaskLists
open Markdig.Extensions.Footnotes
open Markdig.Extensions.Yaml
open Markdig.Extensions.Alerts

type private Block = Textus.Core.Block
type private Inline = Textus.Core.Inline

let parserName = "markdig"
let parserVersion = "markdig-1.6.0+textus-4"

/// The largest Markdown document Textus will parse (bytes of UTF-16 text).
let maxDocumentChars = 2 * 1024 * 1024

let private pipeline =
    MarkdownPipelineBuilder()
        .UseYamlFrontMatter()
        .UsePipeTables()
        .UseGridTables()
        .UseTaskLists()
        .UseFootnotes()
        .UseAlertBlocks()
        .UseAutoLinks()
        .UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough)
        .Build()

let private delimiterRow = RegularExpressions.Regex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$")
let private fenceLine = RegularExpressions.Regex(@"^\s*(`{3,}|~{3,})")
let private quotePrefix = RegularExpressions.Regex(@"^\s*(>\s?)+")
let private listMarker = RegularExpressions.Regex(@"^([-*+]|\d+[.)])(\s|$)")

/// What has been seen so far while looking for tables, line by line.
type private TableScan =
    { Fence: string option
      InTable: bool
      /// The last line that began at the margin was a list item, so indented
      /// lines belong to a list rather than being an indented code block.
      InList: bool
      /// Newest first.
      Out: string list
      Added: int list }

/// GitHub shows a table whether or not blank lines surround it. Markdig
/// needs a blank line before a table that follows text, and shows the whole
/// table as running text when a line of text follows its last row directly.
/// This adds those blank lines, outside code, so a table written the way
/// GitHub accepts is a table here too, including inside a list item or a
/// block quote. A line of text straight after a table becomes a paragraph
/// (GitHub would make it a one-cell row). Returns the text to parse and the
/// 1-based numbers, in that text, of the lines that were added.
let separateTables (source: string) : string * int list =
    let lines = source.Split('\n')
    let prefixOf (line: string) = (quotePrefix.Match line).Value.TrimEnd()
    let body (line: string) = quotePrefix.Replace(line, "")
    let isDelimiter (line: string) = line.Contains '|' && delimiterRow.IsMatch((body line).TrimEnd('\r'))
    let indented (line: string) = line.StartsWith "    " || line.StartsWith "\t"

    let step (scan: TableScan) (index: int) : TableScan =
        let line = lines.[index]
        let content = body line
        let opener = fenceLine.Match content

        let fenceAfter =
            match scan.Fence with
            | None when opener.Success -> Some(opener.Groups.[1].Value.Substring(0, 1))
            | Some mark when opener.Success && opener.Groups.[1].Value.StartsWith mark && content.Trim().Trim(mark.[0]) = "" -> None
            | current -> current

        let plain = scan.Fence.IsNone && not opener.Success
        let blank = content.Trim() = ""
        let inList = if blank || line.StartsWith " " || line.StartsWith "\t" then scan.InList else listMarker.IsMatch line
        let keep = { scan with Fence = fenceAfter; InList = inList; Out = line :: scan.Out }

        // The added line carries the quote marks of the line it precedes, so
        // a table inside a block quote stays inside it.
        let gapThen (inTable: bool) =
            { keep with
                InTable = inTable
                Out = line :: prefixOf line :: scan.Out
                Added = (scan.Out.Length + 1) :: scan.Added }

        if scan.InTable then
            if blank || not plain then { keep with InTable = false }
            elif line.Contains '|' then keep
            else gapThen false
        else
            let startsTable =
                plain
                && (not (indented line) || scan.InList)
                && index + 1 < lines.Length
                && line.Contains '|'
                && not (isDelimiter line)
                && isDelimiter lines.[index + 1]

            let previous = if index > 0 then lines.[index - 1] else ""
            let followsText = (body previous).Trim() <> "" && prefixOf previous = prefixOf line && (not (indented previous) || scan.InList)

            if startsTable && followsText then gapThen true
            elif startsTable then { keep with InTable = true }
            else keep

    let scan = List.fold step { Fence = None; InTable = false; InList = false; Out = []; Added = [] } [ 0 .. lines.Length - 1 ]
    String.Join("\n", List.rev scan.Out), List.rev scan.Added

/// GitHub-compatible heading slug: lower case, punctuation removed, spaces to
/// hyphens. Letters and digits of any script are kept.
let slug (text: string) =
    let keep (c: char) = Char.IsLetterOrDigit c || c = '-' || c = '_' || c = ' '

    let s =
        text.Trim().ToLowerInvariant()
        |> String.filter keep
        |> fun s -> s.Replace(' ', '-')

    if s = "" then "section" else s

/// Plain text of inline content (for titles, slugs and image alt text).
let rec plainText (inlines: Inline list) =
    inlines
    |> List.map (function
        | Inline.Text t -> t
        | Inline.Code c -> c
        | Inline.Emphasis xs
        | Inline.Strong xs
        | Inline.Strikethrough xs
        | Inline.Link (_, _, xs) -> plainText xs
        | Inline.Image (_, alt, _) -> alt
        | Inline.FootnoteRef _ -> ""
        | Inline.LineBreak
        | Inline.SoftBreak -> " "
        | Inline.RawHtml h -> h)
    |> String.concat ""

[<NoComparison; NoEquality>]
type private Context =
    { Root: string
      Path: string
      Source: string
      Diagnostics: ResizeArray<Diagnostic>
      Footnotes: Collections.Generic.Dictionary<Markdig.Extensions.Footnotes.Footnote, string * int>
      /// Nesting depth of the inline and block being converted. Hostile or
      /// accidental deep nesting is bounded so conversion, rendering and the
      /// browser projection stay within fixed stack and depth limits.
      InlineDepth: int
      BlockDepth: int
      /// Lines of the parsed text that Textus added (see `separateTables`),
      /// so a note still names the line the author wrote.
      AddedLines: int list }

/// Deeper inline nesting than this is kept as literal text.
let maxInlineDepth = 12

/// Deeper block nesting (quotes, lists) than this is kept as visible source.
let maxBlockDepth = 10

/// The literal text of an inline subtree, without recursion: an explicit work
/// list keeps arbitrarily deep input off the call stack.
let private flattenInline (root: Markdig.Syntax.Inlines.Inline) =
    let rec go (work: Markdig.Syntax.Inlines.Inline list) (acc: string list) =
        match work with
        | [] -> acc |> List.rev |> String.concat ""
        | node :: rest ->
            match node with
            | :? LiteralInline as literal ->
                let content = literal.Content
                go rest (content.ToString() :: acc)
            | :? CodeInline as code -> go rest (code.Content :: acc)
            | :? ContainerInline as container ->
                let prefix =
                    match container with
                    | :? LinkDelimiterInline as d -> d.ToLiteral()
                    | :? DelimiterInline as d -> d.ToLiteral()
                    | _ -> ""

                go (List.ofSeq container @ rest) (prefix :: acc)
            | :? LineBreakInline -> go rest (" " :: acc)
            | _ -> go rest acc

    go [ root ] []

let private sourceSlice (ctx: Context) (span: SourceSpan) =
    if span.Start >= 0 && span.End < ctx.Source.Length && span.End >= span.Start then
        ctx.Source.Substring(span.Start, span.Length)
    else
        ""

/// The author's line number for a line of the parsed text.
let private authoredLine (ctx: Context) (line: int) =
    line - (ctx.AddedLines |> List.filter (fun added -> added < line) |> List.length)

let private note (ctx: Context) severity code (line: int option) message =
    ctx.Diagnostics.Add(Diagnostic.make severity code (Some ctx.Path) (line |> Option.map (authoredLine ctx)) message)

let rec private convertInline (ctx: Context) (node: Markdig.Syntax.Inlines.Inline) : Inline list =
    match node with
    | :? LiteralInline as literal ->
        let content = literal.Content
        [ Inline.Text(content.ToString()) ]
    | :? CodeInline as code -> [ Inline.Code code.Content ]
    | :? LineBreakInline as br -> [ (if br.IsHard then Inline.LineBreak else Inline.SoftBreak) ]
    | :? HtmlEntityInline as entity ->
        let transcoded = entity.Transcoded
        [ Inline.Text(transcoded.ToString()) ]
    | :? TaskList -> [] // captured by the list item
    | :? HtmlInline as html ->
        note ctx Severity.Info "raw-html-inline" (Some(html.Line + 1)) "Inline HTML is shown as text, not interpreted."
        [ Inline.RawHtml html.Tag ]
    | :? AutolinkInline as auto ->
        let url = if auto.IsEmail then "mailto:" + auto.Url else auto.Url
        [ Inline.Link(Paths.resolve ctx.Root ctx.Path url, None, [ Inline.Text auto.Url ]) ]
    | :? FootnoteLink as link when not link.IsBackLink ->
        match ctx.Footnotes.TryGetValue link.Footnote with
        | true, (label, ordinal) -> [ Inline.FootnoteRef(label, ordinal) ]
        | _ -> [ Inline.Text "[^?]" ]
    | :? FootnoteLink -> []
    | :? LinkInline as link ->
        let children = convertChildren ctx link
        let target = Paths.resolve ctx.Root ctx.Path (if isNull link.Url then "" else link.Url)
        let title = if String.IsNullOrEmpty link.Title then None else Some link.Title

        match target with
        | Target.Unsafe raw when link.IsImage && Paths.isEmbeddedRaster raw -> ()
        | Target.Unsafe raw ->
            note ctx Severity.Warning "unsafe-link" (Some(link.Line + 1)) $"Link scheme refused: {raw}"
        | Target.Invalid (raw, reason) ->
            note ctx Severity.Warning "invalid-link" (Some(link.Line + 1)) $"Link target '{raw}' {reason}."
        | _ -> ()

        if link.IsImage then
            [ Inline.Image(target, plainText children, title) ]
        else
            [ Inline.Link(target, title, children) ]
    | :? EmphasisInline as emphasis ->
        let children = convertChildren ctx emphasis

        match emphasis.DelimiterChar, emphasis.DelimiterCount with
        | '~', _ -> [ Inline.Strikethrough children ]
        | _, n when n >= 2 -> [ Inline.Strong children ]
        | _ -> [ Inline.Emphasis children ]
    | :? ContainerInline as container ->
        // Unmatched brackets and other delimiters keep their literal text.
        let prefix =
            match container with
            | :? LinkDelimiterInline as d -> [ Inline.Text(d.ToLiteral()) ]
            | :? DelimiterInline as d -> [ Inline.Text(d.ToLiteral()) ]
            | _ -> []

        prefix @ convertChildren ctx container
    | other -> [ Inline.Text(other.ToString()) ]

and private convertChildren ctx (container: ContainerInline) =
    if isNull container then
        []
    elif ctx.InlineDepth >= maxInlineDepth then
        note ctx Severity.Warning "nesting-limit" (Some(container.Line + 1)) $"Inline formatting nested deeper than {maxInlineDepth} levels is shown as plain text."
        [ Inline.Text(container |> Seq.map flattenInline |> String.concat "") ]
    else
        let inner = { ctx with InlineDepth = ctx.InlineDepth + 1 }
        container |> Seq.collect (convertInline inner) |> List.ofSeq

let private inlinesOf ctx (leaf: LeafBlock) =
    if isNull leaf.Inline then [] else convertChildren ctx leaf.Inline

let private alertKind (kind: string) =
    match kind.ToUpperInvariant() with
    | "NOTE" -> Some AlertKind.Note
    | "TIP" -> Some AlertKind.Tip
    | "IMPORTANT" -> Some AlertKind.Important
    | "WARNING" -> Some AlertKind.Warning
    | "CAUTION" -> Some AlertKind.Caution
    | _ -> None

let private alignment (column: TableColumnDefinition) =
    if isNull column then
        Alignment.Default
    else
        match column.Alignment |> Option.ofNullable with
        | Some TableColumnAlign.Left -> Alignment.Left
        | Some TableColumnAlign.Center -> Alignment.Center
        | Some TableColumnAlign.Right -> Alignment.Right
        | _ -> Alignment.Default

let rec private convertBlock (ctx: Context) (anchors: Collections.Generic.Dictionary<string, int>) (block: Markdig.Syntax.Block) : Block list =
    if ctx.BlockDepth > maxBlockDepth then
        note ctx Severity.Warning "nesting-limit" (Some(block.Line + 1)) $"Quotes or lists nested deeper than {maxBlockDepth} levels are shown as source text."
        [ Block.Unsupported("deeply nested content", sourceSlice ctx block.Span) ]
    else
        convertBlockAt { ctx with BlockDepth = ctx.BlockDepth + 1 } anchors block

and private convertBlockAt (ctx: Context) (anchors: Collections.Generic.Dictionary<string, int>) (block: Markdig.Syntax.Block) : Block list =
    let line = Some(block.Line + 1)

    match block with
    | :? YamlFrontMatterBlock -> []
    | :? LinkReferenceDefinitionGroup -> []
    | :? FootnoteGroup -> []
    | :? BlankLineBlock -> []
    | :? HeadingBlock as heading ->
        let content = inlinesOf ctx heading
        let baseSlug = slug (plainText content)

        let anchor =
            match anchors.TryGetValue baseSlug with
            | true, n ->
                anchors[baseSlug] <- n + 1
                $"{baseSlug}-{n}"
            | _ ->
                anchors[baseSlug] <- 1
                baseSlug

        [ Block.Heading(heading.Level, anchor, content) ]
    | :? ParagraphBlock as paragraph -> [ Block.Paragraph(inlinesOf ctx paragraph) ]
    | :? ThematicBreakBlock -> [ Block.ThematicBreak ]
    | :? HtmlBlock as html ->
        note ctx Severity.Info "raw-html-block" line "HTML block is shown as source text, not interpreted."
        [ Block.RawHtml(html.Lines.ToString()) ]
    | :? FencedCodeBlock as code ->
        let info = if String.IsNullOrWhiteSpace code.Info then None else Some code.Info
        [ Block.Code(info, code.Lines.ToString()) ]
    | :? CodeBlock as code -> [ Block.Code(None, code.Lines.ToString()) ]
    | :? Table as table ->
        let columns = table.ColumnDefinitions |> Seq.map alignment |> List.ofSeq

        let cellsOf (row: TableRow) =
            row
            |> Seq.cast<TableCell>
            |> Seq.map (fun cell ->
                cell
                |> Seq.collect (function
                    | :? LeafBlock as leaf -> inlinesOf ctx leaf
                    | other -> [ Inline.Text(sourceSlice ctx other.Span) ])
                |> List.ofSeq)
            |> List.ofSeq

        let rows = table |> Seq.cast<TableRow> |> List.ofSeq
        let header = rows |> List.filter (fun r -> r.IsHeader) |> List.tryHead |> Option.map cellsOf |> Option.defaultValue []
        let body = rows |> List.filter (fun r -> not r.IsHeader) |> List.map cellsOf
        let width = max (List.length header) (body |> List.map List.length |> List.fold max 0)
        let aligned = columns @ List.replicate (max 0 (width - columns.Length)) Alignment.Default |> List.truncate width
        [ Block.Table(aligned, header, body) ]
    | :? AlertBlock as alert ->
        let children = alert |> Seq.collect (convertBlock ctx anchors) |> List.ofSeq

        let kind = alert.Kind
        match alertKind (kind.ToString()) with
        | Some kind -> [ Block.Alert(kind, children) ]
        | None -> [ Block.Quote children ]
    | :? QuoteBlock as quote -> [ Block.Quote(quote |> Seq.collect (convertBlock ctx anchors) |> List.ofSeq) ]
    | :? ListBlock as list ->
        let start =
            if list.IsOrdered then
                match Int32.TryParse(list.OrderedStart) with
                | true, n -> Some n
                | _ -> Some 1
            else
                None

        let items =
            list
            |> Seq.cast<ListItemBlock>
            |> Seq.map (fun item ->
                let task =
                    match Seq.tryHead item with
                    | Some (:? ParagraphBlock as p) when not (isNull p.Inline) ->
                        match p.Inline.FirstChild with
                        | :? TaskList as t -> Some t.Checked
                        | _ -> None
                    | _ -> None

                { Task = task
                  Blocks = item |> Seq.collect (convertBlock ctx anchors) |> List.ofSeq })
            |> List.ofSeq

        [ Block.List(list.IsOrdered, start, items) ]
    | :? ContainerBlock as container ->
        let raw = sourceSlice ctx container.Span
        note ctx Severity.Warning "unsupported-block" line $"Unsupported Markdown construct '{container.GetType().Name}' is shown as source text."
        [ Block.Unsupported(container.GetType().Name, raw) ]
    | other ->
        let raw = sourceSlice ctx other.Span
        note ctx Severity.Warning "unsupported-block" line $"Unsupported Markdown construct '{other.GetType().Name}' is shown as source text."
        [ Block.Unsupported(other.GetType().Name, raw) ]

let private frontMatterOf (ctx: Context) (document: MarkdownDocument) =
    document
    |> Seq.tryPick (function
        | :? YamlFrontMatterBlock as yaml -> Some yaml
        | _ -> None)
    |> Option.map (fun yaml ->
        let raw = yaml.Lines.ToString()

        match Yaml.parse raw with
        | Ok (YamlValue.Mapping fields) -> { Raw = raw; Fields = fields }
        | Ok YamlValue.Null -> { Raw = raw; Fields = [] }
        | Ok _ ->
            note ctx Severity.Warning "front-matter-shape" (Some 1) "Front matter is not a mapping; it is preserved but not interpreted."
            { Raw = raw; Fields = [] }
        | Error message ->
            note ctx Severity.Warning "front-matter-invalid" (Some 1) $"Front matter could not be read ({message}); it is preserved but not interpreted."
            { Raw = raw; Fields = [] })

let rec private headingsOf (blocks: Block list) =
    blocks
    |> List.collect (function
        | Block.Heading (level, anchor, content) -> [ { Level = level; Anchor = anchor; Text = plainText content } ]
        | Block.Quote children
        | Block.Alert (_, children) -> headingsOf children
        | Block.List (_, _, items) -> items |> List.collect (fun i -> headingsOf i.Blocks)
        | _ -> [])

/// Explicit source presentation intent. Other front-matter fields remain available
/// to ordinary Markdown documents, and absent page_type means ordinary narrative.
type PagePresentation =
    { PageType: string
      Section: string option
      Title: string option
      Branding: string option
      ShowTitle: bool
      /// Text columns asked for in print (`columns: 1` or `2`); None leaves the report's setting.
      Columns: int option }

let private presentationFields (frontMatter: FrontMatter option) =
    frontMatter |> Option.map _.Fields |> Option.defaultValue []

let private presentationValue key fields =
    Yaml.field key fields |> Option.bind Yaml.scalar

let private validPageTypes =
    set [ "cover"; "section_divider"; "narrative"; "photographic_exhibit"; "document_exhibit"; "exhibit_register"; "back_page"; "table_of_contents" ]

let private readPresentation frontMatter =
    let fields = presentationFields frontMatter
    let value key = presentationValue key fields
    let pageType = value "page_type" |> Option.defaultValue "narrative"
    { PageType = pageType
      Section = value "section"
      Title = value "title"
      Branding = value "branding"
      ShowTitle = value "show_title" <> Some "false"
      Columns = value "columns" |> Option.bind (function "1" -> Some 1 | "2" -> Some 2 | _ -> None) }

let pagePresentation (doc: Document) = readPresentation doc.FrontMatter

let private presentationErrors frontMatter =
    let fields = presentationFields frontMatter
    let meta = readPresentation frontMatter
    let has key = Yaml.field key fields |> Option.isSome
    [ if has "page_type" && ((presentationValue "page_type" fields |> Option.isNone) || not (validPageTypes.Contains meta.PageType)) then
          yield "Unknown or invalid page_type."
      if has "show_title" && not (List.contains (presentationValue "show_title" fields) [ Some "true"; Some "false" ]) then
          yield "show_title must be true or false."
      if has "columns" && meta.Columns.IsNone then
          yield "columns must be 1 or 2."
      if meta.PageType = "section_divider" then
          if meta.Section |> Option.forall System.String.IsNullOrWhiteSpace then yield "section_divider requires section."
          if meta.Title |> Option.forall System.String.IsNullOrWhiteSpace then yield "section_divider requires title." ]

/// Parses Markdown source text into a Document. Never throws: a parser
/// failure yields a document with a visible Unsupported block and an error.
let parse (root: string) (identity: DocumentIdentity) (source: string) : Document =
    let diagnostics = ResizeArray<Diagnostic>()

    let ctx =
        { Root = root
          Path = identity.Path
          Source = source
          Diagnostics = diagnostics
          Footnotes = Collections.Generic.Dictionary(HashIdentity.Reference)
          InlineDepth = 0
          BlockDepth = 0
          AddedLines = [] }

    let empty =
        { Identity = identity
          SourceTitle = None
          FrontMatter = None
          Blocks = []
          Footnotes = []
          Headings = []
          Diagnostics = []
          ByteLength = Encoding.UTF8.GetByteCount source
          ParserVersion = parserVersion }

    if source.Length > maxDocumentChars then
        { empty with
            Diagnostics = [ Diagnostic.error "document-too-large" (Some identity.Path) $"Document exceeds the {maxDocumentChars}-character limit and was not parsed." ] }
    else
        try
            let prepared, addedLines = separateTables source
            let ctx = { ctx with Source = prepared; AddedLines = addedLines }
            let document = Markdown.Parse(prepared, pipeline)
            let frontMatter = frontMatterOf ctx document
            for message in presentationErrors frontMatter do
                note ctx Severity.Error "page-metadata-invalid" (Some 1) message

            let footnoteGroup =
                document
                |> Seq.tryPick (function
                    | :? FootnoteGroup as g -> Some g
                    | _ -> None)

            let footnoteBlocks =
                footnoteGroup
                |> Option.map (Seq.cast<Markdig.Extensions.Footnotes.Footnote> >> List.ofSeq)
                |> Option.defaultValue []

            footnoteBlocks
            |> List.iteri (fun i footnote -> ctx.Footnotes[footnote] <- ((if String.IsNullOrEmpty footnote.Label then string (i + 1) else footnote.Label.TrimStart('^')), i + 1))

            let anchors = Collections.Generic.Dictionary<string, int>()

            let blocks =
                document
                |> Seq.collect (fun b -> convertBlock ctx anchors b |> List.map (fun converted -> { Line = authoredLine ctx (b.Line + 1); Block = converted }))
                |> List.ofSeq

            let footnotes =
                footnoteBlocks
                |> List.map (fun footnote ->
                    let label, ordinal = ctx.Footnotes[footnote]

                    { Label = label
                      Ordinal = ordinal
                      Blocks = footnote |> Seq.collect (convertBlock ctx anchors) |> List.ofSeq })

            let headings = headingsOf (blocks |> List.map _.Block)

            let title =
                frontMatter
                |> Option.bind (fun fm -> Yaml.field "title" fm.Fields)
                |> Option.bind Yaml.scalar
                |> Option.orElse (
                    // A document that opens with a heading is titled by it,
                    // whatever its level: ordinary notes often start at "##".
                    // Otherwise the first level-1 heading is the title.
                    match blocks |> List.tryHead |> Option.map _.Block, headings with
                    | Some (Block.Heading _), opening :: _ -> Some opening.Text
                    | _ -> headings |> List.tryFind (fun h -> h.Level = 1) |> Option.map _.Text
                )

            { empty with
                SourceTitle = title
                FrontMatter = frontMatter
                Blocks = blocks
                Footnotes = footnotes
                Headings = headings
                Diagnostics = List.ofSeq diagnostics }
        with ex ->
            { empty with
                Blocks = [ { Line = 1; Block = Block.Unsupported("ParseFailure", source) } ]
                Diagnostics = [ Diagnostic.error "parse-failed" (Some identity.Path) $"Markdown parsing failed ({ex.GetType().Name}); the source is shown unformatted." ] }
