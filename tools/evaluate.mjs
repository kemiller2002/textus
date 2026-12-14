#!/usr/bin/env node
// Evaluates the built Textus site (site-dist) the way a reader meets it: the
// real WebAssembly engine in Chromium, reading the synthetic report from a
// GitHub double. Each check measures one quality dimension and returns
// metrics plus findings; scoring and the report are pure functions of those
// results. Nothing here changes the site.
//
//   node tools/evaluate.mjs [--site site-dist] [--out docs/evidence/evaluation]
//                           [--strict] [--only startup,layout,...]
//
// --strict exits non-zero when any finding has severity "fail".
//
// The report has two parts that must not be confused:
//   1. Measured quality: what the checks below observed in what is built.
//   2. Readiness: nine category results that combine those measurements with
//      the requirement register (docs/implementation/readiness.json). A
//      category cannot score above the share of its P0 requirements that are
//      met, and the verdict is "not ready" while any P0 requirement is unmet
//      or blocked, whatever the measurements say. A finding of severity
//      "blocked" records something only the owner or an upstream release can
//      change; it does not fail --strict, and it does prevent "ready".

import { chromium } from "playwright";
import AxeBuilder from "@axe-core/playwright";
import { gzipSync } from "node:zlib";
import { execFileSync } from "node:child_process";
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { serve } from "../tests/browser/support/static-server.mjs";
import { GitHubDouble, filesFrom } from "../tests/browser/support/github-double.mjs";

// ---------------------------------------------------------------------------
// Options

const argValue = (name, fallback) => {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 && process.argv[i + 1] !== undefined ? process.argv[i + 1] : fallback;
};

const options = Object.freeze({
  site: argValue("site", "site-dist"),
  out: argValue("out", "docs/evidence/evaluation"),
  strict: process.argv.includes("--strict"),
  only: argValue("only", "")?.split(",").filter(Boolean) ?? [],
});

const FIXTURE_ROOT = "examples/helix-note-synthetic";
const CONFIG = `${FIXTURE_ROOT}/textus.report.yaml`;
const HARBOR = `${FIXTURE_ROOT}/textus.report.harbor.yaml`;
const ORDINARY_ROOT = "examples/ordinary-markdown-synthetic";
const ORDINARY = `${ORDINARY_ROOT}/textus.report.yaml`;
const LIVE_SITE = argValue("live", "https://kemiller2002.github.io/textus/");
const REGISTER = JSON.parse(readFileSync("docs/implementation/readiness.json", "utf8"));
const DOCUMENTS = ["summary", "a-background", "chronology", "findings", "supporting-evidence", "10-conclusions"];

const reportHash = (config = CONFIG, view = "") =>
  `#/report?gh=kemiller2002/textus&ref=main&config=${encodeURIComponent(config)}${view}`;

const VIEWS = Object.freeze({
  home: "#/",
  cover: reportHash(),
  document: reportHash(CONFIG, "&view=doc&doc=findings"),
  evidence: reportHash(CONFIG, "&view=doc&doc=supporting-evidence"),
  combined: reportHash(CONFIG, "&view=combined"),
  printAll: reportHash(CONFIG, "&view=print&print=all"),
  printOne: reportHash(CONFIG, "&view=print&print=doc&doc=findings"),
  status: reportHash(CONFIG, "&view=status"),
  harbor: reportHash(HARBOR),
  select: "#/select?repo=kemiller2002/textus&ref=main&path=examples/helix-note-synthetic",
});

// ---------------------------------------------------------------------------
// Findings and scoring (pure)

const finding = (severity, message, detail = undefined) => ({ severity, message, ...(detail === undefined ? {} : { detail }) });
const fail = (message, detail) => finding("fail", message, detail);
const warn = (message, detail) => finding("warn", message, detail);
const info = (message, detail) => finding("info", message, detail);
const blocked = (message, detail) => finding("blocked", message, detail);

/** A threshold finding: fail beyond `failAt`, warn beyond `warnAt`. */
const budget = (label, value, unit, warnAt, failAt) =>
  value > failAt ? [fail(`${label} is ${value}${unit} (budget ${failAt}${unit})`)]
    : value > warnAt ? [warn(`${label} is ${value}${unit} (target ${warnAt}${unit})`)]
      : [];

const PENALTY = { fail: 25, warn: 8, info: 0, blocked: 0 };

const scoreOf = (findings) => Math.max(0, 100 - findings.reduce((sum, f) => sum + PENALTY[f.severity], 0));

const mean = (values) => Math.round(values.reduce((s, v) => s + v, 0) / Math.max(1, values.length));

/** One readiness category: measurements capped by the share of P0 requirements met. */
const categoryResult = (register, scored) => (category) => {
  const checks = scored.filter((r) => r.category === category.id);
  const p0 = register.requirements.filter((r) => r.category === category.id && r.priority === "P0");
  const open = p0.filter((r) => r.gate !== "met");
  // A met requirement counts fully. One that is partly built and tested but
  // not accepted counts half. One that is only planned or wholly blocked
  // counts nothing.
  const credit = (r) => (r.gate === "met" ? 1 : r.status === "partial" || r.status === "tested" ? 0.5 : 0);
  const coverage = p0.length === 0 ? 100 : Math.round((100 * p0.reduce((sum, r) => sum + credit(r), 0)) / p0.length);
  const measured = checks.length === 0 ? undefined : mean(checks.map((r) => r.score));
  const findings = checks.flatMap((r) => r.findings);
  const status =
    findings.some((f) => f.severity === "fail") ? "failing"
    : open.some((r) => r.gate === "unmet") ? "incomplete"
    : open.length > 0 || findings.some((f) => f.severity === "blocked") ? "blocked"
    : measured === undefined ? "met (requirements only; nothing measured here)"
    : "verified";
  return {
    id: category.id, title: category.title, status,
    score: Math.min(measured ?? 100, coverage),
    measured: measured ?? null,
    p0Met: p0.length - open.length, p0Total: p0.length,
    open: open.map((r) => ({ id: r.id, gate: r.gate, note: r.note, next: r.next ?? "" })),
    checks: checks.map((r) => r.id),
  };
};

const summarize = (results, register = REGISTER, complete = true) => {
  const scored = results.map((r) => ({ ...r, score: scoreOf(r.findings) }));
  const measured = mean(scored.map((r) => r.score));
  const counts = ["fail", "warn", "blocked", "info"].map((s) => [s, scored.flatMap((r) => r.findings).filter((f) => f.severity === s).length]);
  const categories = register.categories.map(categoryResult(register, scored));
  const p0 = register.requirements.filter((r) => r.priority === "P0");
  const openP0 = p0.filter((r) => r.gate !== "met");
  const countsOf = Object.fromEntries(counts);
  const ready = complete && openP0.length === 0 && countsOf.fail === 0 && countsOf.blocked === 0;
  return {
    measured, counts: countsOf, categories, results: scored,
    readiness: {
      ready,
      verdict: ready ? "READY" : "NOT READY FOR PRODUCTION",
      p0Met: p0.length - openP0.length, p0Total: p0.length,
      unmet: openP0.filter((r) => r.gate === "unmet").map((r) => r.id),
      blocked: openP0.filter((r) => r.gate === "blocked").map((r) => r.id),
      allChecksRun: complete,
    },
  };
};

