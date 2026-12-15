/// Pure translation between the Limen contract and the Textus application.
/// No state lives here: every function maps values to values.
module Textus.Engine.Bridge

open System
open System.IO
open System.Text
open System.Text.Json
open Limen.Contract
open Limen.Contract.Core
open Limen.Contract.Adapters
open Textus.Core
open Textus.Core.Provider
open Textus.App
open Textus.App.State

/// The governed adapter that materializes the projected semantic tree.
let adapterId = "textus.document"
let adapterVersion = 1L
let slotName = "textus"

let adaptersOffer: CapabilityOffer =
    { Id = CapabilityId Adapters.Contract.Unit
      Version = Adapters.Contract.Version
      Fingerprint = Adapters.Contract.Fingerprint }

let requirements =
    { Limen.Guest.Handshake.coreOnly with Required = [ adaptersOffer ] }

let requestTimeoutMs = 30000L

/// Response headers the provider needs to classify rate limiting.
let observedHeaders = [ "x-ratelimit-remaining"; "x-ratelimit-reset"; "retry-after"; "content-type" ]

/// A reader's token travels only as a bearer header, and only on a request
/// the application marked for it (GitHub API requests; see GitHub.authorize).
let private headersOf (request: Request) =
    [ request.Accept |> Option.map (fun accept -> "Accept", accept)
      request.Bearer |> Option.map (fun token -> "Authorization", "Bearer " + token) ]
    |> List.choose id
    |> function
        | [] -> None
        | headers -> Some(Map.ofList headers)

let private httpEffect (correlation: string) (request: Request) (sameOrigin: bool) =
    EffectRequest.Http
        { CorrelationId = CorrelationId correlation
          Method = HttpMethod.Get
          Url = request.Url
          Headers = headersOf request
          Body = None
          TimeoutMs = requestTimeoutMs
          Response = Some(if wantsBytes request then HttpResponseKind.Base64 else HttpResponseKind.Text)
          ResponseHeaders = Some observedHeaders
          // Public sources never carry cookies; the protected backend is
          // same-origin and authenticated by its own session cookie.
          Credentials = Some(if sameOrigin then HttpCredentials.SameOrigin else HttpCredentials.Omit)
          Xsrf = None }

let adapterRequest (correlation: string) (request: AdaptersRequest) =
    EffectRequest.Capability
        { CorrelationId = CorrelationId correlation
          Capability = CapabilityId Adapters.Contract.Unit
          Version = Adapters.Contract.Version
          Request = RawJson(Adapters.Codec.serializeAdaptersRequest request) }

let mountRequest (correlation: string) (props: string) =
    adapterRequest
        correlation
        (AdaptersRequest.Mount(
            { Name = slotName; Key = None },
            { Id = adapterId; Version = adapterVersion },
            RawJson props
        ))

let updateRequest (correlation: string) (instance: InstanceId) (props: string) =
    adapterRequest correlation (AdaptersRequest.Update(instance, RawJson props))

/// Application effects become Limen effect requests; cancellations are
/// reported separately because the contract carries them out of band.
let effects (applicationEffects: Effect list) =
    let requests =
        applicationEffects
        |> List.choose (function
            | Effect.Http (correlation, request, sameOrigin) -> Some(httpEffect correlation request sameOrigin)
            | Effect.Navigate (replace, url) ->
                let id = CorrelationId $"nav-{Guid.NewGuid():N}"
                Some(EffectRequest.Navigation(if replace then NavigationEffectRequest.Replace(id, url) else NavigationEffectRequest.Push(id, url)))
            | Effect.Copy text -> Some(EffectRequest.Clipboard { CorrelationId = CorrelationId $"copy-{Guid.NewGuid():N}"; Text = text })
            | Effect.Cancel _ -> None)

    let cancellations =
        applicationEffects
        |> List.choose (function
            | Effect.Cancel correlation -> Some(CorrelationId correlation)
            | _ -> None)

    requests, cancellations

/// A text response arrives as a JSON string value; anything else is passed
/// through unchanged so the provider can report it as invalid data.
let bodyText (RawJson raw) =
    try
        use document = JsonDocument.Parse raw

        match document.RootElement.ValueKind with
        | JsonValueKind.String -> document.RootElement.GetString()
        | _ -> raw
    with _ ->
        raw

let answer (outcome: EffectOutcome) =
    match outcome with
    | EffectOutcome.Success (status, body, headers) ->
        let headers =
            headers
            |> Option.defaultValue Map.empty
            |> Map.toList
            |> List.map (fun (k, v) -> k.ToLowerInvariant(), v)
            |> Map.ofList

        HttpAnswer.Response(status, bodyText body, headers)
    | EffectOutcome.Failure (HttpFailureReason.TooLarge, _) -> HttpAnswer.Failed FetchFailure.TooLarge
    | EffectOutcome.Failure (HttpFailureReason.Aborted, _) -> HttpAnswer.Failed FetchFailure.Cancelled
    | EffectOutcome.Failure (reason, status) ->
        let detail =
            match status with
            | Some code -> $"{Codec.wireHttpFailureReason reason} (status {code})"
            | None -> Codec.wireHttpFailureReason reason

        HttpAnswer.Failed(FetchFailure.Unavailable detail)
    | EffectOutcome.Cancelled -> HttpAnswer.Failed FetchFailure.Cancelled
    | EffectOutcome.OutcomeUnknown _ -> HttpAnswer.Failed(FetchFailure.Unavailable "the connection was lost")

/// Adapter event payload: `{ "key": .., "value": .., "fields": { .. } }`.
let activation (name: string) (RawJson data) =
    try
        use document = JsonDocument.Parse data
        let root = document.RootElement

        let str (property: string) =
            match root.ValueKind with
            | JsonValueKind.Object ->
                match root.TryGetProperty property with
                | true, v when v.ValueKind = JsonValueKind.String -> Some(v.GetString())
                | _ -> None
            | _ -> None

        let fields =
            match root.ValueKind with
            | JsonValueKind.Object ->
                match root.TryGetProperty "fields" with
                | true, v when v.ValueKind = JsonValueKind.Object ->
                    v.EnumerateObject()
                    |> Seq.choose (fun p -> if p.Value.ValueKind = JsonValueKind.String then Some(p.Name, p.Value.GetString()) else None)
                    |> Map.ofSeq
                | _ -> Map.empty
            | _ -> Map.empty

        Some(Msg.Activated(name, str "key" |> Option.defaultValue "", str "value", fields))
    with _ ->
        None

/// The adapter's props: everything the projection decided, as one JSON value.
let props (model: Model) =
    let tree = Html.toJson (Views.view model)
    use stream = new MemoryStream()

    (
        use w = new Utf8JsonWriter(stream)
        w.WriteStartObject()
        w.WriteString("title", Views.title model)

        match model.Reveal with
        | Some (id, seq) ->
            w.WriteStartObject "reveal"
            w.WriteString("id", id)
            w.WriteNumber("seq", seq)
            w.WriteEndObject()
        | None -> w.WriteNull "reveal"

        w.WriteNumber("print", model.PrintRequest)
        w.WritePropertyName "tree"
        w.WriteRawValue(tree, true)
        w.WriteEndObject()
    )

    Encoding.UTF8.GetString(stream.ToArray())
