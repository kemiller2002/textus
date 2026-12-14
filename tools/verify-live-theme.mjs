#!/usr/bin/env node
// Runtime themes against real GitHub (TXT-116), on a deployed shell or the
// local build. No provider double: the theme files are read from the
// approved theme source on GitHub. Run by hand; reads only.
//
//   node tools/verify-live-theme.mjs [--site https://textus.echelonfoundry.com/] [--out docs/evidence/live]
import { chromium } from "playwright";
import { mkdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { serve } from "../tests/browser/support/static-server.mjs";
import { readPdf } from "../tests/browser/support/pdf.mjs";

const argument = (name, fallback) => {
  const index = process.argv.indexOf(name);
  return index > 0 ? process.argv[index + 1] : fallback;
};

const OUT = argument("--out", "docs/evidence/live");
const LIVE = argument("--site", null);
const proxy = process.env.HTTPS_PROXY ?? process.env.https_proxy;
const DIRECTORY = "examples/ordinary-markdown-synthetic";
const report = (theme, extra = "") =>
  `#/report?gh=kemiller2002/textus&ref=main&dir=${encodeURIComponent(DIRECTORY)}&brand=${encodeURIComponent(`example-harbor@${theme}`)}${extra}`;
const isContent = (url) => /\.(md|markdown)$/i.test(url) || url.includes("/git/trees/");
const check = (name, pass, detail) => ({ name, pass: Boolean(pass), detail: String(detail) });

const verify = async (browser, site, theme, expected) => {
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
  const page = await context.newPage();
  const requests = [];
  page.on("request", (request) => { if (!request.url().startsWith(site)) requests.push({ method: request.method(), url: request.url() }); });
  const themed = () => page.locator(`.tx-app[data-tx-theme-key="${theme}"]`).waitFor({ timeout: 60000 });

  await page.goto(site + report(theme, "&view=combined"));
  await themed();
  await page.locator(".tx-article > p").first().waitFor({ timeout: 60000 });
  const screen = await page.evaluate(() => ({
    proseFontSize: getComputedStyle(document.querySelector(".tx-article > p")).fontSize,
    articleWidth: Math.round(document.querySelector(".tx-article").getBoundingClientRect().width),
    headingColour: getComputedStyle(document.querySelector("main h1")).color,
    surface: getComputedStyle(document.body).backgroundColor,
    inlineStyles: document.querySelectorAll("[style]").length,
  }));

  await page.goto(site + report(theme, "&view=status"));
  await themed();
  const revision = await page.locator(".tx-app").getAttribute("data-tx-theme-revision");
  const before = requests.length;
  await page.getByRole("button", { name: "Get latest styling" }).click();
  await page.locator("#tx-styling").getByText("The styling has not changed.").waitFor({ timeout: 30000 });
  const during = requests.slice(before).map((request) => request.url);

  await page.goto(site + report(theme, "&view=print&print=all"));
  await themed();
  await page.locator(".tx-print-ready").waitFor({ timeout: 90000 });
  await page.emulateMedia({ media: "print" });
  const file = join(OUT, `theme-${theme}.pdf`);
  await page.pdf({ path: file, preferCSSPageSize: true, printBackground: true });
  const pdf = readPdf(file);
  const print = { pageCount: pdf.pageCount, width: Math.round(pdf.width), height: Math.round(pdf.height), leftEdge: Math.round(Math.min(...pdf.words.map((word) => word.x0))) };
  await context.close();

  const themeRequests = requests.map((request) => request.url).filter((url) => url.endsWith("variables.css"));
  return {
    theme, revision, screen, print,
    checks: [
      check("the theme file came from the approved source at a resolved commit", themeRequests.length > 0 && themeRequests.every((url) => new RegExp(`/kemiller2002/textus/[0-9a-f]{40}/themes/${theme}/variables\\.css$`).test(url)), themeRequests.join(" ")),
      check("reading text has the theme's size", screen.proseFontSize === expected.proseFontSize, screen.proseFontSize),
      check("no inline styles", screen.inlineStyles === 0, screen.inlineStyles),
      check("Get latest styling asked GitHub for the theme revision and fetched no document", during.length > 0 && !during.some(isContent), during.join(" ")),
      check("the printed page has the theme's size", print.width === expected.page[0] && print.height === expected.page[1], `${print.width} x ${print.height} pt`),
      check("the printed margin is the theme's", Math.abs(print.leftEdge - expected.leftEdge) <= 2, `${print.leftEdge} pt`),
      check("only GET requests were made", requests.every((request) => request.method === "GET"), [...new Set(requests.map((request) => request.method))].join(", ")),
    ],
  };
};

await mkdir(OUT, { recursive: true });
const local = LIVE === null ? await serve({ root: "site-dist", base: "/textus/" }) : null;
const site = LIVE ?? local.url;
const browser = await chromium.launch(proxy ? { proxy: { server: proxy, bypass: "127.0.0.1,localhost" } } : {});
const results = [
  await verify(browser, site, "clinic-warm", { proseFontSize: "18px", page: [595, 842], leftEdge: 72 }),
  await verify(browser, site, "ledger-cool", { proseFontSize: "15px", page: [612, 792], leftEdge: 36 }),
];
await browser.close();
local?.server.close();

const differ = ["proseFontSize", "articleWidth", "headingColour", "surface"].filter((key) => results[0].screen[key] !== results[1].screen[key]);
const failed = [
  ...results.flatMap((result) => result.checks.filter((item) => !item.pass).map((item) => `${result.theme}: ${item.name} (${item.detail})`)),
  ...(differ.length === 4 ? [] : [`the two themes should differ in size, width, heading colour and surface; they differ in: ${differ.join(", ")}`]),
];
const when = new Date().toISOString();
await writeFile(join(OUT, "theme.json"), JSON.stringify({ when, site, results, failed }, null, 2) + "\n");
await writeFile(join(OUT, "theme.md"), [
  "# Runtime themes against real GitHub",
  "",
  `Run ${when} against \`${site}\`. One unchanged report (\`${DIRECTORY}\` on \`main\`), two themes read from the approved theme source on GitHub. No provider double.`,
  "",
  "| Theme | Styling revision | Reading text | Reading width | Page (pt) | Left margin (pt) | Pages |",
  "|---|---|---|---|---|---|---|",
  ...results.map((result) => `| ${result.theme} | \`${(result.revision ?? "").slice(0, 7)}\` | ${result.screen.proseFontSize} | ${result.screen.articleWidth}px | ${result.print.width} x ${result.print.height} | ${result.print.leftEdge} | ${result.print.pageCount} |`),
  "",
  ...results.flatMap((result) => [`## ${result.theme}`, "", ...result.checks.map((item) => `- ${item.pass ? "pass" : "FAIL"}: ${item.name}`), ""]),
  failed.length ? `**Failed:** ${failed.join("; ")}` : "All checks passed.",
].join("\n") + "\n");
console.log(failed.length ? `FAILED\n${failed.join("\n")}` : `All theme checks passed against ${site}`);
process.exit(failed.length ? 1 : 0);