const ms = (n) => Math.round(n);
const kib = (bytes) => Math.round(bytes / 1024);

const renderMarkdown = ({ measured, counts, results, categories, readiness }, meta) => [
  "# Textus evaluation",
  "",
  `Generated ${meta.at} by \`tools/evaluate.mjs\` against \`${meta.site}\` (Chromium ${meta.browser}).`,
  "",
  `## Readiness: ${readiness.verdict}`,
  "",
  `${readiness.p0Met} of ${readiness.p0Total} P0 requirements are met. ${readiness.unmet.length} have work outstanding in this repository (${readiness.unmet.join(", ") || "none"}); ${readiness.blocked.length} wait on an owner action or an upstream release (${readiness.blocked.join(", ") || "none"}).${readiness.allChecksRun ? "" : " Not every check was run, so this run cannot conclude readiness."}`,
  "",
  "A category's score is the lower of what was measured and the share of its P0 requirements that are met (a requirement that is partly built and tested but not accepted counts half; a planned or wholly blocked one counts nothing). Requirement status comes from [`readiness.json`](../../implementation/readiness.json).",
  "",
  "| Category | Status | Score | Measured | P0 met | Open |",
  "|---|---|---:|---:|---:|---|",
  ...categories.map((c) => `| ${c.title} | ${c.status} | ${c.score} | ${c.measured ?? "—"} | ${c.p0Met}/${c.p0Total} | ${c.open.map((o) => o.id).join(", ") || "—"} |`),
  "",
  "### Open P0 requirements",
  "",
  "| ID | Gate | What is missing | Next action |",
  "|---|---|---|---|",
  ...categories.flatMap((c) => c.open.map((o) => `| ${o.id} | ${o.gate} | ${o.note} | ${o.next} |`)),
  "",
  "## Measured quality of what is built",
  "",
  `Mean of the check scores: ${measured}/100 — ${counts.fail} fail, ${counts.warn} warn, ${counts.blocked} blocked, ${counts.info} info. This number describes the built shell reading synthetic reports in Chromium. It is not a readiness score.`,
  "",
  "| Check | Category | Score | Findings |",
  "|---|---|---:|---|",
  ...results.map((r) => `| ${r.title} | ${r.category} | ${r.score} | ${r.findings.filter((f) => f.severity !== "info").length || "—"} |`),
  "",
  ...results.flatMap((r) => [
    `## ${r.title} (${r.score})`,
    "",
    r.description,
    "",
    "| Metric | Value |",
    "|---|---|",
    ...Object.entries(r.metrics).map(([k, v]) => `| ${k} | ${typeof v === "object" ? `\`${JSON.stringify(v)}\`` : v} |`),
    "",
    ...(r.findings.length === 0
      ? ["No findings.", ""]
      : [...r.findings.map((f) => `- **${f.severity}** ${f.message}${f.detail ? ` — ${Array.isArray(f.detail) ? f.detail.slice(0, 8).join("; ") : f.detail}` : ""}`), ""]),
  ]),
].join("\n");

// ---------------------------------------------------------------------------
// Browser environment

const startEnvironment = async () => {
  const { server, url } = await serve({ root: options.site, base: "/textus/" });
  const compressed = await serve({ root: options.site, base: "/textus/", compress: true });
  const browser = await chromium.launch();
  const files = { ...filesFrom(FIXTURE_ROOT, FIXTURE_ROOT), ...filesFrom(ORDINARY_ROOT, ORDINARY_ROOT) };

  /** A fresh context with its own GitHub double and diagnostics. */
  const session = async (contextOptions = {}, { gzip = false, repository = files } = {}) => {
    const siteUrl = gzip ? compressed.url : url;
    const context = await browser.newContext({ viewport: { width: 1280, height: 900 }, ...contextOptions });
    const github = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repository });
    await github.install(context);
    const page = await context.newPage();
    const diagnostics = { console: [], pageErrors: [], csp: [], failed: [], responses: [] };
    page.on("console", (m) => (m.type() === "error" || m.type() === "warning") && diagnostics.console.push(`${m.type()}: ${m.text()}`));
    page.on("pageerror", (e) => diagnostics.pageErrors.push(String(e)));
    page.on("requestfailed", (r) => diagnostics.failed.push(`${r.url()} ${r.failure()?.errorText}`));
    page.on("response", (r) => diagnostics.responses.push(r));
    await page.addInitScript(() => {
      window.__csp = [];
      document.addEventListener("securitypolicyviolation", (e) => window.__csp.push(`${e.violatedDirective} ${e.blockedURI}`));
    });
    const open = async (hash) => {
      await page.goto(siteUrl + hash);
      await page.locator(".tx-app").waitFor({ timeout: 30000 });
    };
    // Settled: nothing on screen is loading and GitHub has been quiet for 300 ms.
    const loaded = async () => {
      const quiet = async (previous, deadline) => {
        await page.waitForFunction(() => !document.querySelector(".tx-loading, #tx-startup"), null, { timeout: 30000 });
        await page.waitForTimeout(300);
        const now = github.requests.length;
        return now === previous || Date.now() > deadline ? undefined : quiet(now, deadline);
      };
      await quiet(-1, Date.now() + 30000);
    };
    const close = () => context.close();
    return { context, page, github, diagnostics, open, loaded, close, url: siteUrl };
  };

  return {
    url,
    browserVersion: browser.version(),
    session,
    stop: async () => { await browser.close(); server.close(); compressed.server.close(); },
  };
};

// ---------------------------------------------------------------------------
// Checks. Each: async (env) => { metrics, findings }.

/** A cold start under the given network conditions, timed to each milestone. */
const coldStart = async (env, { gzip, latency, mbit }) => {
  const s = await env.session({}, { gzip });
  if (latency !== undefined) {
    const cdp = await s.context.newCDPSession(s.page);
    await cdp.send("Network.enable");
    await cdp.send("Network.emulateNetworkConditions", { offline: false, latency, downloadThroughput: (mbit * 1e6) / 8, uploadThroughput: (mbit * 1e6) / 8 });
  }
  const t0 = Date.now();
  await s.page.goto(s.url + VIEWS.cover);
  const placeholder = await s.page.locator("#tx-startup").isVisible().catch(() => false);
  await s.page.locator(".tx-app").waitFor({ timeout: 60000 });
  const engine = Date.now() - t0;
  await s.page.locator("#tx-cover-title").waitFor({ timeout: 60000 });
  const cover = Date.now() - t0;
  await s.loaded();
  const complete = Date.now() - t0;
  const fcp = await s.page.evaluate(() => performance.getEntriesByName("first-contentful-paint")[0]?.startTime ?? -1);
  await s.close();
  return { placeholder, fcp: ms(fcp), engine, cover, complete };
};

const startup = {
  id: "startup",
  category: "performance",
  title: "Startup and loading",
  description: "Cold starts of the cover. Budgets apply to the realistic case: gzip in transit (as a CDN serves it) on a 10 Mbit/s, 40 ms connection. Also measured: the same connection with no compression (worst case), a 150 ms round-trip connection (exposes request waterfalls) and no throttling (runtime start-up cost alone).",
  run: async (env) => {
    const typical = await coldStart(env, { gzip: true, latency: 40, mbit: 10 });
    const uncompressed = await coldStart(env, { gzip: false, latency: 40, mbit: 10 });
    const distant = await coldStart(env, { gzip: true, latency: 150, mbit: 50 });
    const local = await coldStart(env, { gzip: true });
    const metrics = {
      firstContentfulPaintMs: typical.fcp,
      engineReadyMs: typical.engine,
      coverMs: typical.cover,
      allDocumentsMs: typical.complete,
      uncompressedCoverMs: uncompressed.cover,
      highLatencyCoverMs: distant.cover,
      unthrottledEngineMs: local.engine,
      startupPlaceholderShown: typical.placeholder,
    };
    return {
      metrics,
      findings: [
        ...(typical.placeholder ? [] : [fail("The startup placeholder was not visible before the engine started")]),
        ...(typical.fcp < 0 ? [warn("No first-contentful-paint entry was recorded")] : budget("First contentful paint", typical.fcp, " ms", 1000, 2500)),
        ...budget("Time to cover (10 Mbit/s, 40 ms, gzip)", typical.cover, " ms", 3000, 6000),
        ...budget("Time to the full report (10 Mbit/s, 40 ms, gzip)", typical.complete, " ms", 4000, 8000),
        ...budget("Time to cover at 150 ms round trips", distant.cover, " ms", 3000, 6000),
        ...budget("Runtime start-up with no network cost", local.engine, " ms", 800, 2000),
        ...budget("Time to cover with no compression (worst case)", uncompressed.cover, " ms", 6000, 12000),
      ],
    };
  },
};

const payload = {
  id: "payload",
  category: "performance",
  title: "Payload",
  description: "Bytes the site itself serves for a cold report open, raw and gzip-estimated (GitHub Pages compresses text), and the largest files.",
  run: async (env) => {
    const s = await env.session();
    await s.open(VIEWS.cover);
    await s.loaded();
    const own = s.diagnostics.responses.filter((r) => r.url().startsWith(s.url));
    const bodies = await Promise.all(own.map(async (r) => ({ url: r.url().slice(s.url.length), body: await r.body().catch(() => Buffer.alloc(0)) })));
    await s.close();
    const sized = bodies.map(({ url, body }) => ({ url, raw: body.length, gzip: gzipSync(body).length }));
    const total = (key, filter = () => true) => sized.filter(filter).reduce((n, f) => n + f[key], 0);
    const framework = (f) => f.url.startsWith("_framework/");
    const largest = [...sized].sort((a, b) => b.gzip - a.gzip).slice(0, 6).map((f) => `${f.url} ${kib(f.gzip)} KiB gz`);
    const metrics = {
      requests: sized.length,
      rawKiB: kib(total("raw")),
      gzipKiB: kib(total("gzip")),
      frameworkGzipKiB: kib(total("gzip", framework)),
      cssGzipKiB: kib(total("gzip", (f) => f.url.endsWith(".css"))),
      fontGzipKiB: kib(total("gzip", (f) => /\.(woff2?|ttf)$/.test(f.url))),
      largest,
    };
    return {
      metrics,
      findings: [
        ...budget("Total transfer (gzip estimate)", metrics.gzipKiB, " KiB", 2500, 5000),
        ...(metrics.requests > 60 ? [info(`${metrics.requests} requests; with HTTP/2 the waterfall depth matters more than the count (see startup at 150 ms round trips)`)] : []),
      ],
    };
  },
};

const network = {
  id: "network",
  category: "performance",
  title: "GitHub request budget",
  description: "Requests to GitHub for opening a report, moving between views and refreshing. Unauthenticated readers get 60 API calls an hour, so API calls are the scarce resource.",
  run: async (env) => {
    const s = await env.session();
    const count = () => ({ api: s.github.requests.filter((u) => u.includes("api.github.com")).length, raw: s.github.requests.filter((u) => u.includes("raw.githubusercontent.com")).length });
    await s.open(VIEWS.cover);
    await s.loaded();
    const open = count();
    const duplicates = Object.entries(s.github.requests.reduce((m, u) => ({ ...m, [u]: (m[u] ?? 0) + 1 }), {})).filter(([, n]) => n > 1).map(([u, n]) => `${n}× ${u.replace(/https:\/\/[^/]+/, "")}`);
    for (const view of [VIEWS.document, VIEWS.combined, VIEWS.printAll, VIEWS.cover]) {
      await s.page.evaluate((h) => { location.hash = h; }, view);
      await s.page.locator(".tx-app").waitFor();
    }
    await s.loaded();
    const afterViews = count();
    const seenAtOpen = new Set(s.github.requests.slice(0, open.api + open.raw));
    const refetched = s.github.requests.slice(open.api + open.raw).filter((u) => seenAtOpen.has(u));
    const firstAssetLoads = s.github.requests.slice(open.api + open.raw).filter((u) => !seenAtOpen.has(u));
    await s.page.reload();
    await s.loaded();
    const afterReload = count();
    await s.close();
    const metrics = {
      openApiCalls: open.api,
      openRawFetches: open.raw,
      viewSwitchApiCalls: afterViews.api - open.api,
      viewSwitchRawFetches: afterViews.raw - open.raw,
      reloadApiCalls: afterReload.api - afterViews.api,
      reloadRawFetches: afterReload.raw - afterViews.raw,
    };
    return {
      metrics,
      findings: [
        ...budget("API calls to open a report", open.api, "", 2, 4),
        ...(duplicates.length ? [fail("Duplicate GitHub requests while opening a report", duplicates)] : []),
        ...(metrics.viewSwitchApiCalls > 0 ? [fail("Switching views inside a loaded report called the GitHub API again")] : []),
        ...(refetched.length ? [fail("Switching views re-downloaded files already fetched", refetched.map((u) => u.replace(/https:\/\/[^/]+/, "")))] : []),
        ...(firstAssetLoads.length ? [info(`${firstAssetLoads.length} images or attachments loaded when first shown`, firstAssetLoads.map((u) => u.split("/").pop()))] : []),
        ...budget("API calls on reload", metrics.reloadApiCalls, "", 2, 4),
        ...(metrics.reloadRawFetches > 0 ? [info(`Reload re-downloads ${metrics.reloadRawFetches} files: nothing persists across page loads (by design for privacy; public reports could use the HTTP cache)`)] : []),
      ],
    };
  },
};

const accessibility = {
  id: "accessibility",
  category: "accessibility",
  title: "Accessibility (axe, WCAG 2.2 AA)",
  description: "axe-core with WCAG 2.0–2.2 A/AA rules on every view, plus best practices reported as warnings.",
  run: async (env) => {
    const s = await env.session();
    const views = ["home", "cover", "document", "evidence", "combined", "printAll", "status", "harbor", "select"];
    const perView = [];
    for (const name of views) {
      await s.page.goto(s.url + VIEWS[name]);
      await s.page.locator(".tx-app").waitFor();
      await s.loaded();
      const result = await new AxeBuilder({ page: s.page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa", "best-practice"]).analyze();
      perView.push({ name, violations: result.violations });
    }
    await s.close();
    // The same rules in the dark colour scheme, where contrast differs.
    const dark = await env.session({ colorScheme: "dark" });
    for (const name of ["cover", "document", "combined"]) {
      await dark.open(VIEWS[name]);
      await dark.loaded();
      const result = await new AxeBuilder({ page: dark.page }).withTags(["wcag2a", "wcag2aa", "wcag21aa", "wcag22aa"]).analyze();
      perView.push({ name: `${name} (dark)`, violations: result.violations });
    }
    await dark.close();
    // Failure states: rate limited, and a document that cannot be fetched.
    const limited = await env.session();
    limited.github.rateLimited = true;
    await limited.open(VIEWS.cover);
    await limited.loaded();
    perView.push({ name: "rate limited", violations: (await new AxeBuilder({ page: limited.page }).withTags(["wcag2a", "wcag2aa", "wcag21aa", "wcag22aa"]).analyze()).violations });
    await limited.close();
    const broken = await env.session();
    broken.github.failures.set(`${FIXTURE_ROOT}/findings.md`, 500);
    await broken.open(VIEWS.document);
    await broken.loaded();
    perView.push({ name: "failed document", violations: (await new AxeBuilder({ page: broken.page }).withTags(["wcag2a", "wcag2aa", "wcag21aa", "wcag22aa"]).analyze()).violations });
    await broken.close();
    const all = perView.flatMap(({ name, violations }) =>
      violations.map((v) => ({ view: name, id: v.id, impact: v.impact, bestPractice: v.tags.includes("best-practice") && !v.tags.some((t) => t.startsWith("wcag")), nodes: v.nodes.length, target: v.nodes[0]?.target?.join(" ") })));
    const byRule = Object.values(all.reduce((m, v) => ({ ...m, [v.id]: { ...v, views: [...(m[v.id]?.views ?? []), v.view] } }), {}));
    return {
      metrics: { viewsChecked: perView.length, wcagViolations: all.filter((v) => !v.bestPractice).length, bestPracticeIssues: all.filter((v) => v.bestPractice).length },
      findings: byRule.map((v) => {
        const text = `${v.id} (${v.impact}) on ${v.views.join(", ")}`;
        return v.bestPractice ? warn(text, v.target) : (v.impact === "serious" || v.impact === "critical") ? fail(text, v.target) : warn(text, v.target);
      }),
    };
  },
};

const layout = {
  id: "layout",
  category: "visual",
  title: "Responsive layout",
  description: "Horizontal overflow and elements wider than the viewport at five widths, and WCAG 2.2 target size (24×24 CSS px) on touch widths.",
  run: async (env) => {
    const widths = [320, 375, 768, 1024, 1440];
    const views = ["home", "cover", "document", "evidence", "combined", "select"];
    const overflow = [];
    const targets = [];
    for (const width of widths) {
      const s = await env.session({ viewport: { width, height: 800 }, hasTouch: width < 1024 });
      for (const name of views) {
        await s.page.goto(s.url + VIEWS[name]);
        await s.page.locator(".tx-app").waitFor();
        await s.loaded();
        const measured = await s.page.evaluate((touch) => {
          const doc = document.documentElement;
          const vw = doc.clientWidth;
          const describe = (el) => `${el.tagName.toLowerCase()}${el.id ? "#" + el.id : ""}${el.classList.length ? "." + [...el.classList].slice(0, 2).join(".") : ""}`;
          const scrollsInside = (el) => { for (let p = el.parentElement; p; p = p.parentElement) { const o = getComputedStyle(p).overflowX; if (o === "auto" || o === "scroll" || o === "hidden") return true; } return false; };
          const wide = [...document.querySelectorAll("body *")]
            .filter((el) => { const r = el.getBoundingClientRect(); return r.width > 0 && r.right > vw + 1 && !scrollsInside(el); })
            .map(describe).slice(0, 5);
          const small = touch
            ? [...document.querySelectorAll("a[href], button, input, select, summary, [role=button]")]
              // WCAG 2.5.8 exempts inline links in text and disabled controls; a
              // labelled input's target is its label as well.
              .filter((el) => !el.disabled)
              .filter((el) => {
                const r = el.getBoundingClientRect();
                if (r.width === 0 || r.height === 0) return false;
                const inline = getComputedStyle(el).display === "inline" && el.closest("p, li, td, th, figcaption, blockquote");
                const label = el.labels?.[0]?.getBoundingClientRect();
                const target = label && label.width >= r.width ? { width: Math.max(r.width, label.width), height: Math.max(r.height, label.height) } : r;
                return !inline && (target.width < 24 || target.height < 24);
              })
              .map((el) => `${describe(el)} ${Math.round(el.getBoundingClientRect().width)}×${Math.round(el.getBoundingClientRect().height)}`).slice(0, 6)
            : [];
          return { scroll: doc.scrollWidth > vw + 1, wide, small };
        }, width < 1024);
        if (measured.scroll || measured.wide.length) overflow.push({ width, view: name, ...measured });
        if (measured.small.length) targets.push({ width, view: name, small: measured.small });
      }
      await s.close();
    }
    return {
      metrics: { combinations: widths.length * views.length, overflowing: overflow.length, smallTargetViews: targets.length },
      findings: [
        ...overflow.map((o) => (o.scroll ? fail : warn)(`${o.view} at ${o.width}px ${o.scroll ? "scrolls horizontally" : "has content past the viewport edge"}`, o.wide)),
        ...Object.values(targets.reduce((m, t) => {
          const key = t.small.map((x) => x.replace(/ \d+×\d+$/, "")).join("|");
          return { ...m, [key]: { ...t, views: [...(m[key]?.views ?? []), `${t.view}@${t.width}`] } };
        }, {})).map((t) => warn(`Touch targets under 24×24 px on ${t.views.join(", ")}`, t.small)),
      ],
    };
  },
};

const navigation = {
  id: "navigation",
  category: "performance",
  title: "Navigation responsiveness",
  description: "Time from activating a contents link or the next-document control to the new document heading being on screen, once the report is loaded.",
  run: async (env) => {
    const s = await env.session();
    await s.open(VIEWS.cover);
    await s.loaded();
    const timings = [];
    // Measured inside the page: from the hash change to the frame after the
    // main heading changes, so Playwright round trips are not counted.
    const switchTo = (hash) =>
      s.page.evaluate((h) => new Promise((resolve) => {
        const before = document.querySelector("main h1")?.textContent;
        const t0 = performance.now();
        const poll = () => {
          const now = document.querySelector("main h1")?.textContent;
          if (now !== undefined && now !== before) requestAnimationFrame(() => resolve(performance.now() - t0));
          else if (performance.now() - t0 > 5000) resolve(5000);
          else requestAnimationFrame(poll);
        };
        location.hash = h;
        requestAnimationFrame(poll);
      }), hash);
    for (const id of DOCUMENTS) timings.push(ms(await switchTo(reportHash(CONFIG, `&view=doc&doc=${id}`))));
    const combined = ms(await switchTo(VIEWS.combined));
    await s.close();
    const sorted = [...timings].sort((a, b) => a - b);
    const p50 = sorted[Math.floor(sorted.length / 2)];
    const max = sorted[sorted.length - 1];
    return {
      metrics: { documentSwitchP50Ms: p50, documentSwitchMaxMs: max, combinedSwitchMs: combined, samples: timings },
      findings: [...budget("Median document switch", p50, " ms", 100, 300), ...budget("Slowest document switch", max, " ms", 200, 600), ...budget("Switch to combined view", combined, " ms", 250, 800)],
    };
  },
};

const integrity = {
  id: "integrity",
  category: "fidelity",
  title: "Content integrity",
  description: "In the combined view: unique ids, every in-page link has a target, images have text alternatives, new-window links are isolated, and the projection stays semantic (no inline styles).",
  run: async (env) => {
    const s = await env.session();
    await s.open(VIEWS.combined);
    await s.loaded();
    const r = await s.page.evaluate(() => {
      const ids = [...document.querySelectorAll("[id]")].map((e) => e.id);
      const duplicates = [...new Set(ids.filter((id, i) => ids.indexOf(id) !== i))];
      const anchors = [...document.querySelectorAll('a[href^="#"]')].map((a) => a.getAttribute("href"))
        .filter((h) => h.length > 1 && !h.startsWith("#/"));
      const broken = anchors.filter((h) => !document.getElementById(decodeURIComponent(h.slice(1))));
      const hashRoutes = [...document.querySelectorAll('a[href^="#/"]')].length;
      const imagesWithoutAlt = [...document.querySelectorAll("img")].filter((i) => !i.hasAttribute("alt")).map((i) => i.src);
      const blank = [...document.querySelectorAll('a[target="_blank"]')].filter((a) => !/noopener/.test(a.rel)).map((a) => a.href);
      const inlineStyles = [...document.querySelectorAll("[style]")].filter((e) => !e.closest("#tx-startup")).map((e) => e.tagName.toLowerCase());
      const headings = [...document.querySelectorAll("main h1, main h2, main h3, main h4, main h5, main h6")].map((h) => Number(h.tagName[1]));
      const skips = headings.filter((level, i) => i > 0 && level > headings[i - 1] + 1).length;
      const emptyLinks = [...document.querySelectorAll("a")].filter((a) => !a.textContent.trim() && !a.getAttribute("aria-label") && !a.querySelector("img[alt]")).length;
      return { ids: ids.length, duplicates, inPageLinks: anchors.length, broken, hashRoutes, imagesWithoutAlt, blank, inlineStyles, headingSkips: skips, emptyLinks };
    });
    await s.close();
    return {
      metrics: { elementsWithIds: r.ids, inPageLinks: r.inPageLinks, routeLinks: r.hashRoutes, headingLevelSkips: r.headingSkips },
      findings: [
        ...(r.duplicates.length ? [fail(`${r.duplicates.length} duplicate ids in the combined view`, r.duplicates)] : []),
        ...(r.broken.length ? [fail(`${r.broken.length} in-page links have no target`, r.broken)] : []),
        ...(r.imagesWithoutAlt.length ? [fail("Images without a text alternative", r.imagesWithoutAlt)] : []),
        ...(r.blank.length ? [fail("New-window links without rel=noopener", r.blank)] : []),
        ...(r.inlineStyles.length ? [warn(`${r.inlineStyles.length} elements carry inline styles`, r.inlineStyles)] : []),
        ...(r.headingSkips ? [warn(`Heading levels skip ${r.headingSkips} times in the combined view`)] : []),
        ...(r.emptyLinks ? [fail(`${r.emptyLinks} links have no accessible text`)] : []),
      ],
    };
  },
};

const hygiene = {
  id: "hygiene",
  category: "security",
  title: "Runtime hygiene",
  description: "Console errors and warnings, uncaught exceptions, Content-Security-Policy violations and failed requests across every view.",
  run: async (env) => {
    const s = await env.session();
    for (const name of Object.keys(VIEWS)) {
      await s.page.goto(s.url + VIEWS[name]);
      await s.page.locator(".tx-app").waitFor();
      await s.loaded();
    }
    const csp = await s.page.evaluate(() => window.__csp);
    const ownMissing = s.diagnostics.responses.filter((r) => r.url().startsWith(s.url) && r.status() >= 400).map((r) => `${r.status()} ${r.url().slice(s.url.length)}`);
    await s.close();
    const unique = (xs) => [...new Set(xs)];
    return {
      metrics: { consoleMessages: s.diagnostics.console.length, pageErrors: s.diagnostics.pageErrors.length, cspViolations: csp.length, failedRequests: s.diagnostics.failed.length, ownErrors: ownMissing.length },
      findings: [
        ...(s.diagnostics.pageErrors.length ? [fail("Uncaught exceptions", unique(s.diagnostics.pageErrors))] : []),
        ...unique(s.diagnostics.console).map((m) => (m.startsWith("error") ? fail : warn)(`Console ${m.slice(0, 160)}`)),
        ...(csp.length ? [fail("Content-Security-Policy violations", unique(csp))] : []),
        ...(ownMissing.length ? [fail("The site requested files it does not serve", unique(ownMissing))] : []),
      ],
    };
  },
};

const print = {
  id: "print",
  category: "print",
  title: "Print (Folio)",
  description: "Formal print of the incomplete fixture report must be blocked. The Findings document printed to PDF by Chromium: interface chrome hidden, no text past the page margins (measured in the PDF with pdftotext), page count and time to produce.",
  run: async (env) => {
    const s = await env.session({ viewport: { width: 816, height: 1056 } });
    // The fixture's complete report is missing a required asset, so formal
    // print must be blocked and say why.
    await s.open(VIEWS.printAll);
    await s.loaded();
    const blocked = await s.page.locator(".tx-print-blocked").count() > 0;
    // The Findings document (long table, footnotes) is complete and printable.
    await s.open(VIEWS.printOne);
    await s.loaded();
    await s.page.emulateMedia({ media: "print" });
    const chrome = await s.page.evaluate(() =>
      [...document.querySelectorAll(".tx-chrome, .tx-masthead, .tx-nav, .tx-footer, button, form")]
        .filter((e) => getComputedStyle(e).display !== "none" && e.getBoundingClientRect().height > 0).length);
    const t0 = Date.now();
    const pdf = await s.page.pdf({ preferCSSPageSize: true, printBackground: true });
    const pdfMs = Date.now() - t0;
    await s.close();
    const file = join(options.out, "findings.pdf");
    mkdirSync(options.out, { recursive: true });
    writeFileSync(file, pdf);
    const measured = (() => {
      try {
        const info = execFileSync("pdfinfo", [file], { encoding: "utf8" });
        const [, w, h] = info.match(/Page size:\s+([\d.]+) x ([\d.]+)/);
        const pages = Number(info.match(/Pages:\s+(\d+)/)[1]);
        const words = [...execFileSync("pdftotext", ["-bbox", file, "-"], { encoding: "utf8" }).matchAll(/xMin="([\d.]+)"[^>]*xMax="([\d.]+)"[^>]*>([^<]*)</g)]
          .map(([, x0, x1, word]) => ({ x0: Number(x0), x1: Number(x1), word }));
        return { width: Number(w), height: Number(h), pages, words };
      } catch {
        return undefined;
      }
    })();
    const metrics = measured === undefined
      ? { pdfKiB: kib(pdf.length), pdfMs, visibleChromeElements: chrome, measured: "pdftotext not available" }
      : (() => {
        const left = Math.min(...measured.words.map((w) => w.x0));
        const right = Math.max(...measured.words.map((w) => w.x1));
        return { completeReportBlocked: blocked, pdfPages: measured.pages, pageSizePt: `${measured.width}×${measured.height}`, leftMarginPt: Math.round(left), rightMarginPt: Math.round(measured.width - right), pdfKiB: kib(pdf.length), pdfMs, visibleChromeElements: chrome };
      })();
    const clipped = measured?.words.filter((w) => w.x1 > measured.width - 18 || w.x0 < 18).map((w) => w.word).slice(0, 8) ?? [];
    return {
      metrics,
      findings: [
        ...(blocked ? [] : [fail("Formal print of a report with a missing required asset was not blocked")]),
        ...(chrome ? [fail(`${chrome} interface elements still visible when printing`)] : []),
        ...(clipped.length ? [fail("Text runs into the page edge (within 0.25 in)", clipped)] : []),
        ...(measured !== undefined && metrics.rightMarginPt < 36 ? [warn(`Right margin is only ${metrics.rightMarginPt} pt: something is wider than the text column`)] : []),
        ...budget("PDF generation", pdfMs, " ms", 4000, 10000),
      ],
    };
  },
};

const keyboard = {
  id: "keyboard",
  category: "accessibility",
  title: "Keyboard",
  description: "The first Tab reaches a skip link that moves focus to the main content, and focus is visible.",
  run: async (env) => {
    const s = await env.session();
    await s.open(VIEWS.document);
    await s.loaded();
    await s.page.evaluate(() => document.activeElement?.blur());
    await s.page.keyboard.press("Tab");
    const first = await s.page.evaluate(() => {
      const el = document.activeElement;
      const style = getComputedStyle(el);
      return { text: el?.textContent?.trim(), href: el?.getAttribute("href"), outline: style.outlineStyle !== "none" && parseFloat(style.outlineWidth) > 0, shadow: style.boxShadow !== "none" };
    });
    await s.page.keyboard.press("Enter");
    await s.page.waitForTimeout(150);
    const afterSkip = await s.page.evaluate(() => document.activeElement?.closest("main") !== null || document.activeElement?.tagName === "MAIN");
    await s.close();
    return {
      metrics: { firstFocus: first.text ?? "(none)", focusIndicator: first.outline || first.shadow, skipLandsInMain: afterSkip },
      findings: [
        ...(/skip/i.test(first.text ?? "") ? [] : [fail(`The first Tab stop is "${first.text}", not a skip link`)]),
        ...(first.outline || first.shadow ? [] : [fail("The focused skip link has no visible focus indicator")]),
        ...(afterSkip ? [] : [fail("Activating the skip link does not move focus into main")]),
      ],
    };
  },
};

/** Static scan: generated markup and Textus CSS must not hardcode brand values. */
const brand = {
  id: "brand",
  category: "visual",
  title: "Brand hygiene (static)",
  description: "Textus CSS uses Forma/Folio tokens, not literal colours or font names, so a brand change needs no CSS change. F# view code emits no inline styles.",
  run: async () => {
    const stylesDir = "web/styles";
    const sheets = readdirSync(stylesDir).filter((f) => f.endsWith(".css"));
    const literal = sheets.flatMap((file) =>
      readFileSync(join(stylesDir, file), "utf8").split("\n").flatMap((line, i) => {
        const code = line.replace(/\/\*.*?\*\//g, "");
        const stripVars = (text) => { const next = text.replace(/var\([^()]*\)/g, ""); return next === text ? text : stripVars(next); };
        const values = stripVars(code);
        const colour = /#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(|\boklch\(/.test(values) && !/^\s*--/.test(code);
        const font = [...code.matchAll(/font-family\s*:\s*([^;}]+)/g)].some(([, value]) => !/^(var\(|inherit|initial|unset)/.test(value.trim()));
        return colour || font ? [`${file}:${i + 1} ${code.trim().slice(0, 90)}`] : [];
      }));
    const fsSources = ["src/Textus.App/Views.fs", "src/Textus.Core/Render.fs", "src/Textus.Core/Html.fs"];
    const inline = fsSources.flatMap((file) => readFileSync(file, "utf8").split("\n").flatMap((line, i) => (/"style"/.test(line) ? [`${file}:${i + 1}`] : [])));
    return {
      metrics: { stylesheets: sheets.length, literalValues: literal.length, inlineStyleSites: inline.length },
      findings: [
        ...literal.map((l) => warn(`Literal colour or font outside a token: ${l}`)),
        ...(inline.length ? [fail("View code can emit inline styles", inline)] : []),
      ],
    };
  },
};


/** A synthetic report far larger than the fixture: 60 long documents. */
const largeRepository = (count = 60) => {
  const root = "examples/scale";
  const paragraph = (d, p) => `Paragraph ${p} of document ${d}. ${"The record notes an observation with a reference to the log and a date. ".repeat(6)}`;
  const table = (d) => ["| ID | Statement | Support |", "|---|---|---|", ...Array.from({ length: 30 }, (_, r) => `| ${d}-${r} | Statement ${r} about item ${r} | [Log](#section-1) |`)].join("\n");
  const doc = (d) => [`# Document ${d}`, "", ...Array.from({ length: 8 }, (_, sct) => [`## Section ${sct + 1}`, "", ...Array.from({ length: 6 }, (_, p) => paragraph(d, p)), "", sct === 3 ? table(d) : "", ""].join("\n\n"))].join("\n");
  const docs = Object.fromEntries(Array.from({ length: count }, (_, i) => [`${root}/doc-${String(i + 1).padStart(2, "0")}.md`, Buffer.from(doc(i + 1))]));
  const config = ["version: 1", "report:", "  id: scale", "  title: Scale test", "  brand: helix-note", "  visibility: public", "source:", "  provider: github", "  owner: kemiller2002", "  repository: textus", "  ref: main", `  root: ${root}`, "documents:",
    ...Object.keys(docs).map((p) => `  - path: ${p.slice(root.length + 1)}`)].join("\n");
  return { files: { ...docs, [`${root}/textus.report.yaml`]: Buffer.from(config) }, config: `${root}/textus.report.yaml`, bytes: Object.values(docs).reduce((n, b) => n + b.length, 0) };
};

const scale = {
  id: "scale",
  category: "performance",
  title: "Scale (60 documents)",
  description: "A generated report of 60 long documents (8 sections, a 30-row table each, about 1.7 MB of Markdown): time to load everything, to switch documents once loaded, and to open the combined view; and the size of the page it produces.",
  run: async (env) => {
    const large = largeRepository();
    const s = await env.session({}, { repository: large.files });
    const hash = reportHash(large.config);
    const t0 = Date.now();
    await s.open(hash);
    await s.page.locator("#tx-cover-title").waitFor();
    const cover = Date.now() - t0;
    await s.loaded();
    const all = Date.now() - t0;
    const switchTo = (h) => s.page.evaluate((target) => new Promise((resolve) => {
      const before = document.querySelector("main h1")?.textContent;
      const start = performance.now();
      const poll = () => {
        const now = document.querySelector("main h1")?.textContent;
        if (now !== undefined && now !== before) requestAnimationFrame(() => resolve(performance.now() - start));
        else if (performance.now() - start > 20000) resolve(20000);
        else requestAnimationFrame(poll);
      };
      location.hash = target;
      requestAnimationFrame(poll);
    }), h);
    const docSwitch = [];
    for (const n of [1, 30, 60, 2]) docSwitch.push(ms(await switchTo(reportHash(large.config, `&view=doc&doc=doc-${String(n).padStart(2, "0")}`))));
    const tCombined = Date.now();
    await s.page.evaluate((h) => { location.hash = h; }, reportHash(large.config, "&view=combined"));
    await s.page.waitForFunction(() => document.querySelectorAll(".tx-combined-section .tx-article").length >= 60, null, { timeout: 60000 });
    const combined = Date.now() - tCombined;
    const nodes = await s.page.evaluate(() => document.getElementsByTagName("*").length);
    const back = ms(await switchTo(reportHash(large.config, "&view=doc&doc=doc-05")));
    const heap = await s.page.evaluate(() => performance.memory?.usedJSHeapSize ?? 0);
    await s.close();
    const median = [...docSwitch].sort((a, b) => a - b)[Math.floor(docSwitch.length / 2)];
    return {
      metrics: { markdownKiB: kib(large.bytes), coverMs: cover, allDocumentsMs: all, documentSwitchMedianMs: median, documentSwitchSamples: docSwitch, combinedViewMs: combined, combinedDomNodes: nodes, combinedToDocumentMs: back, jsHeapMiB: Math.round(heap / 1048576) },
      findings: [
        ...budget("Cover of a 60-document report", cover, " ms", 2000, 5000),
        ...budget("Loading all 60 documents", all, " ms", 6000, 15000),
        ...budget("Median document switch in a 60-document report", median, " ms", 150, 500),
        ...budget("Opening the combined view of 60 documents", combined, " ms", 2500, 8000),
        ...budget("Leaving the combined view for one document", back, " ms", 400, 1500),
      ],
    };
  },
};

// The corpus documents as plain words, for comparing with what is rendered.
const sourceWords = (markdown) =>
  markdown
    .replace(/^---\n[\s\S]*?\n---\n/, "")
    .replace(/```[\s\S]*?```/g, " ")
    .replace(/^\[[^\]]+\]:.*$/gm, " ") // reference definitions are link targets, not text
    .replace(/<[^>]+>/g, " ")
    .replace(/!?\[([^\]]*)\]\([^)]*\)/g, "$1")
    .replace(/\[\^?[^\]]*\]:?/g, " ")
    .replace(/https?:\S+/g, " ")
    .split(/[^\p{L}\p{N}]+/u)
    .filter((w) => w.length >= 5);

