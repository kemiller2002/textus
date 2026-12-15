/// A reader's own GitHub token: where it may travel and where it must never
/// appear. The token used here is made up at run time and opens nothing.
module Textus.Tests.TokenTests

open System
open Xunit
open Limen.Contract.Core
open Textus.Core.Provider
open Textus.App
open Textus.App.State
open Textus.Engine
open Textus.Tests.Support

let private token = "github_pat_" + String('x', 24)
let private privateHash = "#/report?gh=acme/casework&ref=main&dir=examples/ordinary-markdown-synthetic&brand=textus"

let private privateRepository () =
    { FakeGitHub.create (filesUnder ordinaryRoot) with
        Owner = "acme"
        Repository = "casework"
        Token = Some token }

let private home () = State.initial location (Route.parse "#/") now

let private withToken (model: Model) =
    Update.update now (Msg.Activated("token-set", "", None, Map.ofList [ "token", token ])) model |> fst

let private httpRequests (effects: Effect list) =
    effects |> List.choose (function Effect.Http (_, r, _) -> Some r | _ -> None)

let private plain url : Request = { Url = url; Accept = None; Bearer = None; Text = true }

[<Fact>]
let ``only something shaped like a personal access token is accepted`` () =
    Assert.Equal(Ok token, GitHub.parseToken $"  {token}\n")
    Assert.True(Result.isOk (GitHub.parseToken ("ghp_" + String('a', 36))))

    for refused in [ ""; "   "; "password"; "github_pat_short"; token + " extra"; token + "\r\nX-Injected: 1"; "Bearer " + token; null ] do
        Assert.True(Result.isError (GitHub.parseToken refused), $"accepted: {refused}")

[<Fact>]
let ``without a token every request passes through unchanged`` () =
    let request = GitHub.rawRequest "o" "r" "abc" "a b/c.md"
    Assert.Equal(request, GitHub.authorize None request)

[<Fact>]
let ``a token is attached to GitHub API requests and to no other host`` () =
    let api = GitHub.authorize (Some token) (GitHub.commitRequest "o" "r" "main")
    Assert.Equal(Some token, api.Bearer)

    for elsewhere in [ "api/reports/x/manifest"; "https://example.test/api.github.com/"; "https://api.github.com.example.test/x"; "http://api.github.com/x"; "https://github.com/o/r" ] do
        let request = GitHub.authorize (Some token) (plain elsewhere)
        Assert.True request.Bearer.IsNone
        Assert.Equal(elsewhere, request.Url)

[<Fact>]
let ``with a token a raw file read becomes the API read of the same file at the same commit`` () =
    let request = GitHub.authorize (Some token) (GitHub.rawRequest "o" "r" "abc123" "notes/a b.md")
    Assert.Equal("https://api.github.com/repos/o/r/contents/notes/a%20b.md?ref=abc123", request.Url)
    Assert.Equal(Some "application/vnd.github.raw+json", request.Accept)
    Assert.Equal(Some token, request.Bearer)

[<Fact>]
let ``a private repository opened without a token fails closed and says what to do`` () =
    let model, effects = openRoute (privateRepository ()) privateHash
    Assert.True(model.Session |> Option.bind Update.publicationOf |> Option.isNone)
    Assert.All(httpRequests effects, fun r -> Assert.True r.Bearer.IsNone)
    Assert.Contains("data-tx-private-hint=\"no-token\"", rendered model)

[<Fact>]
let ``a private repository opens with the reader's token, which goes only to the GitHub API`` () =
    let gh = privateRepository ()
    let model, effects = navigate gh privateHash (withToken (home ()))
    Assert.Equal(9, (publication model).Occurrences.Length)

    let requests = httpRequests effects
    Assert.NotEmpty requests
    Assert.All(requests, fun r -> Assert.StartsWith("https://api.github.com/", r.Url))
    Assert.All(requests, fun r -> Assert.Equal(Some token, r.Bearer))

    // A document is really read and rendered.
    let model, more = navigate gh (privateHash + "&view=combined") model
    Assert.All(httpRequests more, fun r -> Assert.StartsWith("https://api.github.com/", r.Url))
    Assert.Contains("tx-article", rendered model)

[<Fact>]
let ``an address that failed without a token is asked again once a token is entered`` () =
    let gh = privateRepository ()
    let failed, _ = openRoute gh privateHash
    let home, _ = navigate gh "#/" failed
    let model, effects = navigate gh privateHash (withToken home)
    Assert.NotEmpty(httpRequests effects)
    Assert.Equal(9, (publication model).Occurrences.Length)

