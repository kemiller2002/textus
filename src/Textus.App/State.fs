/// The single authoritative application state (TXT-031). The browser holds
/// only a projection of it.
module Textus.App.State

open Textus.Core
open Textus.Core.Provider
open Textus.Core.Composition
open Textus.App.Route

[<RequireQualifiedAccess>]
type Remote<'a> =
    | Idle
    | Pending
    | Ready of 'a
    | Failed of FetchFailure

module Remote =
    let toOption =
        function
        | Remote.Ready v -> Some v
        | _ -> None

    let isSettled =
        function
        | Remote.Ready _
        | Remote.Failed _ -> true
        | _ -> false

/// Configuration outcome: the usable configuration (or its errors) and every diagnostic.
type ConfigOutcome = Result<ReportConfig.ReportConfig, Diagnostic list> * Diagnostic list

/// One report at one resolved revision. A session's identity (Generation)
/// is part of every correlation id, so answers for an older session are
/// recognized and ignored (TXT-056).
type Session =
    { Generation: int
      Source: Source
      Sha: Remote<string>
      Listing: Remote<TreeListing>
      Config: Remote<ConfigOutcome>
      Documents: Map<string, DocState>
      /// Search indexes of the loaded documents (TXT-019). In memory only,
      /// derived from this session's documents and discarded with it.
      Index: Map<string, Search.DocumentIndex>
      /// When the revision was resolved (ISO 8601, browser clock).
      ResolvedAt: string option }

[<RequireQualifiedAccess>]
type Purpose =
    | ResolveSha of generation: int
    | Listing of generation: int
    | Config of generation: int
    /// Reading the index a project file names; the project file waits for it.
    | Index of generation: int * path: string * pending: ConfigOutcome
    | Document of generation: int * occurrenceId: string * path: string
    | BrowseSha of key: string
    /// Reading one image of a report opened with a reader's token.
    | Image of key: string
    | BrowseListing of key: string
    /// Resolving the approved theme source to a commit (TXT-110).
    | ThemeSha of key: string
    /// Reading a theme's variable file at that commit.
    | ThemeFile of key: string * sha: string

/// The outcome of the last check of a theme source (TXT-113).
[<RequireQualifiedAccess>]
type ThemeStatus =
    | Checking
    | Current
    | Changed
    | Unchanged
    | Invalid of Diagnostic list
    | Unavailable of FetchFailure

/// A complete, validated theme at one commit of the theme source.
type AppliedTheme =
    { Sha: string
      Declarations: Theme.Declaration list
      AppliedAt: string }

/// Styling state, kept apart from content state: a theme has its own
/// source, its own revision and its own refresh, and checking it never
/// fetches or parses a document (TXT-112).
type ThemeState =
    { Key: string
      /// The last valid theme. It stays applied while a newer one is being
      /// checked, and when a newer one turns out to be invalid or unreachable.
      Applied: AppliedTheme option
      Status: ThemeStatus
      CheckedAt: string option }

type Browse =
    { Key: string
      Owner: string
      Repository: string
      Ref: string
      Path: string
      Sha: Remote<string>
      Listing: Remote<TreeListing>
      Selected: string list
      Title: string
      Brand: string }

/// Answers to the HTTP effects the engine requested.
[<RequireQualifiedAccess>]
type HttpAnswer =
    | Response of status: int64 * body: string * headers: Map<string, string>
    | Failed of FetchFailure

type Location =
    { Origin: string
      Path: string }

type Model =
    { Location: Location
      Route: Route
      /// The displayed session.
      Session: Session option
      /// A refresh in progress: becomes the displayed session atomically once
      /// its revision, listing and configuration are settled.
      Incoming: Session option
      NextGeneration: int
      NextCorrelation: int
      Pending: Map<string, Purpose>
      /// Parsed documents by immutable identity (blob SHA or commit+path).
      /// Public content only; protected sessions do not use this cache.
      Cache: Map<string, Document>
      Browse: Browse option
      Theme: ThemeState option
      /// Images of a report opened with the reader's token, as base64, by
      /// repository, commit and path. A private repository's images cannot
      /// be requested by the browser itself, so they are read with the
      /// token and held here: in memory only, and dropped with the token.
      Images: Map<string, Remote<string>>
      HomeInput: string
      HomeRef: string
      HomeError: string option
      /// The reader's own GitHub token for this tab. It lives only here, in
      /// memory: never in an address, in storage or in the rendered tree.
      Token: string option
      TokenError: string option
      /// The reader explicitly accepted labelled incomplete print output.
      AcceptIncomplete: bool
      /// Element to bring into view after the next render, with a sequence
      /// number so the projection can tell a new request from an old one.
      Reveal: (string * int) option
      PrintRequest: int
      Notice: string option
      Now: string }

let initial location route now =
    { Location = location
      Route = route
      Session = None
      Incoming = None
      NextGeneration = 1
      NextCorrelation = 1
      Pending = Map.empty
      Cache = Map.empty
      Browse = None
      Theme = None
      Images = Map.empty
      HomeInput = ""
      HomeRef = ""
      HomeError = None
      Token = None
      TokenError = None
      AcceptIncomplete = false
      Reveal = None
      PrintRequest = 0
      Notice = None
      Now = now }

/// Effects requested of the host. Pure data.
[<RequireQualifiedAccess>]
type Effect =
    | Http of correlation: string * request: Request * sameOriginCredentials: bool
    | Cancel of correlation: string
    | Navigate of replace: bool * url: string
    | Copy of text: string

/// Messages the host delivers.
[<RequireQualifiedAccess>]
type Msg =
    | Located of hash: string
    | Answered of correlation: string * HttpAnswer
    | Activated of name: string * key: string * value: string option * fields: Map<string, string>
    | Rendered

let versions =
    { Snapshot.Versions.Textus = "0.1.0"
      Snapshot.Versions.Forma = "1.6.0"
      Snapshot.Versions.Folio = "0.4.3"
      Snapshot.Versions.Limen = "0.9.1"
      Snapshot.Versions.Parser = Markdown.parserVersion }