const fidelity = {
  id: "fidelity",
  category: "fidelity",
  title: "Document fidelity (ordinary Markdown)",
  description: "Nine documents that were not written for Textus (research notes, a clinical-style summary, API reference, legal summary, long table, Unicode names, legacy formatting), shown as one combined report. Every word of five letters or more in the Markdown sources must appear in the rendered report; every document must appear once; ids must be unique.",
  run: async (env) => {
    const s = await env.session();
    await s.open(reportHash(ORDINARY, "&view=combined"));
    await s.loaded();
    const rendered = await s.page.evaluate(() => ({
      // innerText keeps block boundaries apart; textContent would join the
      // last word of one block to the first of the next.
      text: document.querySelector("main").innerText,
      sections: [...document.querySelectorAll(".tx-combined-section")].map((e) => e.getAttribute("data-tx-occurrence") ?? e.id),
      duplicateIds: [...document.querySelectorAll("[id]")].map((e) => e.id).filter((id, i, all) => all.indexOf(id) !== i),
      brokenImages: [...document.querySelectorAll("main img")].filter((i) => i.complete && i.naturalWidth === 0).map((i) => i.getAttribute("src")),
      tableRows: document.querySelectorAll("main table tbody tr").length,
    }));
    await s.close();
    const sources = readdirSync(ORDINARY_ROOT, { recursive: true }).filter((f) => /\.(md|markdown)$/.test(f));
    const present = new Set(rendered.text.split(/[^\p{L}\p{N}]+/u));
    const lost = sources.flatMap((f) => [...new Set(sourceWords(readFileSync(join(ORDINARY_ROOT, f), "utf8")))].filter((w) => !present.has(w)).map((w) => `${f}: ${w}`));
    const words = sources.reduce((n, f) => n + sourceWords(readFileSync(join(ORDINARY_ROOT, f), "utf8")).length, 0);
    return {
      metrics: { documents: sources.length, sectionsRendered: rendered.sections.length, sourceWordsChecked: words, wordsMissing: lost.length, duplicateIds: rendered.duplicateIds.length, brokenImages: rendered.brokenImages.length, tableRows: rendered.tableRows },
      findings: [
        ...(rendered.sections.length === sources.length ? [] : [fail(`${sources.length} documents were selected but ${rendered.sections.length} sections were rendered`)]),
        ...(lost.length ? [fail("Words in the Markdown sources do not appear in the rendered report", lost)] : []),
        ...(rendered.duplicateIds.length ? [fail("Duplicate element ids in the combined report", rendered.duplicateIds)] : []),
        ...(rendered.brokenImages.length ? [fail("Images did not load", rendered.brokenImages)] : []),
        ...(rendered.tableRows >= 80 ? [] : [fail(`The 80-row table rendered only ${rendered.tableRows} rows in total`)]),
      ],
    };
  },
};

