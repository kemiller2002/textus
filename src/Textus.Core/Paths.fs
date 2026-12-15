/// Pure path and URL interpretation. Paths are '/'-separated, relative to the
/// source root, exact in case, and never escape the root.
module Textus.Core.Paths

open System

let private splitSegments (path: string) =
    path.Split('/', StringSplitOptions.None) |> Array.toList

/// Normalizes a relative path: removes empty and "." segments and applies
/// "..". Escaping above the root is an error, never clamped.
let normalize (path: string) : Result<string, string> =
    let step acc segment =
        match acc, segment with
        | Error e, _ -> Error e
        | Ok stack, ("" | ".") -> Ok stack
        | Ok [], ".." -> Error "path escapes the permitted root"
        | Ok (_ :: rest), ".." -> Ok rest
        | Ok stack, s -> Ok(s :: stack)

    splitSegments path
    |> List.fold step (Ok [])
    |> Result.map (List.rev >> String.concat "/")

let directoryOf (path: string) =
    match path.LastIndexOf '/' with
    | -1 -> ""
    | i -> path.Substring(0, i)

let fileNameOf (path: string) =
    match path.LastIndexOf '/' with
    | -1 -> path
    | i -> path.Substring(i + 1)

let combine (directory: string) (relative: string) =
    if String.IsNullOrEmpty directory then relative else directory + "/" + relative

let extensionOf (path: string) =
    let name = fileNameOf path

    match name.LastIndexOf '.' with
    | -1
    | 0 -> ""
    | i -> name.Substring(i + 1).ToLowerInvariant()

let isMarkdown path =
    match extensionOf path with
    | "md"
    | "markdown"
    | "mdown" -> true
    | _ -> false

/// A raster image held in memory as a `data:` address the browser can show
/// without a request. The bytes arrive from the host as base64.
let imageDataUrl (path: string) (base64: string) =
    let kind =
        match extensionOf path with
        | "jpg" -> "jpeg"
        | other -> other

    $"data:image/{kind};base64,{base64}"

let isImage path =
    match extensionOf path with
    | "png"
    | "jpg"
    | "jpeg"
    | "gif"
    | "webp"
    | "avif" -> true
    // SVG is deliberately not treated as an inline image: it can carry script.
    | _ -> false

/// Embedded raster images are admitted only in image positions, never links.
let isEmbeddedRaster (value: string) =
    not (isNull value)
    && value.Length <= 2 * 1024 * 1024
    && System.Text.RegularExpressions.Regex.IsMatch(value, @"\Adata:image/(png|jpeg|gif|webp|avif);base64,[A-Za-z0-9+/]+={0,2}\z")

/// Is the path inside the root (or equal to it)? Root "" admits everything.
let isWithin (root: string) (path: string) =
    root = "" || path = root || path.StartsWith(root + "/", StringComparison.Ordinal)

let private tryDecode (text: string) =
    try
        Ok(Uri.UnescapeDataString text)
    with _ ->
        Error "invalid percent-encoding"

let private schemeOf (href: string) =
    let colon = href.IndexOf ':'
    let firstDelimiter = href.IndexOfAny [| '/'; '?'; '#' |]

    if colon > 0 && (firstDelimiter = -1 || colon < firstDelimiter) then
        Some(href.Substring(0, colon).ToLowerInvariant())
    else
        None

let private safeSchemes = set [ "http"; "https"; "mailto" ]

/// Interprets an authored href against the document that contains it.
/// `root` is the report's directory. It no longer limits what a document may
/// point at: a relative path may resolve anywhere in the repository, and a
/// leading '/' is relative to the repository root (GitHub's convention).
let resolve (_root: string) (documentPath: string) (href: string) : Target =
    let href = href.Trim()

    if String.IsNullOrEmpty href then
        Target.Invalid(href, "empty link target")
    else
        match schemeOf href with
        | Some scheme when safeSchemes.Contains scheme -> Target.External href
        | Some _ -> Target.Unsafe href
        | None when href.StartsWith("//", StringComparison.Ordinal) -> Target.External("https:" + href)
        | None when href.StartsWith('#') ->
            match tryDecode (href.Substring 1) with
            | Ok fragment -> Target.Fragment fragment
            | Error reason -> Target.Invalid(href, reason)
        | None ->
            let withoutQuery, fragment =
                match href.IndexOf '#' with
                | -1 -> href, None
                | i -> href.Substring(0, i), Some(href.Substring(i + 1))

            let pathPart =
                match withoutQuery.IndexOf '?' with
                | -1 -> withoutQuery
                | i -> withoutQuery.Substring(0, i)

            let decoded =
                match tryDecode pathPart, fragment |> Option.map tryDecode with
                | Ok p, None -> Ok(p, None)
                | Ok p, Some (Ok f) -> Ok(p, Some f)
                | Error e, _
                | _, Some (Error e) -> Error e

            match decoded with
            | Error reason -> Target.Invalid(href, reason)
            | Ok ("", Some f) -> Target.Fragment f
            | Ok (p, f) ->
                let candidate =
                    if p.StartsWith('/') then p.TrimStart('/')
                    else combine (directoryOf documentPath) p

                // The repository is the limit, not the report's directory
                // (TXT-126): a document may point at a file anywhere in its
                // repository. `normalize` still refuses a path that climbs
                // above the repository itself.
                match normalize candidate with
                | Error reason -> Target.Invalid(href, reason)
                | Ok normalized -> Target.Internal(normalized, f)

/// Percent-encodes each path segment for use in a URL, preserving '/'.
let encodePath (path: string) =
    path.Split('/') |> Array.map Uri.EscapeDataString |> String.concat "/"