[<Fact>]
let ``the token never appears in an address, a navigation or the rendered page`` () =
    let gh = privateRepository ()
    let start = withToken (home ())
    Assert.DoesNotContain(token, rendered start)
    Assert.Contains("data-tx-token=\"set\"", rendered start)
    Assert.DoesNotContain("name=\"token\"", rendered start)

    let model, effects = navigate gh (privateHash + "&view=combined") start
    Assert.DoesNotContain(token, rendered model)
    Assert.All(httpRequests effects, fun r -> Assert.DoesNotContain(token, r.Url))

    for effect in effects do
        match effect with
        | Effect.Navigate (_, url) -> Assert.DoesNotContain(token, url)
        | Effect.Copy text -> Assert.DoesNotContain(token, text)
        | _ -> ()

    Assert.DoesNotContain(token, Update.configurationText model |> Option.defaultValue "")

[<Fact>]
let ``a wrong token is rejected by GitHub and the reader is told`` () =
    let gh = { privateRepository () with Token = Some("github_pat_" + String('y', 24)) }
    let model, _ = navigate gh privateHash (withToken (home ()))
    Assert.True(model.Session |> Option.bind Update.publicationOf |> Option.isNone)
    Assert.Contains("data-tx-private-hint=\"rejected\"", rendered model)

[<Fact>]
let ``something that is not a token is refused and nothing is kept`` () =
    let model, effects = Update.update now (Msg.Activated("token-set", "", None, Map.ofList [ "token", "hunter2" ])) (home ())
    Assert.True model.Token.IsNone
    Assert.Empty(httpRequests effects)
    Assert.Contains("does not look like a GitHub personal access token", rendered model)
    Assert.DoesNotContain("hunter2", rendered model)

[<Fact>]
let ``forgetting the token drops it and everything read with it`` () =
    let gh = privateRepository ()
    let model, _ = navigate gh (privateHash + "&view=combined") (withToken (home ()))
    Assert.False model.Cache.IsEmpty
    let model, _ = navigate gh "#/" model
    let model, _ = activate gh "token-forget" "" model

    Assert.True model.Token.IsNone
    Assert.True model.Cache.IsEmpty
    Assert.True model.Session.IsNone
    Assert.Contains("data-tx-token=\"unset\"", rendered model)

    // The same address now fails closed again, with no credential sent.
    let model, effects = navigate gh privateHash model
    Assert.All(httpRequests effects, fun r -> Assert.True r.Bearer.IsNone)
    Assert.True(model.Session |> Option.bind Update.publicationOf |> Option.isNone)

[<Fact>]
let ``the approved theme source is read without the token`` () =
    let files = Map.fold (fun (acc: Map<string, byte[]>) path bytes -> acc.Add(path, bytes)) (filesUnder ordinaryRoot) (filesUnder "themes")
    let gh = FakeGitHub.create files
    let hash = "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic&brand=example-harbor%40clinic-warm"
    let model, effects = navigate gh hash (withToken (home ()))
    Assert.True(model.Theme |> Option.bind _.Applied |> Option.isSome)

    let theme = httpRequests effects |> List.filter (fun r -> r.Url.EndsWith "/commits/HEAD" || r.Url.Contains "/themes/")
    Assert.NotEmpty theme
    Assert.All(theme, fun r -> Assert.True r.Bearer.IsNone)

[<Fact>]
let ``a private report's own styling file is read from its repository with the reader's token`` () =
    let project = ordinaryRoot + "/textus.report.yaml"
    let key = ordinaryRoot + "/branding/variables.css"
    let files = filesUnder ordinaryRoot
    let text = (Text.Encoding.UTF8.GetString files.[project]).Replace("  brand: example-harbor\n", "  brand: example-harbor\n  theme: branding/variables.css\n")
    let files = files.Add(project, Text.Encoding.UTF8.GetBytes text).Add(key, Text.Encoding.UTF8.GetBytes ":root { --forma-layout-measure: 30rem; }\n")
    let gh = { FakeGitHub.create files with Owner = "acme"; Repository = "casework"; Token = Some token }

    let model, effects = navigate gh privateHash (withToken (home ()))
    Assert.Equal(Some key, model.Theme |> Option.map _.Key)
    Assert.True(model.Theme |> Option.bind _.Applied |> Option.isSome)
    // Every request, the styling file's included, went to the one repository.
    Assert.All(httpRequests effects, fun r -> Assert.Contains("/acme/casework/", r.Url))

    // Without the token the styling file is not readable, like the report.
    let model, _ = openRoute gh privateHash
    Assert.True(model.Theme |> Option.bind _.Applied |> Option.isNone)

