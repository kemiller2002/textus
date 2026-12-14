module Textus.Tests.PathTests

open Xunit
open Textus.Core

let private resolve href = Paths.resolve "docs" "docs/sub/page.md" href

[<Fact>]
let ``relative links resolve against the source location`` () =
    Assert.Equal(Target.Internal("docs/other.md", Some "x"), resolve "../other.md#x")
    Assert.Equal(Target.Internal("docs/sub/img.png", None), resolve "img.png")

[<Fact>]
let ``fragments stay in the document`` () = Assert.Equal(Target.Fragment "here", resolve "#here")

[<Fact>]
let ``external and unsafe schemes are classified`` () =
    Assert.Equal(Target.External "https://example.org/a", resolve "https://example.org/a")
    Assert.True(match resolve "javascript:alert(1)" with Target.Unsafe _ -> true | _ -> false)
    Assert.True(match resolve "data:text/html,x" with Target.Unsafe _ -> true | _ -> false)

[<Fact>]
let ``a document may point at a file above the report's directory, within the repository`` () =
    // The report's directory is "docs"; the document is docs/sub/page.md.
    Assert.Equal(Target.Internal("photos/site.png", None), resolve "../../photos/site.png")
    Assert.Equal(Target.Internal("photos/site.png", None), resolve "/photos/site.png")
    Assert.Equal(Target.Internal("other/notes.md", Some "x"), resolve "../../other/notes.md#x")

[<Fact>]
let ``paths cannot escape the repository`` () =
    Assert.True(match resolve "../../../../etc/passwd" with Target.Invalid _ -> true | _ -> false)
    Assert.True(Result.isError (Paths.normalize "../x"))

[<Fact>]
let ``SVG is not treated as a loadable image`` () =
    Assert.True(Paths.isImage "a/b.png")
    Assert.False(Paths.isImage "a/b.svg")
