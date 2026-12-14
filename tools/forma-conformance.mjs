#!/usr/bin/env node
// Canonical-component conformance (TXT-120, TXT-121, TXT-124).
//
// Forma is the screen design system and Folio the print one. This check
// inventories what Textus actually uses and fails on:
//
//   - unknown-forma-class     a forma-* class or data-forma-* attribute in the
//                             projections, the adapter or the shell that the
//                             installed Forma release does not define;
//   - competing-framework     a dependency, stylesheet or script that is not on
//                             the approved list;
//   - restyled-forma          a Textus rule that styles a Forma component
//                             (its selector's subject carries a forma-* class)
//                             without a reviewed entry in the register;
//   - local-component         a Textus class that sets appearance (colour,
//                             type, border, background, shadow) without a
//                             reviewed entry in the register;
//   - unapproved-token        a --tx-* token that is not on the governed list,
//                             or is defined outside the token layer;
//   - stale-register          a register entry that no longer matches anything.
//
// A register entry is not a pass. Each one says whether Forma has an
// equivalent that Textus must move to ("migrate") or has none ("gap"), and
// why. `--strict` also fails while any "migrate" entry remains; TXT-120 is
// unmet until that passes. Literal visual values are the business of
// tools/token-hygiene.mjs and are not repeated here.
//
//   node tools/forma-conformance.mjs              check; exit 1 on any finding
//   node tools/forma-conformance.mjs --strict     also fail on outstanding migrations
//   node tools/forma-conformance.mjs --self-test  prove each rule catches a violation
//   node tools/forma-conformance.mjs --write      regenerate docs/architecture/FORMA-CONFORMANCE.md
//   node tools/forma-conformance.mjs --check-doc  fail if that document is out of date
import { readFileSync, writeFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import postcss from "postcss";

const ROOT = new URL("..", import.meta.url).pathname;
const DOC = "docs/architecture/FORMA-CONFORMANCE.md";

const APPEARANCE = /^(color|background(-color|-image)?|border(-(block|inline))?(-(start|end|top|bottom|left|right))?(-(color|width|radius))?|border-radius|border-(start|end)-(start|end)-radius|font(-(family|size|weight))?|letter-spacing|line-height|text-decoration(-color|-thickness)?|text-underline-offset|box-shadow|outline(-(color|width|offset))?|opacity|fill|stroke|accent-color|caret-color)$/;

const walk = (directory) =>
  readdirSync(directory).flatMap((name) => {
    const full = join(directory, name);
    return statSync(full).isDirectory() ? walk(full) : [full];
  });

const unique = (values) => [...new Set(values)].sort();

/** Class names a stylesheet defines, and the data-forma-* attributes it selects on. Pure. */
export const vocabularyOf = (css, patterns = "") => ({
  // A class is Forma's if its stylesheet styles it or a canonical pattern carries it as a hook.
  classes: new Set([
    ...(css.match(/\.forma-[A-Za-z0-9_-]+/g)?.map((name) => name.slice(1)) ?? []),
    ...[...patterns.matchAll(/class="([^"]*)"/g)].flatMap((match) => match[1].split(/\s+/)).filter((name) => name.startsWith("forma-")),
  ]),
  attributes: new Set(css.match(/\[data-forma-[a-z0-9-]+/g)?.map((name) => name.slice(1)) ?? []),
});

/** forma-* classes and data-forma-* attributes written in source text. Pure. */
export const formaUsesIn = (text) => ({
  classes: unique((text.match(/(?<![A-Za-z0-9_-])forma-[a-z0-9]+(?:(?:__|--|-)[a-z0-9]+)*/g) ?? []).filter((name) => !name.endsWith("-"))),
  attributes: unique(text.match(/data-forma-[a-z0-9-]+/g) ?? []),
});

// The compound a rule finally applies to: the last one in the selector.
const subjectOf = (selector) => selector.trim().split(/\s*[>+~]\s*|\s+/).pop() ?? "";
const classesIn = (text, prefix) => text.match(new RegExp(`\\.${prefix}-[A-Za-z0-9_-]+`, "g"))?.map((name) => name.slice(1)) ?? [];

/** Every (selector, declared properties) pair in a Textus stylesheet. Pure. */
export const rulesOf = (file, css) => {
  const found = [];
  postcss.parse(css, { from: file }).walkRules((rule) => {
    if (rule.parent?.type === "atrule" && /keyframes/.test(rule.parent.name)) return;
    const properties = rule.nodes.filter((node) => node.type === "decl" && !node.prop.startsWith("--")).map((node) => node.prop.toLowerCase());
    const tokens = rule.nodes.filter((node) => node.type === "decl" && node.prop.startsWith("--tx-")).map((node) => node.prop);
    for (const selector of rule.selectors) found.push({ file, line: rule.source?.start?.line ?? 0, selector: selector.replace(/\s+/g, " "), properties, tokens });
  });
  return found;
};

/**
 * The whole check, as a pure function of its inputs.
 * input: { forma, textusCss: [{file, css}], sources: [{file, text}], shell, packageJson, config, tokenLayer }
 */
export const audit = (input) => {
  const { config } = input;
  const vocabulary = vocabularyOf(input.forma, input.formaPatterns ?? "");
  const rules = input.textusCss.flatMap(({ file, css }) => rulesOf(file, css));
  const screenRules = rules.filter((rule) => config.screenStylesheets.includes(rule.file));
  const findings = [];
  const add = (rule, file, detail) => findings.push({ rule, file, detail });

  // 1. Forma vocabulary.
  const uses = input.sources.map(({ file, text }) => ({ file, ...formaUsesIn(text) }));
  for (const { file, classes, attributes } of uses) {
    for (const name of classes) if (!vocabulary.classes.has(name)) add("unknown-forma-class", file, `'${name}' is not defined by the installed Forma release`);
    for (const name of attributes) if (!vocabulary.attributes.has(name)) add("unknown-forma-class", file, `'${name}' is not an attribute the installed Forma release selects on`);
  }

  // 2. Competing frameworks.
  const dependencies = { ...input.packageJson.dependencies, ...input.packageJson.devDependencies };
  for (const name of Object.keys(dependencies)) if (!config.approvedDependencies.includes(name)) add("competing-framework", "package.json", `dependency '${name}' is not on the approved list`);
  const linked = [...input.shell.matchAll(/<(?:link|script)\b[^>]*?(?:href|src)="([^"]+)"/g)].map((match) => match[1]);
  for (const target of linked) if (!config.approvedShellAssets.some((prefix) => target.startsWith(prefix))) add("competing-framework", "web/index.html", `'${target}' is not an approved stylesheet or script`);
  for (const { file, css } of input.textusCss) for (const match of css.matchAll(/@import\s+[^;]+;/g)) add("competing-framework", file, `stylesheet import: ${match[0]}`);

  // 3. Restyled Forma components.
  const restyled = screenRules.filter((rule) => classesIn(subjectOf(rule.selector), "forma").length > 0 && rule.properties.length > 0);
  const restyleRegister = new Map(config.restyledForma.map((entry) => [entry.selector, entry]));
  for (const rule of restyled) if (!restyleRegister.has(rule.selector)) add("restyled-forma", rule.file, `'${rule.selector}' styles a Forma component (${rule.properties.join(", ")}) and is not in the register`);
  for (const selector of restyleRegister.keys()) if (!restyled.some((rule) => rule.selector === selector)) add("stale-register", "tools/forma-conformance.config.json", `restyledForma '${selector}' matches no rule`);

  // 4. Local components: a tx class that sets appearance.
  const appearanceByClass = new Map();
  for (const rule of screenRules) {
    const appearance = rule.properties.filter((property) => APPEARANCE.test(property));
    if (appearance.length === 0) continue;
    const owner = classesIn(subjectOf(rule.selector), "tx")[0] ?? classesIn(rule.selector, "tx").pop();
    if (owner === undefined) continue;
    appearanceByClass.set(owner, unique([...(appearanceByClass.get(owner) ?? []), ...appearance]));
  }
  const componentRegister = new Map(config.localComponents.map((entry) => [entry.class, entry]));
  for (const [name, properties] of appearanceByClass) if (!componentRegister.has(name)) add("local-component", "web/styles", `'.${name}' sets appearance (${properties.join(", ")}) and is not in the register`);
  for (const [name, entry] of componentRegister) {
    if (!appearanceByClass.has(name)) add("stale-register", "tools/forma-conformance.config.json", `localComponents '.${name}' no longer sets appearance`);
    if (!["gap", "migrate"].includes(entry.status)) add("stale-register", "tools/forma-conformance.config.json", `localComponents '.${name}' has no valid status`);
    if (entry.status === "migrate" && !vocabulary.classes.has(entry.forma)) add("stale-register", "tools/forma-conformance.config.json", `localComponents '.${name}' names '${entry.forma}', which the installed Forma release does not define`);
    if ((entry.reason ?? "").trim().length < 12) add("stale-register", "tools/forma-conformance.config.json", `localComponents '.${name}' has no reason`);
  }

  // 5. Governed --tx-* tokens.
  const defined = rules.flatMap((rule) => rule.tokens.map((token) => ({ token, file: rule.file })));
  for (const { token, file } of defined) {
    if (file !== input.tokenLayer && !(config.aliasLayers ?? []).some((layer) => layer.file === file)) add("unapproved-token", file, `'${token}' is defined outside the token layer`);
    else if (!config.approvedTokens.includes(token)) add("unapproved-token", file, `'${token}' is not on the governed list`);
  }
  for (const token of config.approvedTokens) if (!defined.some((entry) => entry.token === token)) add("stale-register", "tools/forma-conformance.config.json", `approvedTokens '${token}' is not defined`);

  const outstanding = config.localComponents.filter((entry) => entry.status === "migrate");
  return {
    findings,
    outstanding,
    inventory: {
      formaClasses: unique(uses.flatMap((use) => use.classes)),
      formaAttributes: unique(uses.flatMap((use) => use.attributes)),
      formaDefined: vocabulary.classes.size,
      localComponents: [...appearanceByClass].map(([name, properties]) => ({ name, properties, entry: componentRegister.get(name) })).sort((a, b) => a.name.localeCompare(b.name)),
      structuralClasses: unique(screenRules.flatMap((rule) => classesIn(rule.selector, "tx"))).filter((name) => !appearanceByClass.has(name)),
      restyled: restyled.map((rule) => ({ selector: rule.selector, properties: rule.properties, entry: restyleRegister.get(rule.selector) })),
      tokens: unique(defined.map((entry) => entry.token)),
      dependencies: Object.keys(dependencies).sort(),
    },
  };
};

const read = (path) => readFileSync(join(ROOT, path), "utf8");

const load = () => {
  const config = JSON.parse(read("tools/forma-conformance.config.json"));
  const packageJson = JSON.parse(read("package.json"));
  const formaVersion = JSON.parse(read("node_modules/@echelon-foundry/design-system/package.json")).version;
  return {
    formaVersion,
    forma: read("node_modules/@echelon-foundry/design-system/dist/all.css"),
    formaPatterns: readdirSync(join(ROOT, "node_modules/@echelon-foundry/design-system/patterns")).filter((name) => name.endsWith(".html")).sort().map((name) => read(`node_modules/@echelon-foundry/design-system/patterns/${name}`)).join("\n"),
    textusCss: readdirSync(join(ROOT, "web/styles")).filter((name) => name.endsWith(".css")).sort().map((name) => ({ file: `web/styles/${name}`, css: read(`web/styles/${name}`) })),
    sources: [
      ...walk(join(ROOT, "src")).filter((file) => file.endsWith(".fs") && !file.includes("/obj/") && !file.includes("/bin/") && !file.endsWith("TokenInventory.fs")).map((file) => ({ file: file.slice(ROOT.length), text: readFileSync(file, "utf8") })),
      { file: "web/tree-adapter.js", text: read("web/tree-adapter.js") },
      { file: "web/main.js", text: read("web/main.js") },
      { file: "web/index.html", text: read("web/index.html") },
    ],
    shell: read("web/index.html"),
    packageJson,
    config,
    tokenLayer: "web/styles/tokens.css",
  };
};

const cell = (text) => String(text ?? "").replace(/\|/g, "\\|");

/** The generated inventory document. Pure. */
export const documentOf = (formaVersion, result) => {
  const { inventory, outstanding } = result;
  const gaps = inventory.localComponents.filter((item) => item.entry?.status === "gap");
  return [
    "# Forma conformance inventory",
    "",
    "Generated by `node tools/forma-conformance.mjs --write`; CI fails if it is out of date. Do not edit by hand: change the code or [`tools/forma-conformance.config.json`](../../tools/forma-conformance.config.json).",
    "",
    `Installed Forma release: **${formaVersion}** (${inventory.formaDefined} component and element classes). Folio is the print system and is not inventoried here.`,
    "",
    "## Summary",
    "",
    `- Forma classes used by Textus: **${inventory.formaClasses.length}**, every one defined by the installed release.`,
    `- Textus classes that set appearance: **${inventory.localComponents.length}**. Of these **${outstanding.length}** have a Forma equivalent and must move to it; **${gaps.length}** have none and are recorded as gaps.`,
    `- Textus classes that only lay content out (no colour, type, border or background): **${inventory.structuralClasses.length}**.`,
    `- Textus rules that style a Forma component: **${inventory.restyled.length}**, each reviewed below.`,
    `- Governed \`--tx-*\` tokens: **${inventory.tokens.length}**, all defined in the token layer.`,
    "",
    `TXT-120 is not met while the first count of outstanding migrations is above zero (\`node tools/forma-conformance.mjs --strict\`).`,
    "",
    "## Forma components and attributes in use",
    "",
    inventory.formaClasses.map((name) => `\`${name}\``).join(", "),
    "",
    `Attributes: ${inventory.formaAttributes.map((name) => `\`${name}\``).join(", ")}`,
    "",
    "## Local components to migrate",
    "",
    "Forma has an equivalent. These are outstanding work, not accepted exceptions.",
    "",
    "| Textus class | Sets | Forma equivalent | Note |",
    "|---|---|---|---|",
    ...inventory.localComponents.filter((item) => item.entry?.status === "migrate").map((item) => `| \`.${item.name}\` | ${item.properties.join(", ")} | \`${item.entry.forma}\` | ${cell(item.entry.reason)} |`),
    "",
    "## Local components with no Forma equivalent",
    "",
    "Report-specific presentation that the installed Forma release does not provide. Each is a candidate for an upstream request.",
    "",
    "| Textus class | Sets | Why it stays | Upstream |",
    "|---|---|---|---|",
    ...gaps.map((item) => `| \`.${item.name}\` | ${item.properties.join(", ")} | ${cell(item.entry.reason)} | ${cell(item.entry.upstream ?? "not yet raised")} |`),
    "",
    "## Textus rules that style a Forma component",
    "",
    "| Selector | Sets | Reason |",
    "|---|---|---|",
    ...inventory.restyled.map((item) => `| \`${cell(item.selector)}\` | ${item.properties.join(", ")} | ${cell(item.entry?.reason)} |`),
    "",
    "## Layout-only classes",
    "",
    inventory.structuralClasses.map((name) => `\`.${name}\``).join(", "),
    "",
    "## Dependencies",
    "",
    inventory.dependencies.map((name) => `\`${name}\``).join(", "),
    "",
  ].join("\n");
};