const search = {
  id: "search",
  category: "functional",
  title: "Full-text search",
  description: "Search across the whole report from a direct address: time until every document has been searched, time to answer a new query once loaded, whether coverage is stated, and whether a result leads to the matching section.",
  run: async (env) => {
    const s = await env.session();
    const t0 = Date.now();
    await s.open(reportHash(ORDINARY, "&view=search&q=RH-07"));
    await s.page.locator("[data-tx-search-coverage=complete]").waitFor({ timeout: 30000 });
    const coldMs = Date.now() - t0;
    const hits = await s.page.locator(".tx-search__hit").count();
    const marks = await s.page.locator(".tx-search__hit mark").count();
    const t1 = Date.now();
    await s.page.getByRole("searchbox").fill("capillary");
    await s.page.getByRole("searchbox").press("Enter");
    await s.page.locator(".tx-search__hit mark", { hasText: /capillary/i }).first().waitFor({ timeout: 10000 });
    const queryMs = Date.now() - t1;
    await s.page.locator(".tx-search__link").first().click();
    await s.page.waitForFunction(() => /view=doc/.test(location.hash), null, { timeout: 10000 });
    const landed = await s.page.evaluate(() => /capillary/i.test(document.querySelector("main").textContent));
    const stored = await s.page.evaluate(() => ({ local: localStorage.length, session: sessionStorage.length }));
    await s.close();
    return {
      metrics: { allDocumentsSearchedMs: coldMs, queryMs, hits, highlighted: marks, landedOnMatchingDocument: landed, localStorageKeys: stored.local, sessionStorageKeys: stored.session },
      findings: [
        ...(hits > 0 && marks > 0 ? [] : [fail("A term that occurs in the corpus returned no highlighted result")]),
        ...(landed ? [] : [fail("A search result did not lead to a document containing the term")]),
        ...(stored.local + stored.session === 0 ? [] : [fail("Search left data in browser storage")]),
        ...budget("Search of a nine-document report from a cold start", coldMs, " ms", 5000, 12000),
        ...budget("Answering a new query once loaded", queryMs, " ms", 400, 1500),
      ],
    };
  },
};

