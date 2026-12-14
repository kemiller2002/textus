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