// --- self-test: each rule must catch a violation built for it ---------------

const selfTest = () => {
  const base = {
    forma: ".forma-button{color:red} .forma-alert{color:red} [data-forma-variant=\"primary\"]{color:red}",
    textusCss: [{ file: "web/styles/textus.css", css: ".tx-layout { display: grid; }" }, { file: "web/styles/tokens.css", css: ":root { --tx-rail: 1rem; }" }],
    sources: [{ file: "src/Views.fs", text: "cls \"forma-button\"; attr \"data-forma-variant\" \"primary\"" }],
    shell: "<link rel=\"stylesheet\" href=\"./styles/textus.css\"><script type=\"module\" src=\"./main.js\"></script>",
    packageJson: { dependencies: { "@echelon-foundry/design-system": "1" }, devDependencies: {} },
    tokenLayer: "web/styles/tokens.css",
    config: {
      screenStylesheets: ["web/styles/textus.css"],
      approvedDependencies: ["@echelon-foundry/design-system"],
      approvedShellAssets: ["./styles/", "./main.js"],
      restyledForma: [],
      localComponents: [],
      approvedTokens: ["--tx-rail"],
    },
  };
  const withCss = (css) => ({ ...base, textusCss: [{ file: "web/styles/textus.css", css }, base.textusCss[1]] });
  const cases = [
    ["a clean tree passes", base, null],
    ["a forma class Forma does not define", { ...base, sources: [{ file: "src/Views.fs", text: "cls \"forma-buton\"" }] }, "unknown-forma-class"],
    ["a data-forma attribute Forma does not define", { ...base, sources: [{ file: "src/Views.fs", text: "attr \"data-forma-flavour\" \"x\"" }] }, "unknown-forma-class"],
    ["a second UI framework as a dependency", { ...base, packageJson: { dependencies: { ...base.packageJson.dependencies, bootstrap: "5" } } }, "competing-framework"],
    ["a stylesheet from a CDN in the shell", { ...base, shell: base.shell + "<link rel=\"stylesheet\" href=\"https://cdn.example/tailwind.css\">" }, "competing-framework"],
    ["an imported stylesheet", withCss("@import url(other.css); .tx-layout { display: grid; }"), "competing-framework"],
    ["a hook class that only a canonical pattern carries is Forma's", { ...base, formaPatterns: "<span class=\"forma-spinner__label\">x</span>", sources: [{ file: "src/Views.fs", text: "cls \"forma-spinner__label\"" }] }, null],
    ["a restyled Forma button", withCss(".tx-app .forma-button { border-radius: var(--x); }"), "restyled-forma"],
    ["a cloned component: a tx class with its own colours", withCss(".tx-pill { background: var(--a); color: var(--b); }"), "local-component"],
    ["appearance set on an element inside a tx class", withCss(".tx-list a { text-decoration-color: var(--a); }"), "local-component"],
    ["a new --tx-* token nobody approved", { ...base, textusCss: [base.textusCss[0], { file: "web/styles/tokens.css", css: ":root { --tx-rail: 1rem; --tx-new: 2rem; }" }] }, "unapproved-token"],
    ["a --tx-* token defined outside the token layer", withCss(".tx-layout { --tx-rail: 3rem; display: grid; }"), "unapproved-token"],
    ["a register entry that matches nothing", { ...base, config: { ...base.config, localComponents: [{ class: "tx-gone", status: "gap", reason: "no longer present anywhere" }] } }, "stale-register"],
    ["a migrate entry naming a Forma class that does not exist", { ...withCss(".tx-pill { color: var(--b); }"), config: { ...base.config, localComponents: [{ class: "tx-pill", status: "migrate", forma: "forma-pil", reason: "Forma has a pill component" }] } }, "stale-register"],
    ["a register entry with no reason", { ...withCss(".tx-pill { color: var(--b); }"), config: { ...base.config, localComponents: [{ class: "tx-pill", status: "gap", reason: "" }] } }, "stale-register"],
  ];
  const failures = cases.flatMap(([name, input, expected]) => {
    const rules = unique(audit(input).findings.map((finding) => finding.rule));
    const ok = expected === null ? rules.length === 0 : rules.includes(expected);
    console.log(`${ok ? "ok  " : "FAIL"} ${name}${expected === null ? "" : ` -> ${expected}`}${ok ? "" : ` (got: ${rules.join(", ") || "nothing"})`}`);
    return ok ? [] : [name];
  });
  // A registered, well-formed migration is reported but does not fail the default run; --strict does.
  const registered = audit({ ...withCss(".tx-pill { color: var(--b); }"), forma: base.forma + ".forma-badge{}", config: { ...base.config, localComponents: [{ class: "tx-pill", status: "migrate", forma: "forma-badge", reason: "Forma's badge is the same thing" }] } });
  const strictOk = registered.findings.length === 0 && registered.outstanding.length === 1;
  console.log(`${strictOk ? "ok  " : "FAIL"} a registered migration passes the default run and is counted for --strict`);
  return failures.length === 0 && strictOk;
};

