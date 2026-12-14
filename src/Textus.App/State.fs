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
    | Document of generation: int * occurrenceId: string * path: string
    | BrowseSha of key: string
    | BrowseListing of key: string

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
      HomeInput: string
      HomeRef: string
      HomeError: string option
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
      HomeInput = ""
      HomeRef = ""
      HomeError = None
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
