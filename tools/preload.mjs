#!/usr/bin/env node
// Adds <link rel="modulepreload"> for every module the shell needs at
// startup, so the browser fetches them in parallel instead of discovering
// each import only after its parent has arrived (one round trip per level).
// Run by build-site.sh on the assembled site.
//
//   node tools/preload.mjs site-dist

import { existsSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { dirname, join, normalize, relative } from "node:path";

const site = process.argv[2] ?? "site-dist";

/** Static import and re-export specifiers of an ES module (dynamic imports are left to load on demand). */
const staticImports = (source) =>
  [...source.matchAll(/^\s*(?:import|export)\s[^;]*?from\s*["']([^"']+)["']|^\s*import\s*["']([^"']+)["']/gm)]
    .map(([, from, bare]) => from ?? bare)
    .filter((specifier) => specifier.startsWith("."));

/** Every module reachable through static imports, breadth first, as site-relative paths. */
const graph = (entries) => {
  const visit = (queue, seen) => {
    if (queue.length === 0) return seen;
    const [path, ...rest] = queue;
    if (seen.includes(path) || !existsSync(join(site, path))) return visit(rest, seen);
    const children = staticImports(readFileSync(join(site, path), "utf8"))
      .map((specifier) => relative(site, normalize(join(site, dirname(path), specifier))).split("\\").join("/"));
    return visit([...rest, ...children], [...seen, path]);
  };
  return visit(entries, []);
};

// The .NET loader and the runtime modules it imports after reading its boot
// configuration; their names carry content hashes, so they are found on disk.
const framework = readdirSync(join(site, "_framework"))
  .filter((name) => /^dotnet(\.runtime|\.native)?(\.[a-z0-9]+)?\.js$/.test(name))
  .map((name) => `_framework/${name}`);

const modules = [...graph(["main.js"]), ...framework.filter((f) => !f.endsWith("/dotnet.js")), "_framework/dotnet.js"]
  .filter((path, i, all) => all.indexOf(path) === i && path !== "main.js");

const marker = '<link rel="modulepreload" href="main.js">';
const indexPath = join(site, "index.html");
const html = readFileSync(indexPath, "utf8");
if (!html.includes(marker)) throw new Error(`index.html has no ${marker}`);
const links = modules.map((m) => `    <link rel="modulepreload" href="${m}">`).join("\n");
writeFileSync(indexPath, html.replace(marker, `${marker}\n${links}`));
console.log(`Preloading ${modules.length} modules`);
