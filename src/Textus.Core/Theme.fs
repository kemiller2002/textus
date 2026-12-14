/// Runtime theme sources (TXT-103, TXT-109 to TXT-113).
///
/// A theme is a file of CSS custom-property definitions kept in an approved
/// theme repository, outside Textus and outside the report's content. It is
/// retrieved at run time at a resolved commit and read here as data: a list
/// of (token, value, medium) triples. It is never treated as a stylesheet.
/// Selectors, rules, imports, URLs and unknown tokens are refused, and one
/// refusal refuses the whole theme, so a theme is applied completely or not
/// at all. The browser adapter receives only the validated triples.
///
/// Theme retrieval is a trust boundary of its own. A report names a theme
/// by key; the key resolves inside the approved theme source and nowhere
/// else, so neither a report's Markdown, its configuration nor an address
/// can supply CSS or point at another repository.
module Textus.Core.Theme

open System
open System.Text.Json
open System.Text.RegularExpressions

[<RequireQualifiedAccess>]
type Media =
    | All
    | Screen
    | Print

type Declaration =
    { Name: string
      Value: string
      Media: Media }

/// Where approved themes live. One directory per theme key.
type ThemeSource =
    { Owner: string
      Repository: string
      Ref: string
      Directory: string }

/// The approved theme source of this deployment. Themes are added, changed
/// and removed there with no change to Textus. Changing which repository is
/// approved is a deployment decision (blocker B-013): it is the one thing a
/// theme cannot do for itself.
let approvedSource =
    { Owner = "kemiller2002"
      Repository = "textus"
      Ref = "HEAD"
      Directory = "themes" }

let private keyPattern = Regex(@"^[a-z0-9][a-z0-9-]{0,62}$", RegexOptions.Compiled)

let validKey (key: string) = keyPattern.IsMatch key

/// A report's brand reference may name a theme after '@':
/// "helix-note@clinic-warm" is the trusted brand "helix-note" presented
/// with the approved theme "clinic-warm".
let splitBrand (brand: string) : string * string option =
    match brand.IndexOf '@' with
    | -1 -> brand, None
    | i -> brand.Substring(0, i), Some(brand.Substring(i + 1))

/// The one file a theme is read from.
type Location =
    { Owner: string
      Repository: string
      Ref: string
      Path: string }

let location (owner: string) (repository: string) (reference: string) (path: string) : Location =
    { Owner = owner; Repository = repository; Ref = reference; Path = path }

/// A report's project file may name a styling file of its own instead of an
/// approved theme (TXT-127). Its key is the file's path in the report's
/// repository. An approved key never contains '.' or '/', so the two kinds
/// of key cannot be confused.
let isProjectFile (key: string) =
    not (isNull key) && key.EndsWith(".css", System.StringComparison.Ordinal) && not (validKey key)

/// The variable file of a theme, relative to the theme repository.
let variablesPath (source: ThemeSource) (key: string) = $"{source.Directory}/{key}/variables.css"

/// Where an approved theme is read from.
let approvedLocation (key: string) : Location =
    location approvedSource.Owner approvedSource.Repository approvedSource.Ref (variablesPath approvedSource key)

let maxBytes = 65536
let maxDeclarations = 400
let maxValueLength = 200

let private error code message = Diagnostic.error code (Some "variables.css") message

let private prefixes = [ "--forma-"; "--ef-print-"; "--tx-" ]

let private allowedFunctions =
    set [ "var"; "calc"; "min"; "max"; "clamp"; "rgb"; "rgba"; "hsl"; "hsla"; "oklch"; "oklab"; "color-mix"; "light-dark" ]

let private valueCharacters = Regex(@"^[A-Za-z0-9#%.,()\s\-+*/""'_]+$", RegexOptions.Compiled)
let private functionCall = Regex(@"([A-Za-z-]+)\(", RegexOptions.Compiled)
let private varReference = Regex(@"var\(\s*(--[a-z0-9-]+)", RegexOptions.Compiled)
let private number = Regex(@"\d+(?:\.\d+)?", RegexOptions.Compiled)
let private colourValue = Regex(@"^(#[0-9a-fA-F]{3,8}|(rgb|rgba|hsl|hsla|oklch|oklab|color-mix|light-dark|var)\(.*\)|[A-Za-z]+)$", RegexOptions.Compiled)

let private balanced (value: string) =
    value
    |> Seq.fold (fun depth c -> if depth < 0 then depth elif c = '(' then depth + 1 elif c = ')' then depth - 1 else depth) 0
    |> (=) 0

