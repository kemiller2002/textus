/// The Limen boundary: messages in, contract-valid messages out.
module Textus.Tests.LimenBridgeTests

open Xunit
open Limen.Contract
open Limen.Contract.Core
open Textus.Engine

let private offer: HostHandshake =
    { Protocol = { Major = Core.Contract.ProtocolVersion; Minor = Core.Contract.ProtocolMinor }
      Contract = { Unit = Core.Contract.Unit; Version = Core.Contract.Version; Fingerprint = Core.Contract.Fingerprint }
      Capabilities = [ Bridge.adaptersOffer ] }

let private browserLocation hash = { Origin = "https://example.test"; Path = "/textus/"; Query = ""; Hash = hash }

[<Fact>]
let ``initialize accepts a host offering the adapters pack and mounts the projection`` () =
    let _, response = Dispatch.transition Dispatch.initialEngine (BrowserToEngineMessage.Initialize([], browserLocation "#/", Some offer))
    Assert.True(match response.Handshake with Some (EngineHandshake.Accepted _) -> true | _ -> false)
    Assert.Contains(response.Effects, fun e -> match e with EffectRequest.Capability c -> c.Capability = CapabilityId "limen.adapters" | _ -> false)
    // The response is valid under the contract codec.
    Assert.True(Result.isOk (Codec.parseEngineToBrowserMessage (Codec.serializeEngineToBrowserMessage response)))

[<Fact>]
let ``a host without the adapters pack is refused`` () =
    let bare = { offer with Capabilities = [] }
    let _, response = Dispatch.transition Dispatch.initialEngine (BrowserToEngineMessage.Initialize([], browserLocation "#/", Some bare))
    Assert.True(match response.Handshake with Some (EngineHandshake.Rejected _) -> true | _ -> false)

[<Fact>]
let ``a report route requests GitHub without credentials`` () =
    let hash = Textus.Tests.Support.configHash
    let _, response = Dispatch.transition Dispatch.initialEngine (BrowserToEngineMessage.Initialize([], browserLocation hash, Some offer))

    let http = response.Effects |> List.choose (function EffectRequest.Http h -> Some h | _ -> None)
    Assert.NotEmpty http
    Assert.All(http, fun h -> Assert.Equal(Some HttpCredentials.Omit, h.Credentials))

[<Fact>]
let ``text bodies arrive as JSON strings and are unwrapped`` () =
    Assert.Equal("abc\n", Bridge.bodyText (RawJson "\"abc\\n\""))

[<Fact>]
let ``adapter events become activations`` () =
    match Bridge.activation "select-open" (RawJson """{"key":"","fields":{"title":"T"}}""") with
    | Some (Textus.App.State.Msg.Activated (name, _, _, fields)) ->
        Assert.Equal("select-open", name)
        Assert.Equal(Some "T", fields.TryFind "title")
    | other -> failwithf "unexpected %A" other
