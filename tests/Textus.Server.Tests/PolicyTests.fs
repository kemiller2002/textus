module Textus.Server.Tests.PolicyTests

open Xunit
open Textus.Server
open Textus.Server.Tests.Support

let private refused (json: string) =
    match Policy.parse json with
    | Ok _ -> failwith "policy unexpectedly accepted"
    | Error problems -> problems

let private replace (oldText: string) (newText: string) = policyJson.Replace(oldText, newText)

[<Fact>]
let ``the fixture policy parses with both publications and their readers`` () =
    Assert.Equal(2, policy.Publications.Count)
    let case1 = policy.Publications["case-1"]
    Assert.Equal("textus", case1.Repository)
    Assert.Equal(2, case1.Readers.Length)
    Assert.False(case1.Readers[1].Resources.Contains Policy.ResourceKind.Asset)

[<Fact>]
let ``unknown keys refuse the whole policy`` () =
    let problems = refused (replace "\"version\": 1," "\"version\": 1, \"allowAnonymous\": true,")
    Assert.Contains(problems, fun p -> p.Contains "allowAnonymous")

[<Fact>]
let ``an unsupported version is refused`` () =
    Assert.NotEmpty(refused (replace "\"version\": 1," "\"version\": 2,"))

[<Fact>]
let ``a service principal cannot be a reader`` () =
    Assert.NotEmpty(refused (replace alice "github-installation:678"))
    Assert.NotEmpty(refused (replace alice "github-bot:7"))
    Assert.NotEmpty(refused (replace alice "*"))

[<Fact>]
let ``a repository outside the installation owner is refused`` () =
    Assert.Contains(refused (policyJson.Replace($"\"{owner}/{repository}\"", "\"someone-else/textus\"")), fun p -> p.Contains "installation owner")

[<Fact>]
let ``unknown resource kinds and empty resource lists are refused`` () =
    Assert.NotEmpty(refused (replace "[\"manifest\", \"document\"]" "[\"manifest\", \"everything\"]"))
    Assert.NotEmpty(refused (replace "[\"manifest\", \"document\"]" "[]"))

[<Fact>]
let ``configuration paths cannot escape the repository`` () =
    Assert.NotEmpty(refused (replace $"{fixtureRoot}/textus.report.yaml" "../outside.yaml"))

[<Fact>]
let ``duplicate publication ids are refused`` () =
    Assert.Contains(refused (replace "\"id\": \"case-2\"" "\"id\": \"case-1\""), fun p -> p.Contains "more than once")

[<Fact>]
let ``invalid JSON is refused without echoing content`` () =
    let problems = refused "{ \"version\": 1, secret-looking-text"
    Assert.All(problems, fun p -> Assert.DoesNotContain("secret-looking-text", p))
