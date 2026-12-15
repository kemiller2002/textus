/// A safe semantic element tree: the only output form of Textus projections.
/// Element names and attributes are allowlisted here, URLs are checked here,
/// and text is always text. The browser adapter materializes the tree with
/// createElement/textContent/setAttribute only (no HTML string sinks) and
/// applies the same allowlist again.
module Textus.Core.Html

open System
open System.IO
open System.Text
open System.Text.Json

type Node =
    | Element of tag: string * attributes: (string * string) list * children: Node list
    | Text of string

let allowedTags =
    set
        [ "a"; "abbr"; "article"; "aside"; "b"; "blockquote"; "br"; "button"; "caption"; "code"; "dd"; "del"
          "details"; "div"; "dl"; "dt"; "em"; "fieldset"; "legend"; "figcaption"; "figure"; "footer"; "form"; "h1"; "h2"; "h3"; "h4"
          "h5"; "h6"; "header"; "hr"; "i"; "img"; "input"; "label"; "li"; "main"; "mark"; "nav"; "ol"; "option"
          "p"; "pre"; "progress"; "s"; "section"; "select"; "small"; "span"; "strong"; "sub"; "summary"; "sup"
          "table"; "tbody"; "td"; "textarea"; "tfoot"; "th"; "thead"; "time"; "tr"; "ul"
          // Folio's passive print elements (light DOM custom elements).
          "ef-print-document"; "ef-print-title-page"; "ef-print-section"; "ef-print-header"; "ef-print-footer"
          "ef-print-page-number"; "ef-print-toc"; "ef-print-figure"; "ef-print-table"; "ef-print-code"
          "ef-print-callout"; "ef-print-note"; "ef-print-keep"; "ef-print-break"; "ef-print-back-page" ]

let private allowedAttributes =
    set
        [ "id"; "class"; "href"; "src"; "alt"; "title"; "lang"; "role"; "colspan"; "rowspan"; "scope"; "start"
          "type"; "name"; "value"; "placeholder"; "for"; "checked"; "disabled"; "readonly"; "required"; "open"
          "datetime"; "loading"; "decoding"; "referrerpolicy"; "rel"; "target"; "tabindex"; "hidden"; "max"
          "autocomplete"; "inputmode"; "spellcheck"; "selected"; "multiple"; "size"; "rows"; "download"
          // Folio component attributes
          "break-before"; "break-after"; "page"; "format"; "tone"; "kind"; "label"; "variant" ]

let private allowedPrefixes = [ "aria-"; "data-" ]

let isAllowedAttribute (name: string) =
    allowedAttributes.Contains name
    || (allowedPrefixes |> List.exists (fun p -> name.StartsWith(p, StringComparison.Ordinal))
        && name |> Seq.forall (fun c -> Char.IsAsciiLetterLower c || Char.IsAsciiDigit c || c = '-'))

/// URL attributes accept only http(s), mailto, same-document fragments and
/// site-relative paths. Anything else is dropped.
let isSafeUrl (url: string) =
    let u = url.Trim()

    let lower = u.ToLowerInvariant()

    lower.StartsWith "https://"
    || lower.StartsWith "http://"
    || lower.StartsWith "mailto:"
    || lower.StartsWith "#"
    || (u.Length > 0
        && not (lower.Contains ":" && lower.IndexOf ':' < (match lower.IndexOfAny [| '/'; '?'; '#' |] with -1 -> Int32.MaxValue | i -> i))
        && not (lower.StartsWith "//"))

let private isUrlAttribute name = name = "href" || name = "src"

let private imageData =
    RegularExpressions.Regex("^data:image/(png|jpeg|gif|webp|avif);base64,[A-Za-z0-9+/]+={0,2}$")

/// An image held in memory: a raster image as base64 and nothing else.
/// Accepted as an image's source only, never as a link.
let isImageData (url: string) = imageData.IsMatch url

let private safeAttributes (attributes: (string * string) list) =
    attributes
    |> List.filter (fun (name, value) ->
        isAllowedAttribute name
        && (not (isUrlAttribute name) || isSafeUrl value || (name = "src" && isImageData value)))

// ---------------------------------------------------------------------------
// Construction helpers (a tiny combinator vocabulary).

let el tag attributes children =
    if allowedTags.Contains tag then Element(tag, safeAttributes attributes, children)
    else Element("span", [ "class", "tx-refused-element" ], [ Text $"<{tag}>" ])

let text s = Text s
let cls (c: string) = "class", c
let attr name value = name, value

/// An element that raises a semantic event in the engine when activated.
/// `name` is application vocabulary interpreted only by the F# engine.
let onActivate (name: string) (key: string) = [ "data-tx-event", name; "data-tx-key", key ]

let none : Node list = []
let when' condition (nodes: Node list) = if condition then nodes else []
let opt (f: 'a -> Node list) (value: 'a option) = value |> Option.map f |> Option.defaultValue []

/// Plain text content of a node tree.
let rec textOf (node: Node) =
    match node with
    | Text t -> t
    | Element (_, _, children) -> children |> List.map textOf |> String.concat ""

// ---------------------------------------------------------------------------
// Wire form: text is a JSON string; an element is [tag, {attrs}, ...children]
// (one JSON level per element, well inside Limen's 64-level JSON limit).

let rec private write (w: Utf8JsonWriter) (node: Node) =
    match node with
    | Text t -> w.WriteStringValue t
    | Element (tag, attributes, children) ->
        w.WriteStartArray()
        w.WriteStringValue tag
        w.WriteStartObject()
        attributes |> List.distinctBy fst |> List.iter (fun (k, v) -> w.WriteString(k, v))
        w.WriteEndObject()
        children |> List.iter (write w)
        w.WriteEndArray()

let toJson (node: Node) =
    use stream = new MemoryStream()
    use w = new Utf8JsonWriter(stream)
    write w node
    w.Flush()
    Encoding.UTF8.GetString(stream.ToArray())

/// Serializes to an HTML string. Used only for tests and server-side
/// rendering checks; the browser never receives HTML strings.
let rec toHtml (node: Node) =
    let escape (s: string) =
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;")

    match node with
    | Text t -> escape t
    | Element (tag, attributes, children) ->
        let attrs = attributes |> List.map (fun (k, v) -> $" {k}=\"{escape v}\"") |> String.concat ""

        match tag with
        | "br" | "hr" | "img" | "input" -> $"<{tag}{attrs}>"
        | _ -> $"<{tag}{attrs}>" + (children |> List.map toHtml |> String.concat "") + $"</{tag}>"
