/// The Limen dispatch entry point. This module owns the one mutable cell that
/// holds the single authoritative application state; every transition inside
/// it is the pure `Update.update`.
module Textus.Engine.Dispatch

open System
open Limen.Contract
open Limen.Contract.Core
open Limen.Contract.Adapters
open Textus.App
open Textus.App.State

/// Where the projection surface is in its lifecycle.
type Surface =
    | Unmounted
    | Mounting of correlation: string
    | Mounted of instance: InstanceId * lastProps: string

type Engine =
    { Model: Model option
      Surface: Surface
      Sequence: int }

let initialEngine = { Model = None; Surface = Unmounted; Sequence = 0 }

let private now () = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")

let private nextCorrelation engine prefix =
    let sequence = engine.Sequence + 1
    { engine with Sequence = sequence }, $"{prefix}-{sequence}"

/// Bring the projection surface up to date with the model: mount once, then
/// send props only when the projection actually changed.
let private project (engine: Engine) =
    match engine.Model with
    | None -> engine, []
    | Some model ->
        match engine.Surface with
        | Unmounted ->
            let engine, correlation = nextCorrelation engine "mount"
            { engine with Surface = Mounting correlation }, [ Bridge.mountRequest correlation (Bridge.props model) ]
        | Mounting _ -> engine, []
        | Mounted (instance, last) ->
            let props = Bridge.props model

            if props = last then
                engine, []
            else
                let engine, correlation = nextCorrelation engine "update"
                { engine with Surface = Mounted(instance, props) }, [ Bridge.updateRequest correlation instance props ]

let private step (engine: Engine) (msg: Msg) =
    match engine.Model with
    | None -> engine, [], []
    | Some model ->
        let model, effects = Update.update (now ()) msg model
        let requests, cancellations = Bridge.effects effects
        { engine with Model = Some model }, requests, cancellations

let private respond handshake (engine: Engine, requests, cancellations) =
    let engine, projection = project engine

    engine,
    { View = Map.empty
      Effects = requests @ projection
      Cancellations = cancellations
      Handshake = handshake }

let private location (l: BrowserLocation) : Location = { Origin = l.Origin; Path = l.Path }

/// One Limen message in, the next engine and one Limen response out. Pure.
let transition (engine: Engine) (message: BrowserToEngineMessage) =
    match message with
    | BrowserToEngineMessage.Initialize (_, browserLocation, offer) ->
        let handshake = Limen.Guest.Handshake.answer offer Bridge.requirements

        match handshake with
        | EngineHandshake.Accepted _ ->
            let model = State.initial (location browserLocation) Route.Route.Home (now ())
            let engine = { initialEngine with Model = Some model }
            respond (Some handshake) (step engine (Msg.Located browserLocation.Hash))
        | EngineHandshake.Rejected _ -> respond (Some handshake) (initialEngine, [], [])
    | BrowserToEngineMessage.LocationChanged browserLocation -> respond None (step engine (Msg.Located browserLocation.Hash))
    | BrowserToEngineMessage.EffectResult (EffectResult.HttpResult (CorrelationId correlation, outcome)) ->
        respond None (step engine (Msg.Answered(correlation, Bridge.answer outcome)))
    | BrowserToEngineMessage.EffectResult (EffectResult.CapabilityResult (CorrelationId correlation, _, _, outcome)) ->
        match engine.Surface, outcome with
        | Mounting expected, CapabilityOutcome.Completed result when expected = correlation ->
            match Adapters.Codec.parseAdaptersResult (let (RawJson r) = result in r) with
            | Ok (AdaptersResult.Mounted instance) ->
                // Mounted with the props of the mount request; send the current
                // projection if the model moved on meanwhile.
                respond None ({ engine with Surface = Mounted(instance, "") }, [], [])
            | Ok (AdaptersResult.SlotOccupied instance) -> respond None ({ engine with Surface = Mounted(instance, "") }, [], [])
            | _ -> respond None ({ engine with Surface = Unmounted }, [], [])
        | _ -> respond None (engine, [], [])
    | BrowserToEngineMessage.EffectResult (EffectResult.NavigationResult (_, NavigationOutcome.Success browserLocation)) ->
        // History API navigations raise no popstate; the result carries the
        // new location, which is routed exactly like a browser navigation.
        respond None (step engine (Msg.Located browserLocation.Hash))
    | BrowserToEngineMessage.EffectResult _ -> respond None (engine, [], [])
    | BrowserToEngineMessage.CapabilityFact (CapabilityId unit, _, RawJson fact) when unit = Adapters.Contract.Unit ->
        match Adapters.Codec.parseAdaptersFact fact with
        | Ok (AdaptersFact.AdapterEvent (_, name, data)) ->
            match Bridge.activation name data with
            | Some msg -> respond None (step engine msg)
            | None -> respond None (engine, [], [])
        | Ok (AdaptersFact.SlotRemoved _)
        | Ok (AdaptersFact.AdapterFaulted _) -> respond None ({ engine with Surface = Unmounted }, [], [])
        | Error _ -> respond None (engine, [], [])
    | BrowserToEngineMessage.CapabilityFact _
    | BrowserToEngineMessage.Event _ -> respond None (engine, [], [])

let mutable private cell = initialEngine

/// The [JSExport] shim calls this with one serialized Limen message.
let handle (messageJson: string) =
    match Codec.parseBrowserToEngineMessage messageJson with
    | Ok message ->
        let engine, response = transition cell message
        cell <- engine
        Codec.serializeEngineToBrowserMessage response
    | Error error -> failwith $"Browser message outside the Limen contract at {error.Path}: expected {error.Expected}, found {error.Found}"
