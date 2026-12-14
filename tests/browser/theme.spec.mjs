// Runtime theme sources (TXT-103, TXT-108 to TXT-113).
//
// A theme is a file of CSS custom-property definitions in an approved theme
// source, retrieved at run time. These tests use one unchanged report and
// two synthetic themes that differ in typography, spacing, reading width,
// colour, borders and print geometry, and check what the browser actually
// computes and what the printed PDF actually measures, not the token text.
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { test, expect, ORDINARY_ROOT } from "./support/fixtures.mjs";
import { readPdf } from "./support/pdf.mjs";

const OUT = "test-results/theme";
const EVIDENCE = "docs/evidence/theme";
const SHOTS = "docs/evidence/screenshots";
mkdirSync(OUT, { recursive: true });
mkdirSync(EVIDENCE, { recursive: true });

const report = (theme, extra = "") =>
  `#/report?gh=kemiller2002/textus&ref=main&dir=${encodeURIComponent(ORDINARY_ROOT)}&brand=${encodeURIComponent(theme ? `example-harbor@${theme}` : "example-harbor")}${extra}`;

const themed = (page, key) => expect(page.locator(".tx-app")).toHaveAttribute("data-tx-theme-key", key);

/** What the browser computed, in pixels and colours, for the parts a theme may change. */
const computed = (page) =>
  page.evaluate(() => {
    const style = (selector) => { const element = document.querySelector(selector); return element ? getComputedStyle(element) : null; };
    const app = style(".tx-app");
    const heading = style("main h1");
    const paragraph = style("main p");
    return {
      measureToken: app.getPropertyValue("--forma-layout-measure").trim(),
      readingWidth: style(".tx-cover__description")?.maxInlineSize ?? null,
      headingColour: heading?.color ?? null,
      headingFont: heading?.fontFamily ?? null,
      bodyFontSize: paragraph?.fontSize ?? null,
      rootFontSize: getComputedStyle(document.body).fontSize,
      surface: app.backgroundColor,
      pageSurface: getComputedStyle(document.body).backgroundColor,
      accent: style(".tx-cover__kicker")?.color ?? null,
      inlineStyles: document.querySelectorAll("[style]").length,
      styleElements: document.querySelectorAll("style").length,
    };
  });

const printPdf = async (page, open, theme, name) => {
  await page.addInitScript(() => { window.__printed = 0; window.print = () => { window.__printed += 1; }; });
  await open(report(theme, "&view=print&print=all"));
  if (theme) await themed(page, theme);
  await expect(page.locator(".tx-print-ready")).toContainText("Ready to print: 9 document");
  await page.getByRole("button", { name: "Print or save as PDF" }).click();
  await expect.poll(() => page.evaluate(() => window.__printed)).toBe(1);
  await page.emulateMedia({ media: "print" });
  const file = join(OUT, `${name}.pdf`);
  await page.pdf({ path: file, preferCSSPageSize: true, printBackground: true });
  const pdf = readPdf(file);
  const left = Math.min(...pdf.words.map((word) => word.x0));
  return { pageCount: pdf.pageCount, width: Math.round(pdf.width), height: Math.round(pdf.height), leftEdge: Math.round(left), text: pdf.text };
};

test.skip(({ browserName }) => browserName !== "chromium", "theme tests read printed PDFs, which only Chromium can produce in a test");

test("two themes, one unchanged report: computed styles differ on screen", async ({ page, open, github }) => {
  await open(report("clinic-warm"));
  await themed(page, "clinic-warm");
  const warm = await computed(page);
  await page.screenshot({ path: `${SHOTS}/13-theme-clinic-warm.png` });
  const warmText = await page.locator("main").innerText();

  await open(report("ledger-cool"));
  await themed(page, "ledger-cool");
  const cool = await computed(page);
  await page.screenshot({ path: `${SHOTS}/14-theme-ledger-cool.png` });
  const coolText = await page.locator("main").innerText();

  expect(warm.measureToken).toBe("38rem");
  expect(cool.measureToken).toBe("52rem");
  // Real layout, not the token text: the reading width the browser resolved.
  expect(warm.readingWidth).toBe("608px");
  expect(cool.readingWidth).toBe("832px");
  // Colour, typeface and type size as computed on real elements.
  const visual = ["headingColour", "headingFont", "bodyFontSize", "rootFontSize", "surface", "pageSurface", "accent"];
  const differing = visual.filter((property) => warm[property] !== null && warm[property] !== cool[property]);
  expect(differing.length, `computed properties that differ: ${differing.join(", ")}`).toBeGreaterThanOrEqual(4);
  // The content is the same words under both themes.
  expect(warmText).toBe(coolText);
  // Styling arrived as tokens: nothing wrote a style attribute or a style element.
  expect(warm.inlineStyles + warm.styleElements + cool.inlineStyles + cool.styleElements).toBe(0);
  // Only the approved theme source was read for styling.
  expect(github.requests.filter((url) => url.endsWith("variables.css")).every((url) => url.includes("/themes/"))).toBe(true);
  writeFileSync(join(EVIDENCE, "screen.json"), JSON.stringify({ "clinic-warm": warm, "ledger-cool": cool }, null, 2) + "\n");
});