[<RequireQualifiedAccess>]
type private Kind =
    | Colour
    | Dimension
    | Other

let private kindOf (name: string) =
    let has (part: string) = name.Contains part

    // Checked against the shipped default of every inventory token: a rule or
    // border "accent" is a width, not a colour.
    if has "-rule-" || has "-border-width" then
        Kind.Dimension
    elif has "-color" || has "-surface" || name.EndsWith "-text" || name.EndsWith "-muted" || name.EndsWith "-accent" || name = "--ef-print-rule" then
        Kind.Colour
    elif name.EndsWith "-page-size" then
        Kind.Other // a paper name such as Letter or A4
    elif has "-size" || has "-space" || has "-gap" || has "-padding" || has "-margin" || has "-width" || has "-radius" || has "-inset" || has "-measure" || has "-offset" then
        Kind.Dimension
    else
        Kind.Other

/// Why a value may not be used, if it may not.
let private valueProblem (name: string) (value: string) : string option =
    let lower = value.ToLowerInvariant()

    if value = "" then Some "has no value"
    elif value.Length > maxValueLength then Some $"is longer than {maxValueLength} characters"
    elif not (valueCharacters.IsMatch value) then Some "contains characters that are not allowed in a token value"
    elif lower.Contains "url(" || lower.Contains "expression(" || lower.Contains "image(" || lower.Contains "javascript" then Some "refers to an external or executable resource"
    elif not (balanced value) then Some "has unbalanced parentheses"
    else
        let unknownFunction =
            functionCall.Matches value |> Seq.map (fun m -> m.Groups[1].Value.ToLowerInvariant()) |> Seq.tryFind (fun f -> not (allowedFunctions.Contains f))

        let unknownReference =
            varReference.Matches value |> Seq.map (fun m -> m.Groups[1].Value) |> Seq.tryFind (fun r -> not (TokenInventory.names.Contains r))

        let tooLarge =
            number.Matches value |> Seq.exists (fun m -> match Double.TryParse(m.Value, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture) with | true, n -> n > 2000.0 | _ -> true)

        match unknownFunction, unknownReference, kindOf name with
        | Some f, _, _ -> Some $"uses the function '{f}', which themes may not use"
        | _, Some r, _ -> Some $"refers to '{r}', which is not a token of the installed Forma, Folio or Textus releases"
        | _, _, Kind.Colour when not (colourValue.IsMatch(value.Trim())) -> Some "is not a colour"
        | _, _, Kind.Dimension when tooLarge -> Some "has a number outside the permitted range"
        | _, _, Kind.Dimension when not (Seq.exists Char.IsDigit value) && not (lower.Contains "var(") && lower <> "none" && lower <> "auto" -> Some "is not a length or number"
        | _ -> None

let private comments = Regex(@"/\*.*?\*/", RegexOptions.Singleline ||| RegexOptions.Compiled)

let private block =
    Regex(
        @"\G\s*(?:@media\s+(?<medium>print|screen)\s*\{\s*:root\s*\{(?<inner>[^{}]*)\}\s*\}|:root\s*\{(?<plain>[^{}]*)\})",
        RegexOptions.Compiled
    )

let private declaration = Regex(@"^(--[a-z0-9-]+)\s*:\s*(.+)$", RegexOptions.Singleline ||| RegexOptions.Compiled)

/// The blocks of a variable file: (medium, body) pairs, or the text that is
/// not a permitted block.
let rec private blocks (text: string) (at: int) (found: (Media * string) list) : Result<(Media * string) list, string> =
    if text.Substring(at).Trim() = "" then
        Ok(List.rev found)
    else
        let m = block.Match(text, at)

        if not m.Success || m.Length = 0 then
            let rest = text.Substring(at).Trim()
            Error(if rest.Length > 60 then rest.Substring(0, 60) + "..." else rest)
        else
            let medium =
                match m.Groups["medium"].Value with
                | "print" -> Media.Print
                | "screen" -> Media.Screen
                | _ -> Media.All

            let body = if m.Groups["inner"].Success then m.Groups["inner"].Value else m.Groups["plain"].Value
            blocks text (at + m.Length) ((medium, body) :: found)

