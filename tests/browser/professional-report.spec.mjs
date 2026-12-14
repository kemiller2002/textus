// The professional-report runtime theme (TXT-122 to TXT-124), exercised on the
// real build against the complete ordinary-Markdown corpus. The theme file is
// the one in themes/professional-report; nothing about it is stubbed. These
// tests check what the browser laid out and what the PDF measures. Retrieval
// here is from the provider double; live retrieval is recorded separately by
// tools/verify-live-theme.mjs.
import AxeBuilder from "@axe-core/playwright";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { test, expect, ORDINARY_ROOT, iPhone } from "./support/fixtures.mjs";
import { GitHubDouble } from "./support/github-double.mjs";
import { repositoryFiles } from "./support/fixtures.mjs";
import { readPdf } from "./support/pdf.mjs";

const THEME = "professional-report";
const EVIDENCE = "docs/evidence/professional-report";
const OUT = "test-results/professional-report";
mkdirSync(EVIDENCE, { recursive: true });
mkdirSync(OUT, { recursive: true });

const report = (extra = "", brand = `helix-note@${THEME}`) =>
  `#/report?gh=kemiller2002/textus&ref=main&dir=${encodeURIComponent(ORDINARY_ROOT)}&brand=${encodeURIComponent(brand)}&title=${encodeURIComponent("Professional report preview")}${extra}`;