test("two themes, one unchanged report: the printed PDFs differ in page size and margins", async ({ page, open, browser, site, github }) => {
  const warm = await printPdf(page, open, "clinic-warm", "clinic-warm");
  const second = await browser.newContext();
  await github.install(second);
  const other = await second.newPage();
  const openOther = async (hash) => { await other.goto(site + hash); await expect(other.locator(".tx-app")).toBeVisible(); };
  const cool = await printPdf(other, openOther, "ledger-cool", "ledger-cool");
  await second.close();

  // A4 against Letter, in points, read from the PDF itself.
  expect([warm.width, warm.height]).toEqual([595, 842]);
  expect([cool.width, cool.height]).toEqual([612, 792]);
  // A one-inch margin against a half-inch margin: where ink starts on the page.
  expect(warm.leftEdge).toBeGreaterThanOrEqual(70);
  expect(cool.leftEdge).toBeLessThanOrEqual(40);
  // Larger type on a smaller text block takes more pages; the words are the same.
  expect(warm.pageCount).toBeGreaterThan(cool.pageCount);
  for (const phrase of ["Monitoring Report", "Sensor Gateway API", "Evidence Summary"]) {
    expect(warm.text).toContain(phrase);
    expect(cool.text).toContain(phrase);
  }
  const { text: _w, ...warmFacts } = warm;
  const { text: _c, ...coolFacts } = cool;
  writeFileSync(join(EVIDENCE, "print.json"), JSON.stringify({ "clinic-warm": warmFacts, "ledger-cool": coolFacts }, null, 2) + "\n");
});

test("Get latest styling changes the styling without fetching any document", async ({ page, open, github }) => {
  await open(report("clinic-warm", "&view=status"));
  await themed(page, "clinic-warm");
  await expect(page.locator("#tx-styling")).toContainText("The styling is current.");
  expect((await computed(page)).measureToken).toBe("38rem");
  const address = page.url();
  const before = github.requests.length;

  github.change({ "themes/clinic-warm/variables.css": ":root { --forma-layout-measure: 30rem; --forma-color-text-heading: #004400; }\n" });
  await page.getByRole("button", { name: "Get latest styling" }).click();
  await expect(page.locator("#tx-styling")).toContainText("Newer styling was found and applied.");
  expect((await computed(page)).measureToken).toBe("30rem");

  const during = github.requests.slice(before);
  expect(during.length).toBeGreaterThan(0);
  expect(during.filter((url) => /\.(md|markdown)$/.test(url) || url.includes("/git/trees/"))).toEqual([]);
  expect(page.url()).toBe(address);

  await page.getByRole("button", { name: "Get latest styling" }).click();
  await expect(page.locator("#tx-styling")).toContainText("The styling has not changed.");
});

test("an invalid or hostile theme is refused whole and the last valid styling stays", async ({ page, open, github }) => {
  const errors = [];
  page.on("console", (message) => { if (message.type() === "error") errors.push(message.text()); });
  await open(report("clinic-warm", "&view=status"));
  await themed(page, "clinic-warm");

  github.change({ "themes/clinic-warm/variables.css": ":root { --forma-layout-measure: 30rem; }\nbody { display: none }\n@import url(https://example.invalid/evil.css);\n" });
  await page.getByRole("button", { name: "Get latest styling" }).click();
  await expect(page.locator("#tx-styling")).toContainText("was not applied. The last valid styling is still shown.");
  await expect(page.locator("[data-tx-styling-status]")).toHaveAttribute("data-tx-styling-status", "invalid");
  expect((await computed(page)).measureToken).toBe("38rem");
  await expect(page.locator("body")).toBeVisible();

  // Valid definitions around a foreign rule are refused together: there is no partial theme.
  github.change({ "themes/clinic-warm/variables.css": ":root { --forma-layout-measure: 30rem; --forma-color-accent-primary: red; } body { display:none } :root { --forma-space-4: 1rem; }\n" });
  await page.getByRole("button", { name: "Get latest styling" }).click();
  await expect(page.locator("[data-tx-styling-status]")).toHaveAttribute("data-tx-styling-status", "invalid");
  expect((await computed(page)).measureToken).toBe("38rem");
  expect(github.requests.some((url) => url.includes("example.invalid"))).toBe(false);
  expect(errors.filter((text) => /Content Security Policy/i.test(text))).toEqual([]);
});

test("a report without a theme, and a theme that does not exist, use the built-in styling", async ({ page, open }) => {
  await open(report(null, "&view=status"));
  await expect(page.locator("#tx-styling")).toContainText("built-in styling of its brand");
  await expect(page.locator(".tx-app")).not.toHaveAttribute("data-tx-theme-key", /.+/);
  const builtIn = (await computed(page)).measureToken;

  await open(report("no-such-theme", "&view=status"));
  await expect(page.locator("#tx-styling")).toContainText("could not be read");
  expect((await computed(page)).measureToken).toBe(builtIn);

  // Leaving a themed report clears its theme: nothing leaks into the next one.
  await open(report("clinic-warm", "&view=status"));
  await themed(page, "clinic-warm");
  expect((await computed(page)).measureToken).toBe("38rem");
  await open(report(null, "&view=status"));
  await expect(page.locator("#tx-styling")).toContainText("built-in styling of its brand");
  expect((await computed(page)).measureToken).toBe(builtIn);
});

test("the address cannot supply CSS or point styling at another source", async ({ page, open, github }) => {
  await open(report(null, "&view=status") + "&theme=" + encodeURIComponent("https://example.invalid/x.css") + "&style=" + encodeURIComponent("body{display:none}"));
  await expect(page.locator("#tx-styling")).toContainText("built-in styling of its brand");
  await open(`#/report?gh=kemiller2002/textus&ref=main&dir=${encodeURIComponent(ORDINARY_ROOT)}&brand=${encodeURIComponent("example-harbor@../../examples")}&view=status`);
  await expect(page.locator("[data-tx-styling-status]")).toHaveAttribute("data-tx-styling-status", "invalid");
  expect(github.requests.some((url) => url.endsWith("variables.css"))).toBe(false);
  expect(await page.evaluate(() => document.querySelectorAll("[style], style").length)).toBe(0);
  void readFileSync;
});
