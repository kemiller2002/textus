#!/usr/bin/env node
// Measures how the built shell behaves as a report grows: 10, 60, 250 and
// 1000 generated documents read from the GitHub double. Reports times, the
// number of requests, in-flight concurrency, DOM size and JS heap. It
// measures; it does not judge. Results are written as JSON and Markdown.
//
//   node tools/measure-scale.mjs [--site site-dist] [--sizes 10,60,250,1000]
//                                [--out docs/evidence/performance]
import { chromium } from "playwright";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { serve } from "../tests/browser/support/static-server.mjs";
import { GitHubDouble } from "../tests/browser/support/github-double.mjs";

const arg = (name, fallback) => { const i = process.argv.indexOf(`--${name}`); return i > 0 ? process.argv[i + 1] : fallback; };
const site = arg("site", "site-dist");
const out = arg("out", "docs/evidence/performance");
const sizes = arg("sizes", "10,60,250,1000").split(",").map(Number);

const ROOT = "reports/scale";
const paragraph = "Moisture readings were compared with the previous visit and with the reference bay, and any change was recorded with the time, the instrument and the surveyor. ";
const document = (i) => [
  `# Document ${i}`, "", `MARKER-${i} identifies this document.`, "",
  ...Array.from({ length: 8 }, (_, s) => [`## Section ${s + 1}`, "", paragraph.repeat(6), "", "| Reading | Value | Note |", "|---|---|---|", ...Array.from({ length: 30 }, (_, r) => `| R${r + 1} | ${i + s + r} | steady |`), ""]).flat(),
].join("\n");

const repository = (count) => {
  const files = Object.fromEntries(Array.from({ length: count }, (_, i) => [`${ROOT}/doc-${String(i + 1).padStart(4, "0")}.md`, Buffer.from(document(i + 1))]));
  const config = ["version: 1", "report:", `  title: Scale ${count}`, "  brand: textus", "  visibility: public", "source:", "  provider: github", "  owner: kemiller2002", "  repository: textus", "  ref: main", `  root: ${ROOT}`, "documents:",
    ...Object.keys(files).map((p) => `  - path: ${p.slice(ROOT.length + 1)}`), ""].join("\n");
  return { files: { ...files, [`${ROOT}/textus.report.yaml`]: Buffer.from(config) }, bytes: Object.values(files).reduce((n, b) => n + b.length, 0) };
};

const hash = (view = "") => `#/report?gh=kemiller2002/textus&ref=main&config=${encodeURIComponent(`${ROOT}/textus.report.yaml`)}${view}`;

const measure = (browser, url) => async (count) => {
  const repo = repository(count);
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
  const github = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repo.files });
  await github.install(context);
  const page = await context.newPage();
  const flight = { now: 0, peak: 0 };
  page.on("request", (r) => { if (r.url().includes("raw.githubusercontent.com")) { flight.now += 1; flight.peak = Math.max(flight.peak, flight.now); } });
  const done = (r) => { if (r.url().includes("raw.githubusercontent.com")) flight.now -= 1; };
  page.on("requestfinished", done);
  page.on("requestfailed", done);
  const t0 = Date.now();
  await page.goto(url + hash("&view=doc&doc=doc-0001"));
  await page.locator("main h1", { hasText: "Document 1" }).first().waitFor({ timeout: 60000 });
  const firstDocumentMs = Date.now() - t0;
  // Reading is possible while the rest loads: time a switch made immediately.
  const t1 = Date.now();
  await page.evaluate((h) => { location.hash = h; }, hash("&view=doc&doc=doc-0002"));
  await page.locator("main h1", { hasText: "Document 2" }).first().waitFor({ timeout: 60000 });
  const switchWhileLoadingMs = Date.now() - t1;
  await page.evaluate((h) => { location.hash = h; }, hash(`&view=search&q=MARKER-${count}`));
  await page.locator("[data-tx-search-coverage=complete]").waitFor({ timeout: 600000 });
  const allLoadedMs = Date.now() - t0;
  const found = await page.locator(".tx-search__hit").count();
  const t2 = Date.now();
  await page.getByRole("searchbox").fill("instrument surveyor");
  await page.getByRole("searchbox").press("Enter");
  await page.locator(".tx-search__count", { hasText: /Showing the first|match/ }).waitFor({ timeout: 120000 });
  await page.locator(".tx-search__hit mark", { hasText: /instrument|surveyor/i }).first().waitFor({ timeout: 120000 });
  const searchMs = Date.now() - t2;
  const t3 = Date.now();
  await page.evaluate((h) => { location.hash = h; }, hash(`&view=doc&doc=doc-${String(count).padStart(4, "0")}`));
  await page.locator("main h1", { hasText: `Document ${count}` }).first().waitFor({ timeout: 60000 });
  const switchLoadedMs = Date.now() - t3;
  const combined = count > 250 ? null : await (async () => {
    const t4 = Date.now();
    await page.evaluate((h) => { location.hash = h; }, hash("&view=combined"));
    await page.waitForFunction((n) => document.querySelectorAll(".tx-combined-section .tx-article").length >= n, count, { timeout: 300000 });
    return { ms: Date.now() - t4, nodes: await page.evaluate(() => document.getElementsByTagName("*").length) };
  })();
  const heap = await page.evaluate(() => performance.memory?.usedJSHeapSize ?? 0);
  await context.close();
  return {
    documents: count, markdownKiB: Math.round(repo.bytes / 1024), firstDocumentMs, switchWhileLoadingMs, allLoadedMs,
    searchLastDocumentFound: found > 0, searchMs, switchLoadedMs,
    combinedViewMs: combined?.ms ?? "not attempted", combinedDomNodes: combined?.nodes ?? "not attempted",
    githubRequests: github.requests.length, peakConcurrentDocumentRequests: flight.peak, jsHeapMiB: Math.round(heap / 1048576),
  };
};

const { server, url } = await serve({ root: site, base: "/textus/" });
const browser = await chromium.launch();
const results = [];
for (const size of sizes) {
  const result = await measure(browser, url)(size).catch((error) => ({ documents: size, error: String(error).split("\n")[0] }));
  console.log(JSON.stringify(result));
  results.push(result);
}
const version = browser.version();
await browser.close();
server.close();

const keys = [...new Set(results.flatMap(Object.keys))].filter((k) => k !== "documents");
mkdirSync(out, { recursive: true });
writeFileSync(join(out, "scale.json"), JSON.stringify({ at: new Date().toISOString(), browser: version, results }, null, 2) + "\n");
writeFileSync(join(out, "scale.md"), [
  "# Scale measurements", "",
  `Generated ${new Date().toISOString()} by \`tools/measure-scale.mjs\` (Chromium ${version}, GitHub double on the same machine, so network time is close to zero).`, "",
  `| Measure | ${results.map((r) => r.documents).join(" | ")} |`, `|---|${results.map(() => "---:").join("|")}|`,
  ...keys.map((k) => `| ${k} | ${results.map((r) => r[k] ?? "—").join(" | ")} |`), "",
].join("\n"));