const themed = (page) => expect(page.locator(".tx-app")).toHaveAttribute("data-tx-theme-key", THEME);
const settled = async (page) => {
  await themed(page);
  await expect(page.locator(".forma-spinner")).toHaveCount(0);
};
const overflow = (page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
const evidence = (browserName, name) => join(EVIDENCE, browserName === "chromium" ? name : name.replace(/\.(\w+)$/, `.${browserName}.$1`));

const VIEWS = [
  ["cover", ""],
  ["document", null], // resolved from the cover's own link to "Evidence Summary"
  ["complete", "&view=combined"],
  ["search", "&view=search&q=sensor"],
  ["status", "&view=status"],
  ["print-preview", "&view=print&print=all"],
];

/** The address of each view; the document view is whatever the cover links to. */
const addresses = async (page, site) => {
  await page.goto(site + report(""));
  await settled(page);
  const document = await page.locator(".tx-cover__contents a", { hasText: "Evidence Summary" }).first().getAttribute("href");
  return VIEWS.map(([name, extra]) => [name, extra === null ? document : report(extra)]);
};

test("the professional report theme is applied as written: type, measure, colour", async ({ page, open, browserName }) => {
  await open(report("&view=combined"));
  await settled(page);
  await expect(page.locator(".tx-article > p").first()).toBeVisible();
  const facts = await page.evaluate(() => {
    const style = (selector) => getComputedStyle(document.querySelector(selector));
    const prose = style(".tx-article > p");
    return {
      proseFontSize: prose.fontSize,
      proseLeading: Math.round((parseFloat(prose.lineHeight) / parseFloat(prose.fontSize)) * 100) / 100,
      proseColour: prose.color,
      proseFont: prose.fontFamily,
      headingFont: style("main h1").fontFamily,
      headingColour: style("main h1").color,
      surface: style(".tx-app").backgroundColor,
      articleWidth: Math.round(document.querySelector(".tx-article").getBoundingClientRect().width),
      measureToken: style(".tx-app").getPropertyValue("--forma-layout-measure").trim(),
      inlineStyles: document.querySelectorAll("[style]").length,
    };
  });
  // 17px sans-serif body at 1.65 leading, slate on white, serif headings, 46rem at most.
  expect(facts.proseFontSize).toBe("17px");
  expect(facts.proseLeading).toBe(1.65);
  expect(facts.proseColour).toBe("rgb(36, 51, 59)");
  expect(facts.proseFont).toContain("Helvetica Neue");
  expect(facts.headingFont).toContain("Georgia");
  expect(facts.headingColour).toBe("rgb(23, 44, 54)");
  expect(facts.surface).toBe("rgb(255, 255, 255)");
  expect(facts.measureToken).toBe("46rem");
  expect(facts.articleWidth).toBeLessThanOrEqual(46 * 16);
  expect(facts.inlineStyles).toBe(0);
  writeFileSync(evidence(browserName, "screen.json"), JSON.stringify(facts, null, 2) + "\n");
});

test("every view of the themed report is free of serious accessibility violations, including contrast", async ({ page, open, site }) => {
  for (const [name, hash] of await addresses(page, site)) {
    await open(hash);
    await settled(page);
    const results = await new AxeBuilder({ page }).include(".tx-app").withTags(["wcag2a", "wcag2aa"]).analyze();
    const serious = results.violations.filter((violation) => violation.impact === "serious" || violation.impact === "critical");
    expect(serious.map((violation) => `${name}: ${violation.id}: ${violation.nodes.map((node) => node.target.join(" ")).slice(0, 3).join(", ")}`)).toEqual([]);
  }
});

const SIZES = [
  ["desktop", () => ({ viewport: { width: 1280, height: 900 } })],
  ["tablet", () => ({ viewport: { width: 820, height: 1180 } })],
  ["iphone", (browser) => iPhone(browser)],
  ["320", () => ({ viewport: { width: 320, height: 640 } })],
];

for (const [size, options] of SIZES) {
  test(`${size}: every view fits the screen and the reading starts near the top`, async ({ browser, site, browserName }) => {
    const context = await browser.newContext(options(browser));
    await new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repositoryFiles() }).install(context);
    const page = await context.newPage();
    const narrow = page.viewportSize().width < 768;
    const measured = {};
    for (const [name, hash] of await addresses(page, site)) {
      await page.goto(site + hash);
      await settled(page);
      expect(await overflow(page), `${size} ${name}`).toBeLessThanOrEqual(0);
      const header = page.locator(".forma-site-header");
      // The print preview has its own toolbar and no report header.
      const headerHeight = (await header.count()) === 0 ? 0 : Math.round((await header.boundingBox())?.height ?? 0);
      const headingTop = Math.round((await page.locator("main h1").first().boundingBox())?.y ?? 0);
      measured[name] = { headerHeight, headingTop };
      // The header is one row at every width: identity and navigation, or identity and a Menu toggle.
      expect(headerHeight, `${size} ${name} header height`).toBeLessThanOrEqual(80);
      // Useful initial reading space: the page's heading begins in the top 45% of the screen.
      if (name !== "print-preview") expect(headingTop, `${size} ${name} heading position`).toBeLessThanOrEqual(page.viewportSize().height * 0.45);
      if (browserName === "chromium") await page.screenshot({ path: join(EVIDENCE, `${size}-${name}.png`) });
    }
    // The Menu toggle exists only where the navigation is collapsed.
    await page.goto(site + report(""));
    await settled(page);
    const toggle = page.locator(".forma-site-nav__toggle");
    if (narrow) {
      await expect(toggle).toBeVisible();
      await expect(page.locator(".forma-site-header").getByRole("link", { name: "Complete report" })).toBeHidden();
      await toggle.click();
      await expect(page.locator(".forma-site-header").getByRole("link", { name: "Complete report" })).toBeVisible();
      if (browserName === "chromium") await page.screenshot({ path: join(EVIDENCE, `${size}-menu-open.png`) });
      await page.locator(".forma-site-header").getByRole("link", { name: "Complete report" }).click();
      await expect(page).toHaveURL(/view=combined/);
      // Having taken the reader there, the menu is closed again.
      await expect(page.locator(".forma-site-nav__disclosure")).not.toHaveAttribute("open", /.*/);
      await expect(toggle).toBeVisible();
    } else {
      await expect(page.locator(".forma-site-header").getByRole("link", { name: "Complete report" })).toBeVisible();
    }
    writeFileSync(evidence(browserName, `layout-${size}.json`), JSON.stringify(measured, null, 2) + "\n");
    await context.close();
  });
}

test("the header is keyboard operable and focus is visible", async ({ browser, site }) => {
  const context = await browser.newContext({ viewport: { width: 390, height: 844 } });
  await new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repositoryFiles() }).install(context);
  const page = await context.newPage();
  await page.goto(site + report(""));
  await settled(page);
  const toggle = page.locator(".forma-site-nav__toggle");
  await toggle.focus();
  const ring = await toggle.evaluate((element) => { const style = getComputedStyle(element); return `${style.outlineStyle} ${style.outlineWidth} ${style.boxShadow}`; });
  expect(ring).not.toBe("none 0px none");
  await page.keyboard.press("Enter");
  await expect(page.locator(".forma-site-nav__disclosure")).toHaveAttribute("open", "");
  await page.keyboard.press("Tab");
  await expect(page.locator(".forma-site-header").getByRole("link", { name: "Overview" })).toBeFocused();
  await context.close();
});

test("text can be enlarged to 200% without losing content or scrolling sideways", async ({ browser, site }) => {
  // 200% zoom of a 1280px window is a 640px layout viewport at twice the pixel density.
  const context = await browser.newContext({ viewport: { width: 640, height: 450 }, deviceScaleFactor: 2 });
  await new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repositoryFiles() }).install(context);
  const page = await context.newPage();
  for (const [name, hash] of await addresses(page, site)) {
    await page.goto(site + hash);
    await settled(page);
    expect(await overflow(page), `zoomed ${name}`).toBeLessThanOrEqual(0);
  }
  await context.close();
});