const completePrint = {
  id: "complete-print",
  category: "print",
  title: "Print of a complete report",
  description: "The complete nine-document report printed to PDF by Chromium and read back with pdftotext: every document present once and in order, cover, contents, source register and page numbering present, nothing within 0.25 in of the page edge.",
  run: async (env) => {
    const s = await env.session({ viewport: { width: 816, height: 1056 } });
    await s.open(reportHash(ORDINARY, "&view=print&print=all"));
    await s.page.locator(".tx-print-ready").waitFor({ timeout: 30000 });
    await s.page.waitForFunction(() => [...document.querySelectorAll("ef-print-document img")].every((i) => i.complete && i.naturalWidth > 0), null, { timeout: 30000 });
    await s.page.emulateMedia({ media: "print" });
    const t0 = Date.now();
    const pdf = await s.page.pdf({ preferCSSPageSize: true, printBackground: true });
    const pdfMs = Date.now() - t0;
    await s.close();
    mkdirSync(options.out, { recursive: true });
    const file = join(options.out, "complete-report.pdf");
    writeFileSync(file, pdf);
    const pages = execFileSync("pdftotext", ["-layout", file, "-"], { encoding: "utf8", maxBuffer: 1 << 28 }).split("\f").slice(0, -1);
    const text = pages.join("\n").replace(/\s+/g, " ");
    const markers = ["Eighty readings were taken across six bays", "stepped crack follows the bed joints", "Corrosion staining at both bearings", "Capillary rise is limited by evaporation", "Intermittent wheeze after exposure", "The gateway exposes readings over HTTP", "Fictional Holdings v. Imaginary Builders", "Translator's note", "tab-indented child"];
    const at = markers.map((m) => text.indexOf(m));
    const missing = markers.filter((_, i) => at[i] < 0);
    const ordered = at.every((v, i) => i === 0 || v > at[i - 1]);
    const required = ["Damp Investigation, Lot 14", "Contents", "Source register", `Page ${pages.length} of ${pages.length}`].filter((t) => !text.includes(t));
    const blank = pages.filter((p) => p.replace(/Page \d+ of \d+/g, "").trim() === "").length;
    return {
      metrics: { documents: markers.length, pdfPages: pages.length, pdfKiB: kib(pdf.length), pdfMs, documentsMissing: missing.length, inOrder: ordered, blankPages: blank },
      findings: [
        ...(missing.length ? [fail("Documents missing from the printed report", missing)] : []),
        ...(ordered ? [] : [fail("Documents are not in the configured order in the printed report")]),
        ...(required.length ? [fail("Expected print furniture is missing", required)] : []),
        ...(blank ? [fail(`${blank} blank page(s) in the printed report`)] : []),
        ...budget("PDF generation for the complete report", pdfMs, " ms", 6000, 15000),
      ],
    };
  },
};

