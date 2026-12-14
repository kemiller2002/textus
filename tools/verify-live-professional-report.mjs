#!/usr/bin/env node
// The professional-report theme against real GitHub on the deployed site
// (TXT-122, TXT-124). No provider double. Run by hand; reads only.
//
//   node tools/verify-live-professional-report.mjs [--site https://textus.echelonfoundry.com/]
import { chromium, devices } from "playwright";
import { mkdir, writeFile } from "node:fs/promises";

const argument = (name, fallback) => {
  const index = process.argv.indexOf(name);
  return index > 0 ? process.argv[index + 1] : fallback;
};
const SITE = argument("--site", "https://textus.echelonfoundry.com/");
const OUT = "docs/evidence/live";
const proxy = process.env.HTTPS_PROXY ?? process.env.https_proxy;
const ADDRESS = `${SITE}#/report?gh=kemiller2002/textus&ref=main&dir=${encodeURIComponent("examples/ordinary-markdown-synthetic")}&brand=${encodeURIComponent("helix-note@professional-report")}&view=combined`;
const check = (name, pass, detail) => ({ name, pass: Boolean(pass), detail: String(detail) });

const measure = async (browser, options) => {
  const context = await browser.newContext(options);
  const page = await context.newPage();
  const hosts = new Set();
  page.on("request", (request) => hosts.add(new URL(request.url()).host));
  await page.goto(ADDRESS);
  await page.locator(".tx-app[data-tx-theme-key]").waitFor({ timeout: 90000 });
  await page.locator(".tx-article h2").first().waitFor({ timeout: 90000 });
  const seen = await page.evaluate(() => {
    const article = getComputedStyle(document.querySelector(".tx-article"));
    const root = getComputedStyle(document.querySelector(".tx-app"));
    return {
      theme: document.querySelector(".tx-app").getAttribute("data-tx-theme-key"),
      fontSize: article.fontSize,
      leading: Number.parseFloat(article.lineHeight) / Number.parseFloat(article.fontSize),
      measure: root.getPropertyValue("--forma-type-measure-prose").trim(),
      headingFont: getComputedStyle(document.querySelector(".tx-article h2")).fontFamily,
      header: document.querySelector(".forma-site-header").getBoundingClientRect().height,
      overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
    };
  });
  await context.close();
  return { ...seen, hosts: [...hosts].sort() };
};

const browser = await chromium.launch(proxy ? { proxy: { server: proxy } } : {});
const desktop = await measure(browser, { viewport: { width: 1280, height: 900 } });
const phone = await measure(browser, devices["iPhone 13"]);
await browser.close();

const checks = [
  check("theme applied", (desktop.theme ?? "").includes("professional-report"), desktop.theme),
  check("body 17px", desktop.fontSize === "17px", desktop.fontSize),
  check("leading 1.65", Math.abs(desktop.leading - 1.65) < 0.005, desktop.leading),
  check("serif headings", /Georgia|serif/i.test(desktop.headingFont), desktop.headingFont),
  check("read from real GitHub", desktop.hosts.some((host) => /github/.test(host)), desktop.hosts.join(", ")),
  check("phone header one row", phone.header <= 80, phone.header),
  check("no sideways scroll on phone", phone.overflow <= 0, phone.overflow),
];
const failed = checks.filter((item) => !item.pass);
await mkdir(OUT, { recursive: true });
await writeFile(`${OUT}/professional-report.json`, JSON.stringify({ when: new Date().toISOString(), site: SITE, desktop, phone, checks }, null, 2) + "\n");
checks.forEach((item) => console.log(`${item.pass ? "ok  " : "FAIL"} ${item.name}: ${item.detail}`));
process.exit(failed.length === 0 ? 0 : 1);