let private declarationsOf (medium: Media, body: string) : Result<Declaration, Diagnostic> list =
    body.Split(';')
    |> Array.map _.Trim()
    |> Array.filter ((<>) "")
    |> List.ofArray
    |> List.map (fun entry ->
        let m = declaration.Match entry

        if not m.Success then
            let shown = if entry.Length > 60 then entry.Substring(0, 60) + "..." else entry
            Error(error "theme-declaration" $"'{shown}' is not a custom-property definition. A theme file contains only definitions such as --forma-color-accent-primary: #1f4e79;")
        else
            let name = m.Groups[1].Value
            let value = Regex.Replace(m.Groups[2].Value.Trim(), @"\s+", " ")

            if not (prefixes |> List.exists (fun (p: string) -> name.StartsWith p)) || not (TokenInventory.names.Contains name) then
                Error(error "theme-unknown-token" $"'{name}' is not a token of the installed Forma, Folio or Textus releases, so a theme may not set it.")
            else
                match valueProblem name value with
                | Some problem -> Error(error "theme-value" $"The value of '{name}' {problem}.")
                | None -> Ok { Name = name; Value = value; Media = medium })

/// Tokens that refer to themselves through other tokens of the same theme.
let private cycles (declarations: Declaration list) : string list =
    let references =
        declarations
        |> List.groupBy _.Name
        |> List.map (fun (name, group) -> name, group |> List.collect (fun d -> varReference.Matches d.Value |> Seq.map (fun m -> m.Groups[1].Value) |> List.ofSeq) |> List.distinct)
        |> Map.ofList

    let rec reaches (target: string) (visited: Set<string>) (from: string) =
        match references.TryFind from with
        | None -> false
        | Some next -> next |> List.exists (fun n -> n = target || (not (visited.Contains n) && reaches target (visited.Add n) n))

    references |> Map.toList |> List.map fst |> List.filter (fun name -> reaches name (Set.singleton name) name)

/// Reads a theme variable file as data. Ok carries every declaration; Error
/// carries every reason the theme is refused. There is no partial result.
let parse (text: string) : Result<Declaration list, Diagnostic list> =
    if isNull text || text.Trim() = "" then
        Error [ error "theme-empty" "The theme file is empty." ]
    elif Text.Encoding.UTF8.GetByteCount text > maxBytes then
        Error [ error "theme-too-large" $"The theme file is larger than {maxBytes} bytes." ]
    else
        match blocks (comments.Replace(text, "")) 0 [] with
        | Error rest ->
            Error [ error "theme-structure" $"A theme file may contain only ':root {{ ... }}' blocks of custom-property definitions, optionally inside '@media print' or '@media screen'. This is not one: {rest}" ]
        | Ok found ->
            let results = found |> List.collect declarationsOf
            let problems = results |> List.choose (function Error d -> Some d | Ok _ -> None)
            let declarations = results |> List.choose (function Ok d -> Some d | Error _ -> None)

            let duplicates =
                declarations |> List.countBy (fun d -> d.Name, d.Media) |> List.filter (fun (_, n) -> n > 1) |> List.map (fun ((name, _), _) -> error "theme-duplicate" $"'{name}' is defined more than once for the same medium.")

            let cyclic = cycles declarations |> List.map (fun name -> error "theme-cycle" $"'{name}' refers to itself through other tokens.")

            let size =
                if declarations.IsEmpty && problems.IsEmpty then [ error "theme-empty" "The theme file defines no tokens." ]
                elif declarations.Length > maxDeclarations then [ error "theme-too-large" $"The theme defines more than {maxDeclarations} tokens." ]
                else []

            match problems @ duplicates @ cyclic @ size with
            | [] -> Ok declarations
            | all -> Error all

let private mediaName =
    function
    | Media.All -> "all"
    | Media.Screen -> "screen"
    | Media.Print -> "print"

/// The validated theme as the browser adapter receives it: a JSON array of
/// [token, value, medium] triples. Data, never CSS text.
let encode (declarations: Declaration list) : string =
    // Written explicitly: reflection-based serialization is disabled in the
    // trimmed WebAssembly build.
    use stream = new IO.MemoryStream()
    use w = new Utf8JsonWriter(stream)
    w.WriteStartArray()

    declarations
    |> List.iter (fun d ->
        w.WriteStartArray()
        w.WriteStringValue d.Name
        w.WriteStringValue d.Value
        w.WriteStringValue(mediaName d.Media)
        w.WriteEndArray())

    w.WriteEndArray()
    w.Flush()
    Text.Encoding.UTF8.GetString(stream.ToArray())
