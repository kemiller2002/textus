/// The renderer-independent Textus document model. Nothing here knows about
/// GitHub, Forma, Folio or the browser. Source content and generated
/// publication structure are kept distinct: every value in a Document came
/// from the source bytes; everything a report adds is produced later by
/// Composition and Render and is labelled as generated there.
namespace Textus.Core

/// Identifies one acquisition source (a repository, or supplied content).
type SourceId = SourceId of string

/// A resolved source revision. Supplied content has no commit; it is
/// identified by a digest of its bytes instead.
[<RequireQualifiedAccess>]
type Revision =
    | Commit of sha: string
    | SuppliedDigest of sha256: string

/// DocumentIdentity = source ID + revision + normalized relative path.
type DocumentIdentity =
    { Source: SourceId
      Revision: Revision
      Path: string }

[<RequireQualifiedAccess>]
type Severity =
    | Info
    | Warning
    | Error

type Diagnostic =
    { Severity: Severity
      Code: string
      Message: string
      Path: string option
      Line: int option }

module Diagnostic =
    let make severity code path line message =
        { Severity = severity
          Code = code
          Message = message
          Path = path
          Line = line }

    let error code path message = make Severity.Error code path None message
    let warning code path message = make Severity.Warning code path None message
    let info code path message = make Severity.Info code path None message

/// Where a link or image points, decided once at parse time against the
/// originating document path. Nothing is fetched to decide this.
[<RequireQualifiedAccess>]
type Target =
    /// An http(s) or mailto URL outside the source.
    | External of url: string
    /// A path inside the source root (normalized, no leading slash) with an
    /// optional fragment (decoded).
    | Internal of path: string * fragment: string option
    /// A fragment of the same document.
    | Fragment of string
    /// A scheme Textus refuses to render as a link (javascript:, data:, ...).
    | Unsafe of raw: string
    /// A relative path that escapes the permitted root, or cannot be decoded.
    | Invalid of raw: string * reason: string

[<RequireQualifiedAccess>]
type Inline =
    | Text of string
    | Emphasis of Inline list
    | Strong of Inline list
    | Strikethrough of Inline list
    | Code of string
    | Link of target: Target * title: string option * content: Inline list
    | Image of target: Target * alt: string * title: string option
    /// A footnote reference as authored: the source label (e.g. "1") and the
    /// order in which the document's footnotes are defined.
    | FootnoteRef of label: string * ordinal: int
    | LineBreak
    | SoftBreak
    /// Raw inline HTML. Never interpreted; rendered visibly as text.
    | RawHtml of string

[<RequireQualifiedAccess>]
type Alignment =
    | Default
    | Left
    | Center
    | Right

/// GitHub alert kinds ([!NOTE] ...). Unknown kinds stay as quotations.
[<RequireQualifiedAccess>]
type AlertKind =
    | Note
    | Tip
    | Important
    | Warning
    | Caution

[<RequireQualifiedAccess>]
type Block =
    /// level 1-6, the stable document-local anchor, the inline content.
    | Heading of level: int * anchor: string * content: Inline list
    | Paragraph of Inline list
    | List of ordered: bool * start: int option * items: ListItem list
    | Quote of Block list
    | Code of info: string option * text: string
    | Table of alignments: Alignment list * header: Inline list list * rows: Inline list list list
    | ThematicBreak
    | Alert of AlertKind * Block list
    /// Raw HTML blocks are never interpreted: kept and shown as source text.
    | RawHtml of string
    /// Anything the parser produced that Textus does not model. Kept visibly.
    | Unsupported of kind: string * raw: string

and ListItem =
    { Task: bool option
      Blocks: Block list }

/// A top-level block with its 1-based source line.
type SourceBlock = { Line: int; Block: Block }

type Footnote =
    { Label: string
      Ordinal: int
      Blocks: Block list }

[<RequireQualifiedAccess>]
type YamlValue =
    | Null
    | Scalar of string
    | Sequence of YamlValue list
    | Mapping of (string * YamlValue) list

type FrontMatter =
    { Raw: string
      Fields: (string * YamlValue) list }

type HeadingEntry =
    { Level: int
      Anchor: string
      Text: string }

/// A parsed source document. Title is the source's own: front matter
/// `title`, else the heading the document opens with (any level), else the
/// first level-1 heading. None when the source has none of these.
type Document =
    { Identity: DocumentIdentity
      SourceTitle: string option
      FrontMatter: FrontMatter option
      Blocks: SourceBlock list
      Footnotes: Footnote list
      Headings: HeadingEntry list
      Diagnostics: Diagnostic list
      ByteLength: int
      ParserVersion: string }