[<Fact>]
let ``the bearer header is sent only on a request marked for it, and never with cookies`` () =
    let marked = GitHub.authorize (Some token) (GitHub.commitRequest "o" "r" "main")
    let unmarked = GitHub.commitRequest "o" "r" "main"
    let requests, _ = Bridge.effects [ Effect.Http("c1", marked, false); Effect.Http("c2", unmarked, false) ]

    match requests |> List.choose (function EffectRequest.Http h -> Some h | _ -> None) with
    | [ withToken; without ] ->
        Assert.Equal(Some("Bearer " + token), withToken.Headers |> Option.bind (Map.tryFind "Authorization"))
        Assert.Equal(Some HttpCredentials.Omit, withToken.Credentials)
        Assert.True((without.Headers |> Option.bind (Map.tryFind "Authorization")).IsNone)
    | other -> failwithf "unexpected %A" other

// Images of a private repository (TXT-131): the browser cannot ask for them
// by address, so they are read with the token and shown from memory.

[<Fact>]
let ``a private repository's images are read with the token and shown from memory`` () =
    let gh = privateRepository ()
    let model, opening = navigate gh privateHash (withToken (home ()))
    let model, reading = navigate gh (privateHash + "&view=combined") model

    let images = httpRequests (opening @ reading) |> List.filter (fun r -> wantsBytes r)
    Assert.NotEmpty images
    Assert.All(images, fun r -> Assert.StartsWith("https://api.github.com/repos/acme/casework/contents/", r.Url))
    Assert.All(images, fun r -> Assert.Equal(Some token, r.Bearer))

    let html = rendered model
    Assert.Contains("src=\"data:image/png;base64,", html)
    Assert.DoesNotContain(token, html)

[<Fact>]
let ``a private repository's logo is read with the token`` () =
    let project = ordinaryRoot + "/textus.report.yaml"
    let files = filesUnder ordinaryRoot
    let text = (Text.Encoding.UTF8.GetString files.[project]).Replace("  brand: example-harbor\n", "  logo: figures/site-plan.png\n")

    let gh =
        { FakeGitHub.create (files.Add(project, Text.Encoding.UTF8.GetBytes text)) with
            Owner = "acme"
            Repository = "casework"
            Token = Some token }

    let model, _ = navigate gh privateHash (withToken (home ()))
    let model, _ = navigate gh (privateHash + "&view=print&print=all") model
    let html = rendered model
    Assert.Contains("tx-print-cover__logo", html)
    let cover = html.Substring(html.IndexOf "<ef-print-title-page", html.IndexOf "</ef-print-title-page>" - html.IndexOf "<ef-print-title-page")
    Assert.Contains("data:image/png;base64,", cover)

[<Fact>]
let ``images read with a token leave memory with it, and a public report asks for none`` () =
    let gh = privateRepository ()
    let model, _ = navigate gh (privateHash + "&view=combined") (withToken (home ()))
    Assert.NotEmpty model.Images
    let forgotten, _ = Update.update now (Msg.Activated("token-forget", "", None, Map.empty)) model
    Assert.Empty forgotten.Images

    // Without a token an image is loaded by the browser from its address.
    let open', effects = openRoute (FakeGitHub.create (filesUnder ordinaryRoot)) "#/report?gh=kemiller2002/textus&ref=main&dir=examples/ordinary-markdown-synthetic&view=combined"
    Assert.Empty open'.Images
    Assert.DoesNotContain(httpRequests effects, fun r -> wantsBytes r)
    Assert.Contains("src=\"https://raw.githubusercontent.com/kemiller2002/textus/", rendered open')

[<Fact>]
let ``only an image address is read as bytes, and only base64 becomes an image`` () =
    Assert.True(wantsBytes (plain "https://api.github.com/repos/o/r/contents/a/b.PNG?ref=abc"))
    Assert.False(wantsBytes (plain "https://api.github.com/repos/o/r/contents/a/b.md?ref=x.png"))
    Assert.False(wantsBytes (plain "https://api.github.com/repos/o/r/contents/a/b.svg?ref=abc"))
    Assert.True(isBase64 "iVBORw0KGgo=")
    Assert.False(isBase64 "\" onerror=\"x")
    Assert.False(isBase64 "")
    Assert.Equal("data:image/jpeg;base64,AAAA", Textus.Core.Paths.imageDataUrl "a/photo.JPG" "AAAA")
    Assert.True(Textus.Core.Html.isImageData "data:image/png;base64,iVBOR+/w0KGgo=")
    Assert.False(Textus.Core.Html.isImageData "data:image/svg+xml;base64,AAAA")
    Assert.False(Textus.Core.Html.isImageData "data:text/html;base64,AAAA")