// --- command line -----------------------------------------------------------

const flags = new Set(process.argv.slice(2));
if (flags.has("--self-test")) {
  process.exit(selfTest() ? 0 : 1);
} else {
  const input = load();
  const result = audit(input);
  const document = documentOf(input.formaVersion, result);
  if (flags.has("--write")) {
    writeFileSync(join(ROOT, DOC), document);
    console.log(`wrote ${DOC}`);
  }
  if (flags.has("--json")) console.log(JSON.stringify(result, null, 1));
  for (const finding of result.findings) console.log(`${finding.rule}: ${finding.file}: ${finding.detail}`);
  const stale = flags.has("--check-doc") && read(DOC) !== document;
  if (stale) console.log(`${DOC} is out of date; run node tools/forma-conformance.mjs --write`);
  console.log(`${result.findings.length} finding(s); ${result.inventory.formaClasses.length} Forma classes in use; ${result.inventory.localComponents.length} local appearance classes (${result.outstanding.length} to migrate, ${result.inventory.localComponents.length - result.outstanding.length} gaps); ${result.inventory.restyled.length} reviewed Forma restyles; ${result.inventory.tokens.length} governed tokens.`);
  const strictFailure = flags.has("--strict") && result.outstanding.length > 0;
  if (strictFailure) console.log(`--strict: ${result.outstanding.length} local component(s) still to migrate to Forma.`);
  process.exit(result.findings.length > 0 || stale || strictFailure ? 1 : 0);
}
