#!/usr/bin/env bash
# Assemble the static public shell in site-dist/: the F# WebAssembly engine,
# pinned Echelon packages (Limen, Forma, Folio, Echelon theme) and the Textus
# browser glue. Report content is never copied in: it is read at runtime.
set -euo pipefail
[ -x /root/.dotnet/dotnet ] && ! command -v dotnet >/dev/null && export PATH=/root/.dotnet:$PATH
cd "$(dirname "$0")/.."
OUT=${1:-site-dist}
CONFIG=${CONFIGURATION:-Release}

rm -rf "$OUT" artifacts/wasm
dotnet publish src/Textus.Wasm/Textus.Wasm.csproj -c "$CONFIG" -o artifacts/wasm -p:TreatWarningsAsErrors=false --nologo -v quiet

mkdir -p "$OUT"/vendor/{limen,forma/brands,folio,echelon} "$OUT"/brand-assets/echelon-foundry "$OUT"/brand-assets/textus "$OUT"/styles
cp -R artifacts/wasm/wwwroot/_framework "$OUT"/_framework
# The loader fetches the plain files and the host compresses them in transit;
# precompressed copies are never requested.
find "$OUT"/_framework \( -name '*.gz' -o -name '*.br' \) -delete

M=node_modules/@echelon-foundry
cp -R $M/limen/dist/. "$OUT"/vendor/limen/
find "$OUT"/vendor/limen -name '*.map' -delete -o -name '*.d.ts' -delete
cp $M/design-system/dist/all.css "$OUT"/vendor/forma/all.css
cp $M/design-system/dist/brands/example-harbor.css "$OUT"/vendor/forma/brands/
cp $M/print-components/src/styles/print.css "$OUT"/vendor/folio/print.css
cp $M/echelon-theme/dist/echelon.css $M/echelon-theme/dist/echelon-fonts.css "$OUT"/vendor/echelon/
cp -R $M/echelon-theme/dist/fonts "$OUT"/vendor/echelon/fonts
cp $M/echelon-theme/logos/echelon-foundry/mark.svg "$OUT"/brand-assets/echelon-foundry/mark.svg

cp web/brand/textus-mark.svg "$OUT"/brand-assets/textus/mark.svg
cp web/brand/textus-logo.svg "$OUT"/brand-assets/textus/logo.svg
cp web/index.html web/main.js web/tree-adapter.js "$OUT"/
cp web/styles/*.css "$OUT"/styles/
cp web/404.html "$OUT"/404.html 2>/dev/null || true
node tools/preload.mjs "$OUT"
# GitHub Pages runs Jekyll by default, which drops _framework/.
touch "$OUT"/.nojekyll

echo "Built $OUT ($(du -sh "$OUT" | cut -f1))"
