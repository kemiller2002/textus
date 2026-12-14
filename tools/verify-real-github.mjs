#!/usr/bin/env node
// Real-GitHub verification of runtime directory publishing (TXT-088).
//
// Every other browser test replaces GitHub with a deterministic double.
// This one does not: the built shell (site-dist) is served locally under
// /textus/ and reads public directories from api.github.com and
// raw.githubusercontent.com, unauthenticated, exactly as a reader's
// browser would. It is run by hand (it depends on the network and on
// GitHub's anonymous rate limit), never as a required CI step.
//
//   node tools/verify-real-github.mjs [--out docs/evidence/real-github] [--site https://textus.echelonfoundry.com/]
//
// Targets are public directories only. Nothing is written to any
// repository: the shell issues GET requests and nothing else.
import { chromium, devices } from "playwright";
import { mkdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { serve } from "../tests/browser/support/static-server.mjs";
import { readPdf, flat } from "../tests/browser/support/pdf.mjs";

const argument = (name, fallback) => {
  const index = process.argv.indexOf(name);
  return index > 0 ? process.argv[index + 1] : fallback;
};

const OUT = argument("--out", "docs/evidence/real-github");

// Each target states what a correct result is, independently of Textus:
// the expected Markdown files are counted from GitHub's own listing.
const TARGETS = [
  {
    name: "owner-documents",
    describe: "A directory of ordinary project documents on the default branch, pasted as a GitHub address",
    owner: "kemiller2002", repository: "textus", ref: "main", directory: "docs/requirements",
    address: "https://github.com/kemiller2002/textus/tree/main/docs/requirements",
    brand: "Textus", search: "directory", device: "iPhone 13",
  },
  {
    name: "branch-with-slash",
    describe: "A nested synthetic corpus on a branch whose name contains a slash, so the address is ambiguous until GitHub is asked",
    owner: "kemiller2002", repository: "textus", ref: "claude/dreamy-bohr-0vv1ib", directory: "examples/ordinary-markdown-synthetic",
    address: "https://github.com/kemiller2002/textus/tree/claude/dreamy-bohr-0vv1ib/examples/ordinary-markdown-synthetic",
    brand: "Example Harbor", search: "gateway", device: null,
  },
  {
    name: "default-branch-link",
    describe: "A report link that names no branch, so the provider's default branch is used",
    owner: "kemiller2002", repository: "textus", ref: null, directory: "docs/implementation",
    link: "#/report?gh=kemiller2002/textus&dir=docs%2Fimplementation&brand=textus",
    brand: null, search: "blocker", device: null,
  },
];

const proxy = process.env.HTTPS_PROXY ?? process.env.https_proxy;

const isMarkdown = (path) => /\.(md|markdown)$/i.test(path);
const isExcluded = (path) => path.split("/").some((segment) => segment.startsWith(".") || segment === "node_modules");

/** GitHub's own answer for how many Markdown files the directory holds. */
const expectedDocuments = async (request, { owner, repository, ref, directory }) => {
  const response = await request.get(`https://api.github.com/repos/${owner}/${repository}/git/trees/${encodeURIComponent(ref ?? "HEAD")}?recursive=1`);
  if (!response.ok()) return { error: `GitHub answered ${response.status()} for the listing` };
  const body = await response.json();
  const paths = body.tree
    .filter((entry) => entry.type === "blob" && entry.path.startsWith(directory + "/"))
    .map((entry) => entry.path.slice(directory.length + 1))
    .filter((path) => isMarkdown(path) && !isExcluded(path));
  return { commit: body.sha, paths, truncated: body.truncated === true };
};

const check = (name, pass, detail) => ({ name, pass: Boolean(pass), detail });

const verify = async (browser, site, target) => {
  const context = await browser.newContext(target.device ? devices[target.device] : { viewport: { width: 1280, height: 900 } });
  const page = await context.newPage();
  const requests = [];
  page.on("request", (request) => { if (/github/.test(new URL(request.url()).host)) requests.push({ method: request.method(), url: request.url() }); });
  const expected = await expectedDocuments(context.request, target);
  const checks = [];
  const started = Date.now();
  try {
    if (expected.error) throw new Error(expected.error);
    if (target.address) {
      await page.goto(site + "#/");
      await page.getByLabel("Repository or directory address").fill(target.address);
      if (target.brand) await page.getByLabel("Brand").selectOption({ label: target.brand });
      await page.getByRole("button", { name: "Open as a report" }).click();
    } else {
      await page.goto(site + target.link);
    }
    const contents = page.locator(".tx-cover__contents li");
    await contents.first().waitFor({ timeout: 45_000 });
    const listed = await contents.count();
    checks.push(check("every Markdown file GitHub lists is in the report", listed === expected.paths.length, `${listed} listed, ${expected.paths.length} expected`));
    const firstVisible = Date.now() - started;

    const address = page.url();
    checks.push(check("the address names the directory and nothing private", address.includes("dir=") && !/token|secret|key=/i.test(address), address.replace(site, "")));
    const revision = (await page.locator(".tx-cover__revision").innerText()).trim();
    checks.push(check("the commit shown is the one GitHub reports", revision.includes(expected.commit.slice(0, 7)), revision));

    await page.screenshot({ path: join(OUT, `${target.name}-cover.png`) });

    await page.goto(`${address}&view=combined`);
    const sections = page.locator(".tx-combined-section");
    await sections.first().waitFor({ timeout: 45_000 });
    await page.waitForFunction((count) => document.querySelectorAll(".tx-combined-section:not([data-tx-state='loading'])").length >= count && !document.querySelector(".tx-combined-section [aria-busy='true']"), expected.paths.length, { timeout: 90_000 }).catch(() => {});
    checks.push(check("the combined view holds every document once", (await sections.count()) === expected.paths.length, `${await sections.count()} sections`));
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    checks.push(check("the combined view does not scroll sideways", overflow <= 0, `${overflow}px`));

    await page.goto(`${address}&view=search&q=${encodeURIComponent(target.search)}`);
    const hits = page.locator(".tx-search__hit");
    await page.locator("[data-tx-search-coverage=complete]").waitFor({ timeout: 90_000 }).catch(() => {});
    const coverage = await page.locator("[data-tx-search-coverage]").first().innerText().catch(() => "no coverage statement");
    checks.push(check(`search for "${target.search}" finds matches in the real documents`, (await hits.count()) > 0, `${await hits.count()} matches shown; ${coverage.trim().split("\n")[0]}`));

    await page.goto(`${address}&view=print&print=all`);
    const ready = page.locator(".tx-print-ready");
    const blocked = page.locator(".tx-print-blocked, [data-tx-print='blocked']");
    await Promise.race([ready.waitFor({ timeout: 120_000 }), blocked.waitFor({ timeout: 120_000 })]).catch(() => {});
    const printable = (await ready.count()) > 0;
    const state = printable ? (await ready.innerText()).trim().split("\n")[0] : "formal print blocked or not ready (see screenshot)";
    checks.push(check("the print view reaches a stated outcome for the whole report", printable || (await blocked.count()) > 0, state));
    let pdf = null;
    if (printable) {
      await page.emulateMedia({ media: "print" });
      const file = join(OUT, `${target.name}.pdf`);
      await page.pdf({ path: file, preferCSSPageSize: true, printBackground: true });
      const read = readPdf(file);
      pdf = { pages: read.pageCount, words: flat(read.text).split(" ").length };
      checks.push(check("the PDF has pages and text", read.pageCount > 0 && pdf.words > 50, `${read.pageCount} pages, ${pdf.words} words`));
      await page.emulateMedia({ media: "screen" });
    } else {
      await page.screenshot({ path: join(OUT, `${target.name}-print.png`) });
    }

    const writes = requests.filter((request) => request.method !== "GET");
    checks.push(check("only GET requests reached GitHub", writes.length === 0, `${requests.length} requests, ${writes.length} not GET`));
    const api = requests.filter((request) => request.url.includes("api.github.com")).length;
    await context.close();
    return { ...target, commit: expected.commit, documents: expected.paths.length, firstVisibleMs: firstVisible, githubRequests: requests.length, apiRequests: api, pdf, checks };
  } catch (error) {
    await page.screenshot({ path: join(OUT, `${target.name}-failure.png`) }).catch(() => {});
    await context.close();
    return { ...target, commit: expected.commit ?? null, documents: expected.paths?.length ?? null, checks: [...checks, check("the run completed", false, String(error.message).split("\n")[0])] };
  }
};

const markdown = (results, when) => [
  "# Real-GitHub verification",
  "",
  `Run ${when} by \`tools/verify-real-github.mjs\` against the built shell, with no provider double:`,
  "the browser read api.github.com and raw.githubusercontent.com directly and anonymously.",
  "",
  ...results.flatMap((result) => [
    `## ${result.name}`,
    "",
    result.describe + ".",
    "",
    `- Source: \`${result.owner}/${result.repository}\`, ref \`${result.ref ?? "(default branch)"}\`, directory \`${result.directory}\``,
    `- Commit GitHub reported: \`${result.commit ?? "unknown"}\`; Markdown files GitHub lists: ${result.documents ?? "unknown"}`,
    ...(result.firstVisibleMs ? [`- Report visible after ${result.firstVisibleMs} ms; ${result.githubRequests} requests to GitHub in the whole run, ${result.apiRequests} of them to the rate-limited API`] : []),
    ...(result.pdf ? [`- PDF: ${result.pdf.pages} pages, ${result.pdf.words} words`] : []),
    "",
    "| Check | Result | Detail |",
    "|---|---|---|",
    ...result.checks.map((item) => `| ${item.name} | ${item.pass ? "pass" : "FAIL"} | ${String(item.detail).replaceAll("|", "\\|")} |`),
    "",
  ]),
].join("\n");

await mkdir(OUT, { recursive: true });
// With --site the deployed shell is verified instead of the local build.
const LIVE = argument("--site", null);
const local = LIVE === null ? await serve({ root: "site-dist", base: "/textus/" }) : null;
const site = LIVE ?? local.url;
const browser = await chromium.launch(proxy ? { proxy: { server: proxy, bypass: "127.0.0.1,localhost" } } : {});
const results = [];
for (const target of TARGETS) results.push(await verify(browser, site, target));
await browser.close();
local?.server.close();

const when = new Date().toISOString();
const failed = results.flatMap((result) => result.checks.filter((item) => !item.pass).map((item) => `${result.name}: ${item.name} (${item.detail})`));
await writeFile(join(OUT, "result.json"), JSON.stringify({ when, results, failed }, null, 2) + "\n");
await writeFile(join(OUT, "result.md"), markdown(results, when) + "\n");
console.log(failed.length ? `FAILED\n${failed.join("\n")}` : `All checks passed for ${results.length} real directories.`);
process.exit(failed.length ? 1 : 0);
