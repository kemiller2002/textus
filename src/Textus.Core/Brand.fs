/// Trusted brand profiles. A report names a brand by identifier; only the
/// profiles compiled into this registry exist. Brand values are never read
/// from report sources, so Markdown or configuration cannot inject CSS,
/// remote styles or script.
///
/// Every colour, font and spacing value lives in CSS custom properties: the
/// Forma brand scope (`data-forma-brand`) supplies `--forma-*`, and the Textus
/// theme adapter (web/styles/folio-theme-adapter.css) maps those onto Folio's
/// `--ef-print-*` tokens. This module carries identity only.
module Textus.Core.Brand

type BrandProfile =
    { Id: string
      /// The Forma brand scope applied to the publication root. None means
      /// Forma's own neutral palette.
      FormaBrand: string option
      /// The publication identity readers see (wordmark text).
      Name: string
      /// A short descriptor beside the wordmark.
      Descriptor: string
      /// A trusted, approved logo or mark shipped with the site, if any.
      Mark: string option
      /// Accessible text for the mark.
      MarkLabel: string option
      /// Printed footer identity line.
      FooterText: string option }

/// HelixNote has no approved product mark yet (EDS-BRAND-APP-001 requires
/// one; see docs/implementation/IMPLEMENTATION-REGISTER.md, blocker B-003).
/// Its application uses the approved Echelon Forma theme, so the report does
/// too, and carries the approved Echelon Foundry parent mark as endorsement
/// with a text wordmark. No Helix artwork is invented.
let helixNote =
    { Id = "helix-note"
      FormaBrand = Some "echelon"
      Name = "HelixNote"
      Descriptor = "Case report"
      Mark = Some "brand-assets/echelon-foundry/mark.svg"
      MarkLabel = Some "Echelon Foundry"
      FooterText = Some "Created by HelixNote, an Echelon Foundry initiative" }

/// A second trusted profile using Forma's published example brand, used to
/// prove that branding is token-driven (TXT-062). Fictional organization.
let harbor =
    { Id = "example-harbor"
      FormaBrand = Some "example-harbor"
      Name = "Example Harbor"
      Descriptor = "Review report"
      Mark = None
      MarkLabel = None
      FooterText = Some "Example Harbor (fictional organization) - demonstration brand" }

/// Textus' own identity. It names the application in every header, and is
/// also the publication identity when a report names no brand. The mark is
/// Textus' own (web/brand/textus-mark.svg), made at the owner's request.
let textus =
    { Id = "textus"
      FormaBrand = None
      Name = "Textus"
      Descriptor = "Report reader"
      Mark = Some "brand-assets/textus/mark.svg"
      MarkLabel = Some "Textus"
      FooterText = Some "Published with Textus" }

let registry = [ helixNote; harbor; textus ]

/// Looks up a trusted profile. An unknown identifier falls back to Textus'
/// neutral profile with a diagnostic; it never loads anything.
///
/// A brand reference may name an approved runtime theme after '@'
/// ("helix-note@clinic-warm"); the theme is resolved separately (Theme.fs)
/// and never changes which trusted identity is shown.
let resolve (reference: string) : BrandProfile * Diagnostic list =
    let id, _ = Theme.splitBrand reference

    match registry |> List.tryFind (fun b -> b.Id = id) with
    | Some brand -> brand, []
    | None ->
        let trusted = registry |> List.map _.Id |> String.concat ", "
        textus,
        [ Diagnostic.error "brand-unknown" (Some "textus.report.yaml") $"Brand '{id}' is not a trusted Textus brand; the neutral Textus brand is used. Trusted brands: {trusted}." ]