test("wide tables scroll inside their own region and short identifiers do not break", async ({ browser, site }) => {
  const context = await browser.newContext({ viewport: { width: 320, height: 640 } });
  await new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repositoryFiles() }).install(context);
  const page = await context.newPage();
  await page.goto(site + report("&view=combined"));
  await settled(page);
  await expect(page.locator(".tx-article table").first()).toBeAttached();
  const tables = await page.evaluate(() =>
    [...document.querySelectorAll(".tx-article .forma-table-region")].map((region) => ({
      contained: region.getBoundingClientRect().right <= document.documentElement.clientWidth + 1,
      scrolls: region.scrollWidth > region.clientWidth,
      overflowX: getComputedStyle(region).overflowX,
    })));
  expect(tables.length).toBeGreaterThan(0);
  expect(tables.every((table) => table.contained)).toBe(true);
  expect(tables.filter((table) => table.scrolls).every((table) => table.overflowX === "auto")).toBe(true);
  expect(await overflow(page)).toBeLessThanOrEqual(0);
  await context.close();
});

test("Get latest styling under the professional theme reads no document, and other brands are untouched", async ({ page, open, github }) => {
  await open(report("&view=status"));
  await settled(page);
  await expect(page.locator("#tx-styling")).toContainText("The styling is current.");
  const before = github.requests.length;
  github.change({ [`themes/${THEME}/variables.css`]: ":root { --forma-type-size-body: 1.125rem; }\n" });
  await page.getByRole("button", { name: "Get latest styling" }).click();
  await expect(page.locator("#tx-styling")).toContainText("Newer styling was found and applied.");
  const during = github.requests.slice(before);
  expect(during.length).toBeGreaterThan(0);
  expect(during.filter((url) => /\.(md|markdown)$/.test(url) || url.includes("/git/trees/"))).toEqual([]);
  await open(report("&view=combined"));
  await expect(page.locator(".tx-article > p").first()).toHaveCSS("font-size", "18px");

  // The same report under its brand alone carries no theme at all.
  await open(report("&view=combined", "helix-note"));
  await expect(page.locator(".tx-app")).not.toHaveAttribute("data-tx-theme-key", THEME);
  await expect(page.locator(".tx-article > p").first()).not.toHaveCSS("font-size", "18px");
});

test("the complete themed report prints on Letter with 0.75in margins and loses no document", async ({ page, open, browserName }) => {
  test.skip(browserName !== "chromium", "only Chromium can produce a PDF in a test");
  await page.addInitScript(() => { window.__printed = 0; window.print = () => { window.__printed += 1; }; });
  await open(report("&view=print&print=all"));
  await settled(page);
  await expect(page.locator(".tx-print-ready")).toContainText("Ready to print: 9 document");
  await page.getByRole("button", { name: "Print or save as PDF" }).click();
  await expect.poll(() => page.evaluate(() => window.__printed)).toBe(1);
  await page.emulateMedia({ media: "print" });
  const file = join(OUT, "professional-report.pdf");
  await page.pdf({ path: file, preferCSSPageSize: true, printBackground: true });
  const pdf = readPdf(file);
  const heights = pdf.words.map((word) => word.y1 - word.y0).sort((a, b) => a - b);
  const facts = {
    pageCount: pdf.pageCount,
    width: Math.round(pdf.width),
    height: Math.round(pdf.height),
    leftEdge: Math.round(Math.min(...pdf.words.map((word) => word.x0))),
    rightEdge: Math.round(Math.max(...pdf.words.map((word) => word.x1))),
    bodyWordHeight: Math.round(heights[Math.floor(heights.length / 2)] * 10) / 10,
  };
  // US Letter in points; 0.75in is 54pt.
  expect([facts.width, facts.height]).toEqual([612, 792]);
  expect(Math.abs(facts.leftEdge - 54)).toBeLessThanOrEqual(2);
  expect(facts.rightEdge).toBeLessThanOrEqual(612 - 54 + 2);
  expect(facts.pageCount).toBeGreaterThan(9);
  for (const phrase of ["Professional report preview", "Evidence Summary", "Monitoring Report", "Visit Summary", "Sensor Gateway API", "Überlieferung"]) expect(pdf.text).toContain(phrase);
  writeFileSync(join(EVIDENCE, "print.json"), JSON.stringify(facts, null, 2) + "\n");
});
