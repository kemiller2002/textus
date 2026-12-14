# Approved themes (synthetic)

Each directory here is one theme, named by its key. A theme is a file of CSS custom-property definitions, `variables.css`, and nothing else: no selectors other than `:root`, no rules, no imports, no URLs. Textus reads it at run time as data, checks every token against the installed Forma, Folio and Textus token inventory, and applies it only if the whole file is valid.

A report uses a theme by naming it after its brand: `brand: helix-note@clinic-warm` in `textus.report.yaml`, or `&brand=helix-note@clinic-warm` in a directory report's address.

A report can instead carry its own styling file, named by `theme:` in its project file; see [Branding a report](../docs/BRANDING.md#a-report-with-its-own-styling-file). It has the same format as the files here.

Editing a file here changes the styling of every report that names the theme the next time its reader presses **Get latest styling**. No Textus build or deployment is involved. See [the token contract](../docs/architecture/TOKEN-CONTRACT.md).

Both themes in this directory are fictional and exist to test Textus.