const deployment = {
  id: "deployment",
  category: "deployment",
  title: "Live public deployment",
  description: `Whether the public shell is actually being served at ${LIVE_SITE}. This check reads the live address; it does not deploy anything. If the address cannot be reached from where the evaluation runs, the result is recorded as not verified rather than as a pass.`,
  run: async () => {
    const probe = await fetch(LIVE_SITE, { redirect: "follow", signal: AbortSignal.timeout(15000) })
      .then(async (r) => ({ status: r.status, shell: r.ok && /tx-startup|textus/i.test(await r.text()) }))
      .catch((error) => ({ status: 0, error: String(error.cause?.code ?? error.message ?? error) }));
    return {
      metrics: { url: LIVE_SITE, httpStatus: probe.status || "unreachable", servesTextusShell: probe.shell === true, ...(probe.error ? { error: probe.error } : {}) },
      findings:
        probe.shell === true ? []
        : probe.status === 404 ? [blocked("The public shell is not deployed: the Pages address returns 404. The owner must enable GitHub Pages (Settings > Pages > Source: GitHub Actions) and re-run the deploy workflow (B-004).")]
        : probe.status === 0 ? [blocked(`The live address could not be reached from here (${probe.error}); deployment is not verified.`)]
        : [blocked(`The live address answered ${probe.status} without the Textus shell; deployment is not verified.`)],
    };
  },
};

