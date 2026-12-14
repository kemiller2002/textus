module Textus.Tests.RouteTests

open Xunit
open Textus.App
open Textus.App.Route

[<Theory>]
[<InlineData("#/report?gh=o/r&ref=main&config=c.yaml")>]
[<InlineData("#/report?gh=o/r&ref=v1.0&config=dir/c.yaml&view=doc&doc=findings&at=facts")>]
[<InlineData("#/report?gh=o/r&ref=main&config=c.yaml&view=combined")>]
[<InlineData("#/report?gh=o/r&ref=main&config=c.yaml&view=print&print=selected&pick=a&pick=b")>]
[<InlineData("#/report?gh=o/r&ref=main&root=docs&file=a.md&file=b.md&title=T&brand=example-harbor")>]
[<InlineData("#/report?gh=o/r&ref=main&config=c.yaml&view=search&q=tide%20marks")>]
[<InlineData("#/report?gh=o/r&ref=main&config=c.yaml&view=search")>]
[<InlineData("#/private/case-1?view=status")>]
[<InlineData("#/select?repo=o/r&ref=main&path=docs")>]
[<InlineData("#/report?gh=o/r&dir=reports%2Fcase%2007&brand=helix-note")>]
[<InlineData("#/report?gh=o/r&ref=release%2F2026&dir=.&brand=textus&title=Case%207&depth=top&view=combined")>]
let ``routes round-trip through the hash`` (hash: string) =
    let route = parse hash
    Assert.False(match route with Route.Route.Unknown _ -> true | _ -> false)
    Assert.Equal(route, parse (toHash route))

[<Fact>]
let ``a plain fragment is an in-page anchor`` () =
    Assert.Equal(Route.Route.Anchor "tx-main", parse "#tx-main")

[<Fact>]
let ``routes never carry credentials`` () =
    let route = parse "#/report?gh=o/r&ref=main&config=c.yaml&token=secret"
    Assert.DoesNotContain("secret", toHash route)

[<Fact>]
let ``a directory route names the default branch by leaving the branch out, and the root as a dot`` () =
    match parse "#/report?gh=o/r&dir=.&brand=textus" with
    | Route.Route.Report (Source.GitHubDirectory ("o", "r", "HEAD", "", "textus", None, true), View.Cover) -> ()
    | other -> failwithf "unexpected %A" other

    Assert.Equal("#/report?gh=o%2Fr&dir=.&brand=textus", toHash (parse "#/report?gh=o/r&dir=.&brand=textus"))
