#!/usr/bin/env node
// Token hygiene (TXT-100, TXT-101, TXT-105, TXT-107).
//
// Every appearance-affecting value in Textus-owned CSS must resolve through
// a CSS custom property. Literal values belong in one place only: the token
// layer, web/styles/tokens.css. This check parses the stylesheets (postcss)
// and fails on:
//
//   - a literal length, number, colour or font name in an appearance
//     declaration, including inside shorthands and calc();
//   - a literal fallback in var(--token, literal);
//   - a custom property defined from a literal outside the token layer;
//   - a media or container threshold that is not a governed breakpoint;
//   - inline style attributes or <style> elements in the shell document;
//   - appearance written from script (style properties, CSSOM rules) outside
//     the one governed theme capability;
//   - style attributes or literal colours emitted by the F# projections.
//
// Third-party library code (Forma, Folio) is not Textus-owned and is not
// scanned. Reviewed exceptions live in tools/token-hygiene.config.json, each
// with a reason; an exception that no longer matches anything is itself a
// failure, so the list cannot rot.
//
//   node tools/token-hygiene.mjs              check; exit 1 on any finding
//   node tools/token-hygiene.mjs --self-test  prove the check catches injected literals
//   node tools/token-hygiene.mjs --json       machine-readable findings
import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import postcss from "postcss";
import valueParser from "postcss-value-parser";

const ROOT = new URL("..", import.meta.url).pathname;
const config = JSON.parse(readFileSync(join(ROOT, "tools/token-hygiene.config.json"), "utf8"));

// Properties whose values are structure, not appearance: they take keywords,
// or describe flow, fragmentation, semantics and counters. A length that
// appears in one of these is still checked unless the property is listed in
// `valueFree`.
const valueFree = new Set(config.structuralProperties);

// Keywords that carry no visual decision of their own.
const neutralKeywords = new Set(config.neutralKeywords);

const NAMED_COLOURS = /^(black|white|red|green|blue|gray|grey|silver|maroon|navy|teal|olive|purple|fuchsia|aqua|lime|yellow|orange|pink|brown|gold|beige|ivory|tan|crimson|indigo|violet|coral|salmon|khaki|plum|orchid|turquoise|magenta|cyan)$/i;
const COLOUR_FUNCTIONS = new Set(["rgb", "rgba", "hsl", "hsla", "hwb", "lab", "lch", "oklab", "oklch", "color"]);
const STRUCTURAL_FUNCTIONS = new Set(["var", "calc", "min", "max", "clamp", "minmax", "repeat", "counter", "counters", "attr", "env", "fit-content", "selector", "color-mix", "url", "light-dark"]);
const FONT_PROPERTIES = new Set(["font-family", "font"]);

const isStructuralFill = (number, unit) =>
  Number(number) === 0 || (Number(number) === 100 && ["%", "dvh", "vh", "vw", "dvw", "svh", "lvh", "cqi"].includes(unit)) || unit === "fr";