const CHECKS = [startup, payload, network, accessibility, layout, navigation, scale, search, integrity, fidelity, hygiene, print, completePrint, keyboard, brand, deployment];

// ---------------------------------------------------------------------------
// Run

const runCheck = async (env, check) => {
  const t0 = Date.now();
  try {
    const { metrics, findings } = await check.run(env);
    return { id: check.id, category: check.category, title: check.title, description: check.description, metrics, findings, ms: Date.now() - t0 };
  } catch (error) {
    return { id: check.id, category: check.category, title: check.title, description: check.description, metrics: {}, findings: [fail(`The check could not run: ${String(error).split("\n")[0]}`)], ms: Date.now() - t0 };
  }
};

const selected = CHECKS.filter((c) => options.only.length === 0 || options.only.includes(c.id));
const env = await startEnvironment();
const results = [];
for (const check of selected) {
  process.stdout.write(`${check.title}… `);
  const result = await runCheck(env, check);
  results.push(result);
  console.log(`${scoreOf(result.findings)} (${result.ms} ms)`);
}
await env.stop();

const summary = summarize(results, REGISTER, selected.length === CHECKS.length);
const meta = { at: new Date().toISOString(), site: options.site, browser: env.browserVersion };
mkdirSync(options.out, { recursive: true });
writeFileSync(join(options.out, "report.json"), JSON.stringify({ meta, ...summary }, null, 2));
writeFileSync(join(options.out, "report.md"), renderMarkdown(summary, meta));
console.log(`\nReadiness: ${summary.readiness.verdict} — ${summary.readiness.p0Met}/${summary.readiness.p0Total} P0 requirements met (unmet: ${summary.readiness.unmet.join(", ") || "none"}; blocked: ${summary.readiness.blocked.join(", ") || "none"}).`);
summary.categories.forEach((c) => console.log(`  ${c.title.padEnd(24)} ${String(c.score).padStart(3)}  ${c.status}`));
console.log(`Measured quality of what is built: ${summary.measured}/100 — ${summary.counts.fail} fail, ${summary.counts.warn} warn, ${summary.counts.blocked} blocked. Report: ${join(options.out, "report.md")}`);
summary.results.flatMap((r) => r.findings.filter((f) => f.severity !== "info").map((f) => `  [${f.severity}] ${r.id}: ${f.message}`)).forEach((line) => console.log(line));
process.exit(options.strict && summary.counts.fail > 0 ? 1 : 0);
