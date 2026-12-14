module Textus.Server.Tests.AccessTests

open Xunit
open Textus.Core
open Textus.Server
open Textus.Server.Policy
open Textus.Server.Access
open Textus.Server.Tests.Support

let private ask principal publication kind =
    decide (Some policy) { Principal = principal; Publication = publication; Kind = kind }

[<Fact>]
let ``no policy denies everything as unavailable`` () =
    Assert.Equal(Deny DecisionUnavailable, decide None { Principal = Some alice; Publication = "case-1"; Kind = ResourceKind.Document })

[<Fact>]
let ``no principal is unauthenticated`` () =
    Assert.Equal(Deny Unauthenticated, ask None "case-1" ResourceKind.Manifest)

[<Fact>]
let ``each resource kind is authorized separately`` () =
    Assert.Equal(Permit, ask (Some bob) "case-1" ResourceKind.Manifest)
    Assert.Equal(Permit, ask (Some bob) "case-1" ResourceKind.Document)
    Assert.Equal(Deny NotPermitted, ask (Some bob) "case-1" ResourceKind.Asset)
    Assert.Equal(Permit, ask (Some alice) "case-1" ResourceKind.Asset)

[<Fact>]
let ``readers of one publication cannot read another`` () =
    Assert.Equal(Deny NotPermitted, ask (Some alice) "case-2" ResourceKind.Document)
    Assert.Equal(Deny NotPermitted, ask (Some carol) "case-1" ResourceKind.Document)

[<Fact>]
let ``an unknown publication looks the same as a forbidden one`` () =
    Assert.Equal(ask (Some alice) "case-2" ResourceKind.Manifest, ask (Some alice) "no-such-report" ResourceKind.Manifest)

let private config =
    match fst (ReportConfig.parse (System.IO.File.ReadAllText(System.IO.Path.Combine(repoRoot, fixtureRoot, "textus.report.yaml")))) with
    | Ok c -> c
    | Error e -> failwithf "%A" e

[<Fact>]
let ``only configured, included documents are admitted`` () =
    Assert.Equal(Admitted(fixtureRoot + "/summary.md"), admit config fixtureRoot ResourceKind.Document "summary.md")
    Assert.Equal(Admitted(fixtureRoot + "/evidence/supporting-evidence.md"), admit config fixtureRoot ResourceKind.Document "./evidence/../evidence/supporting-evidence.md")
    Assert.Equal(NotInPublication, admit config fixtureRoot ResourceKind.Document "appendix-draft-notes.md")
    Assert.Equal(NotInPublication, admit config fixtureRoot ResourceKind.Document "internal-notes.md")
    Assert.Equal(NotInPublication, admit config fixtureRoot ResourceKind.Document "../../README.md")

[<Fact>]
let ``assets are admitted only by served type or configuration`` () =
    Assert.Equal(Admitted(fixtureRoot + "/assets/floor-plan.png"), admit config fixtureRoot ResourceKind.Asset "assets/floor-plan.png")
    Assert.Equal(Admitted(fixtureRoot + "/exhibits/exhibit-a-maintenance-log.pdf"), admit config fixtureRoot ResourceKind.Asset "exhibits/exhibit-a-maintenance-log.pdf")

    [ "textus.report.yaml"; "summary.md"; "deploy.yaml"; "assets/logo.svg"; "page.html"; "../secrets.png"; "" ]
    |> List.iter (fun path -> Assert.Equal(NotInPublication, admit config fixtureRoot ResourceKind.Asset path))

[<Fact>]
let ``a served file type outside the configured asset roots is not part of the publication`` () =
    // SR-001: being under the report root is not enough.
    [ "payroll-ledger.csv"; "scans/other-case-scan.png"; "assets-archive/old.pdf"; "assets/../scans/other-case-scan.png"; "notes.txt" ]
    |> List.iter (fun path -> Assert.Equal(NotInPublication, admit config fixtureRoot ResourceKind.Asset path))

[<Fact>]
let ``without asset roots only explicitly listed assets are admitted`` () =
    let strict = { config with AssetRoots = [] }
    Assert.Equal(NotInPublication, admit strict fixtureRoot ResourceKind.Asset "assets/floor-plan.png")
    Assert.Equal(Admitted(fixtureRoot + "/assets/photo-ceiling-stain.png"), admit strict fixtureRoot ResourceKind.Asset "assets/photo-ceiling-stain.png")

[<Fact>]
let ``an empty asset root never admits the whole report root`` () =
    let wide = { config with AssetRoots = [ "" ] }
    Assert.Equal(NotInPublication, admit wide fixtureRoot ResourceKind.Asset "payroll-ledger.csv")

[<Fact>]
let ``a configuration naming another repository cannot be decided`` () =
    let other =
        { config with
            Source =
                ReportConfig.SourceConfig.GitHub
                    { Owner = "someone-else"
                      Repository = "textus"
                      Ref = "main"
                      Root = fixtureRoot } }

    Assert.Equal(None, rootOf policy.Publications["case-1"] other)
    Assert.Equal(Some fixtureRoot, rootOf policy.Publications["case-1"] config)