/** Literal findings inside one parsed value. Pure. */
const literalsIn = (property, nodes, insideVar = false) =>
  nodes.flatMap((node, index) => {
    if (node.type === "function") {
      const name = node.value.toLowerCase();
      if (COLOUR_FUNCTIONS.has(name) && !node.nodes.some((child) => child.type === "function" && child.value === "var")) return [`literal colour ${valueParser.stringify(node)}`];
      if (name === "var") {
        const comma = node.nodes.findIndex((child) => child.type === "div" && child.value === ",");
        if (comma < 0) return [];
        const fallback = node.nodes.slice(comma + 1);
        return literalsIn(property, fallback, true).map((finding) => `${finding} as a var() fallback`);
      }
      if (name === "url") return [];
      if (!STRUCTURAL_FUNCTIONS.has(name) && !COLOUR_FUNCTIONS.has(name)) return literalsIn(property, node.nodes, insideVar);
      return literalsIn(property, node.nodes, insideVar);
    }
    if (node.type === "word") {
      const word = node.value;
      if (/^#[0-9a-f]{3,8}$/i.test(word)) return [`literal colour ${word}`];
      const dimension = valueParser.unit(word);
      if (dimension && /^[-+]?[\d.]/.test(word)) {
        if (isStructuralFill(dimension.number, dimension.unit)) return [];
        // A bare integer in a structural position (grid line, order, flex factor) is not a visual value.
        if (dimension.unit === "" && config.unitlessStructuralProperties.includes(property)) return [];
        return [`literal ${dimension.unit === "" ? "number" : "length"} ${word}`];
      }
      if (NAMED_COLOURS.test(word) && !config.colourKeywordFreeProperties.includes(property)) return [`literal colour ${word}`];
      if (FONT_PROPERTIES.has(property) && !neutralKeywords.has(word.toLowerCase()) && !/^(normal|italic|bold|bolder|lighter|small-caps)$/i.test(word)) return [`literal font ${word}`];
      return [];
    }
    if (node.type === "string" && FONT_PROPERTIES.has(property)) return [`literal font "${node.value}"`];
    void index;
    return [];
  });

const breakpoints = new Set(config.breakpoints.map((entry) => entry.value));

/** Thresholds in a media or container condition that are not governed. */
const ungovernedThresholds = (params) =>
  [...params.matchAll(/([\d.]+)(rem|em|px)/g)].map(([whole]) => whole).filter((value) => !breakpoints.has(value));

const selectorOf = (declaration) => {
  const chain = [];
  for (let node = declaration.parent; node && node.type !== "root"; node = node.parent)
    chain.unshift(node.type === "rule" ? node.selector.replace(/\s+/g, " ") : `@${node.name} ${node.params}`.trim());
  return chain.filter((part) => !part.startsWith("@layer")).join(" { ");
};

/** Findings for one stylesheet. Pure: text in, findings out. */
export const checkCss = (file, text, { tokenLayer = false } = {}) => {
  const root = postcss.parse(text, { from: file });
  const findings = [];
  const report = (node, selector, property, value, problem) =>
    findings.push({ file, line: node.source?.start?.line ?? 0, selector, property, value, problem });

  root.walkAtRules((rule) => {
    if (rule.name === "import") report(rule, "@import", "@import", rule.params, "stylesheets are linked by the shell, never imported at run time");
    if (rule.name === "media" || rule.name === "container")
      ungovernedThresholds(rule.params).forEach((value) => report(rule, `@${rule.name} ${rule.params}`, "(threshold)", value, `threshold ${value} is not a governed breakpoint`));
  });

  root.walkDecls((declaration) => {
    const property = declaration.prop.toLowerCase();
    const custom = property.startsWith("--");
    if (custom && tokenLayer) return; // the one place literals are defined
    if (!custom && valueFree.has(property)) return;
    const literals = literalsIn(property, valueParser(declaration.value).nodes);
    literals.forEach((problem) => report(declaration, selectorOf(declaration), declaration.prop, declaration.value, custom ? `${problem} in a custom property defined outside the token layer` : problem));
  });
  return findings;
};

const SCRIPT_PATTERNS = [
  [/\.style\.(?!setProperty\b)[a-zA-Z]+\s*=/, "appearance written to an element's style"],
  [/\.style\.setProperty\(/, "appearance written through style.setProperty"],
  [/\.style\.cssText/, "appearance written through cssText"],
  [/setAttribute\(\s*["']style["']/, "inline style attribute written from script"],
  [/insertRule\(|replaceSync\(|new CSSStyleSheet|createElement\(\s*["']style["']\)/, "stylesheet rules created from script"],
];

/** Findings for one script. The governed theme capability is fenced by markers. */
export const checkScript = (file, text) =>
  text.split("\n").reduce(({ findings, governed }, line, index) => {
    if (line.includes("token-hygiene: governed-theme-capability begin")) return { findings, governed: true };
    if (line.includes("token-hygiene: governed-theme-capability end")) return { findings, governed: false };
    if (governed) return { findings, governed };
    const hits = SCRIPT_PATTERNS.filter(([pattern]) => pattern.test(line)).map(([, problem]) => ({ file, line: index + 1, selector: "(script)", property: "(script)", value: line.trim().slice(0, 120), problem }));
    return { findings: [...findings, ...hits], governed };
  }, { findings: [], governed: false }).findings;

/** Findings for the shell document. */
export const checkHtml = (file, text) =>
  text.split("\n").flatMap((line, index) => [
    ...(/<[^>]+\sstyle\s*=/.test(line) ? [{ file, line: index + 1, selector: "(markup)", property: "style", value: line.trim().slice(0, 120), problem: "inline style attribute" }] : []),
    ...(/<style[\s>]/.test(line) ? [{ file, line: index + 1, selector: "(markup)", property: "<style>", value: line.trim().slice(0, 120), problem: "style element in the shell document" }] : []),
  ]);

const FSHARP_PATTERNS = [
  [/attr\s+"style"/, "style attribute emitted by a projection"],
  [/"[^"]*\bstyle\s*=\s*[^"]*"/, "style attribute in emitted markup"],
  [/el\s+"style"/, "style element emitted by a projection"],
  [/"#[0-9a-fA-F]{3}(?:[0-9a-fA-F]{3})?"/, "literal colour in a projection"],
  [/"[^"]*\b\d+(?:\.\d+)?(?:px|pt|rem)\b[^"]*"/, "literal dimension in a projection"],
];

/** Findings for one F# source file. Comments are not code. */
export const checkFSharp = (file, text) =>
  text.split("\n").flatMap((line, index) => {
    const code = line.replace(/\/\/.*$/, "");
    return FSHARP_PATTERNS.filter(([pattern]) => pattern.test(code)).map(([, problem]) => ({ file, line: index + 1, selector: "(F#)", property: "(F#)", value: code.trim().slice(0, 120), problem }));
  });

const walk = (directory, accept) =>
  readdirSync(directory).flatMap((name) => {
    const path = join(directory, name);
    if (["bin", "obj", "node_modules"].includes(name)) return [];
    return statSync(path).isDirectory() ? walk(path, accept) : accept(path) ? [path] : [];
  });

const read = (path) => readFileSync(path, "utf8");
const local = (path) => relative(ROOT, path);

const matches = (exception, finding) =>
  exception.file === finding.file &&
  (exception.selector === undefined || finding.selector.includes(exception.selector)) &&
  (exception.property === undefined || exception.property === finding.property) &&
  (exception.value === undefined || finding.value.includes(exception.value));

/** Everything Textus owns, checked. */
export const checkAll = () => {
  const css = walk(join(ROOT, "web/styles"), (path) => path.endsWith(".css"));
  const scripts = walk(join(ROOT, "web"), (path) => /\.(js|mjs)$/.test(path));
  const html = walk(join(ROOT, "web"), (path) => path.endsWith(".html"));
  const fsharp = walk(join(ROOT, "src"), (path) => path.endsWith(".fs"));
  const raw = [
    ...css.flatMap((path) => checkCss(local(path), read(path), { tokenLayer: local(path) === config.tokenLayer })),
    ...scripts.flatMap((path) => checkScript(local(path), read(path))),
    ...html.flatMap((path) => checkHtml(local(path), read(path))),
    ...fsharp.flatMap((path) => checkFSharp(local(path), read(path))),
  ];
  const findings = raw.filter((finding) => !config.exceptions.some((exception) => matches(exception, finding)));
  const stale = config.exceptions.filter((exception) => !raw.some((finding) => matches(exception, finding)));
  return { files: { css: css.length, scripts: scripts.length, html: html.length, fsharp: fsharp.length }, findings, excepted: raw.length - findings.length, stale };
};

// Deliberately bad inputs. The check is only worth trusting if each of these
// is caught; `clean` must produce nothing.
const SELF_TEST = [
  ["a literal colour", () => checkCss("x.css", ".a { color: #1a2b3c; }"), 1],
  ["a named colour", () => checkCss("x.css", ".a { background: white; }"), 1],
  ["a literal font size", () => checkCss("x.css", ".a { font-size: 14pt; }"), 1],
  ["a literal font family", () => checkCss("x.css", ".a { font-family: Georgia, serif; }"), 2],
  ["a literal weight and line height", () => checkCss("x.css", ".a { font-weight: 700; line-height: 1.4; }"), 2],
  ["a literal in a shorthand", () => checkCss("x.css", ".a { border: 2pt solid var(--ef-print-rule); }"), 1],
  ["a literal margin shorthand", () => checkCss("x.css", ".a { margin: 1.6in 0 0.15in; }"), 2],
  ["a literal fallback", () => checkCss("x.css", ".a { padding: var(--forma-space-2, 0.5rem); }"), 1],
  ["a literal inside calc", () => checkCss("x.css", ".a { inline-size: calc(100% - 2rem); }"), 1],
  ["a literal print dimension", () => checkCss("x.css", ".tx-print img { max-block-size: 6in; }"), 1],
  ["a literal page margin box size", () => checkCss("x.css", "@page { @bottom-right { font-size: 8pt; } }"), 1],
  ["a token defined from a literal outside the token layer", () => checkCss("x.css", ".a { --tx-thing: 3px; }"), 1],
  ["an ungoverned breakpoint", () => checkCss("x.css", "@media (min-width: 41.5rem) { .a { display: none; } }"), 1],
  ["an import", () => checkCss("x.css", '@import url("https://example.invalid/x.css");'), 1],
  ["opacity and letter spacing", () => checkCss("x.css", ".a { opacity: 0.6; letter-spacing: 0.06em; }"), 2],
  ["an inline style in markup", () => checkHtml("x.html", '<div style="color:red"></div>'), 1],
  ["a style element", () => checkHtml("x.html", "<style>.a{}</style>"), 1],
  ["a style write from script", () => checkScript("x.js", 'element.style.color = "red";'), 1],
  ["a stylesheet built from script", () => checkScript("x.js", "const sheet = new CSSStyleSheet();"), 1],
  ["a style attribute from F#", () => checkFSharp("x.fs", 'el "p" [ attr "style" "color: red" ] []'), 1],
  ["a literal colour from F#", () => checkFSharp("x.fs", 'attr "data-colour" "#ff0000"'), 1],
  ["clean: tokens, structure and structural fill", () => checkCss("x.css", ".a { color: var(--forma-color-text-primary); display: grid; grid-template-columns: 1fr 1fr; inline-size: 100%; margin: 0; padding: var(--forma-space-2) 0; border: var(--tx-rule-width) solid currentColor; }"), 0],
  ["clean: literals in the token layer", () => checkCss("tokens.css", ":root { --tx-thing: 3px; }", { tokenLayer: true }), 0],
  ["clean: the governed theme capability", () => checkScript("x.js", "// token-hygiene: governed-theme-capability begin\nconst sheet = new CSSStyleSheet();\n// token-hygiene: governed-theme-capability end"), 0],
];

const selfTest = () => {
  const results = SELF_TEST.map(([name, run, expected]) => ({ name, expected, found: run().length }));
  const wrong = results.filter((result) => (result.expected === 0 ? result.found !== 0 : result.found < result.expected));
  results.forEach((result) => console.log(`${wrong.includes(result) ? "FAIL" : "ok  "} ${result.name}: ${result.found} finding(s), expected ${result.expected === 0 ? "none" : `at least ${result.expected}`}`));
  return wrong.length === 0;
};

if (import.meta.url === `file://${process.argv[1]}`) {
  if (process.argv.includes("--self-test")) process.exit(selfTest() ? 0 : 1);
  const result = checkAll();
  if (process.argv.includes("--json")) console.log(JSON.stringify(result, null, 2));
  else {
    result.findings.forEach((finding) => console.log(`${finding.file}:${finding.line}  ${finding.selector}  ${finding.property}: ${finding.value}\n    ${finding.problem}`));
    result.stale.forEach((exception) => console.log(`stale exception (matches nothing): ${JSON.stringify(exception)}`));
    console.log(`\n${result.findings.length} finding(s), ${result.excepted} reviewed exception(s) applied, ${result.stale.length} stale exception(s); scanned ${result.files.css} stylesheets, ${result.files.scripts} scripts, ${result.files.html} documents, ${result.files.fsharp} F# files.`);
  }
  process.exit(result.findings.length + result.stale.length === 0 ? 0 : 1);
}
