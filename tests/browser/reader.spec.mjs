// End-to-end reader scenarios in Chromium: the real .NET WebAssembly engine,
// Limen kernel, Forma and Folio, against a deterministic GitHub double.
import AxeBuilder from "@axe-core/playwright";
import { mkdirSync } from "node:fs";
import { test, expect, reportHash, loaded, HARBOR, FIXTURE_ROOT, CONFIG, iPhone } from "./support/fixtures.mjs";
import { GitHubDouble, filesFrom } from "./support/github-double.mjs";

const SHOTS = "docs/evidence/screenshots";
mkdirSync(SHOTS, { recursive: true });

const DOCUMENTS = [
  ["summary", "Executive Summary"],
  ["a-background", "Background"],
  ["chronology", "Chronology"],
  ["findings", "Findings"],
  ["supporting-evidence", "Supporting Evidence"],
  ["10-conclusions", "Conclusions"],
];

test("startup is never blank before WebAssembly is ready", async ({ page, site, github, browserName }) => {
  void github;
  // Hold the engine back so the pre-WASM state can be observed.
  let release;
  const gate = new Promise((resolve) => { release = resolve; });
  await page.route("**/_framework/dotnet.js", async (route) => { await gate; await route.continue(); });
  // "commit", not "load": WebKit holds the load event for the withheld module.
  await page.goto(site + reportHash(), { waitUntil: "commit" });
  const startup = page.locator("#tx-startup");
  await expect(startup).toBeVisible();
  await expect(startup).toContainText("Opening the report reader");
  // WebKit cannot take a screenshot while the withheld module is pending.
  if (browserName === "chromium") await page.screenshot({ path: `${SHOTS}/00-startup.png` });
  release();
  await expect(page.locator(".tx-app")).toBeVisible();
  await expect(startup).toHaveCount(0);
});

test("S01 every document opens from the contents", async ({ page, open }) => {
  await open(reportHash());
  await loaded(page);
  await page.screenshot({ path: `${SHOTS}/01-cover-helixnote.png`, fullPage: true });
  for (const [id, title] of DOCUMENTS) {
    await page.locator(".tx-nav__list a", { hasText: title }).click();
    await expect(page).toHaveURL(new RegExp(`view=doc&doc=${id}`));
    await expect(page.locator("main h1").first()).toHaveText(title === "Executive Summary" ? /Summary/ : new RegExp(title.split(" ")[0]));
    await expect(page.locator(".tx-nav__list a[aria-current=page]")).toContainText(title);
  }
  await page.locator(".tx-nav__list a", { hasText: "Findings" }).click();
  await page.screenshot({ path: `${SHOTS}/02-document-findings.png`, fullPage: true });
});

test("S02 the combined view is continuous, ordered and complete", async ({ page, open }) => {
  await open(reportHash(CONFIG, "&view=combined"));
  await loaded(page);
  const sections = page.locator(".tx-combined-section");
  await expect(sections).toHaveCount(6);
  const ids = await sections.evaluateAll((els) => els.map((e) => e.getAttribute("data-tx-occurrence")));
  expect(ids).toEqual(DOCUMENTS.map(([id]) => id));
  // Every id in the combined document is unique.
  const duplicates = await page.evaluate(() => {
    const all = [...document.querySelectorAll("[id]")].map((e) => e.id);
    return all.filter((id, i) => all.indexOf(id) !== i);
  });
  expect(duplicates).toEqual([]);
  await page.screenshot({ path: `${SHOTS}/03-combined.png` });
});

test("S05 a source change appears on refresh with no redeploy", async ({ page, open, github }) => {
  await open(reportHash(CONFIG, "&view=doc&doc=summary"));
  await expect(page.locator("main h1").first()).toBeVisible();
  const before = await page.locator(".tx-footer a").first().textContent();
  github.change({ [`${FIXTURE_ROOT}/summary.md`]: `# Summary\n\nRevised at runtime: the stain has been re-examined.\n` });
  await page.getByRole("button", { name: "Get latest" }).click();
  await expect(page.locator("main")).toContainText("Revised at runtime");
  await expect(page.locator(".tx-notice")).toContainText("Updated to revision");
  expect(await page.locator(".tx-footer a").first().textContent()).not.toEqual(before);
});

test("S03/S04 reorder and exclude through configuration only", async ({ page, open, github }) => {
  await open(reportHash());
  await loaded(page);
  const original = github.commits.get(github.head)[CONFIG].toString();
  const changed = original
    .replace("  - path: summary.md\n    title: Executive Summary\n", "")
    .replace("  - path: 10-conclusions.md", "  - path: summary.md\n    title: Executive Summary\n  - path: 10-conclusions.md")
    .replace("  - path: findings.md\n    title: Findings\n", "  - path: findings.md\n    title: Findings\n    include: false\n");
  github.change({ [CONFIG]: changed });
  await page.getByRole("button", { name: "Get latest" }).click();
  await expect(page.locator(".tx-nav__list li")).toHaveCount(5);
  await expect(page.locator(".tx-nav__list a").first()).toContainText("Background");
  await expect(page.locator(".tx-nav__list")).not.toContainText("Findings");
});

test("S06 direct URLs, reload and browser history", async ({ page, open }) => {
  await open(reportHash(CONFIG, "&view=doc&doc=chronology&at=april-2026"));
  await expect(page.locator("#chronology--april-2026")).toBeInViewport();
  await page.reload();
  await expect(page.locator("main h1").first()).toHaveText("Chronology");
  await page.locator(".tx-pager__next").click();
  await expect(page.locator("main h1").first()).toHaveText("Findings");
  await page.goBack();
  await expect(page.locator("main h1").first()).toHaveText("Chronology");
  await page.goForward();
  await expect(page.locator("main h1").first()).toHaveText("Findings");
});

test("the contents rail is a really open disclosure on wide screens and a collapsed one on a phone", async ({ page, open }) => {
  await open(reportHash());
  await loaded(page);
  const contents = page.locator("details[data-tx-disclosure=contents]");
  // Wide: open in fact, not merely painted, so every engine and assistive technology sees the links.
  await expect(contents).toHaveJSProperty("open", true);
  await expect(page.locator(".tx-nav__summary")).toBeHidden();
  await expect(page.getByRole("navigation", { name: "Report contents" }).getByRole("link", { name: /Executive Summary/ })).toBeVisible();
  // Narrow: the rail becomes a collapsed disclosure again, which the reader opens.
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(page.locator(".tx-nav__summary")).toBeVisible();
  await expect(contents).toHaveJSProperty("open", false);
  await page.locator(".tx-nav__summary").click();
  await expect(contents).toHaveJSProperty("open", true);
  await expect(page.locator(".tx-nav__list a", { hasText: "Findings" })).toBeVisible();
  // What the reader opened stays open when the layout changes back and forth.
  await page.setViewportSize({ width: 1280, height: 900 });
  await expect(contents).toHaveJSProperty("open", true);
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(contents).toHaveJSProperty("open", true);
});

test("S07 rapid navigation settles on the last choice", async ({ page, open, github }) => {
  github.delayMs = 150;
  await open(reportHash());
  for (const [, title] of DOCUMENTS) await page.locator(".tx-nav__list a", { hasText: title }).click({ noWaitAfter: true });
  await page.locator(".tx-nav__list a", { hasText: "Chronology" }).click();
  await expect(page).toHaveURL(/doc=chronology/);
  await expect(page.locator("main h1").first()).toHaveText("Chronology");
});

test("S08 print one document through Folio, chrome excluded", async ({ page, open }) => {
  await page.addInitScript(() => { window.__printed = 0; window.print = () => { window.__printed += 1; }; });
  await open(reportHash(CONFIG, "&view=print&print=doc&doc=chronology"));
  await expect(page.locator(".tx-print-ready")).toContainText("Ready to print: 1 document");
  await page.getByRole("button", { name: "Print or save as PDF" }).click();
  await expect.poll(() => page.evaluate(() => window.__printed)).toBe(1);
  await page.emulateMedia({ media: "print" });
  await expect(page.locator(".tx-print-toolbar")).toBeHidden();
  await expect(page.locator("ef-print-section")).toHaveCount(2); // document + source register
  // Writing a PDF is a Chromium capability; the print view itself is checked in every engine.
  if (page.context().browser().browserType().name() === "chromium") await page.pdf({ path: "test-results/print-chronology.pdf", format: "Letter" });
});

test("S09 printing the complete report is gated on missing content", async ({ page, open }) => {
  await page.addInitScript(() => { window.__printed = 0; window.print = () => { window.__printed += 1; }; });
  await open(reportHash(CONFIG, "&view=print"));
  const print = page.getByRole("button", { name: "Print or save as PDF" });
  await expect(page.locator(".forma-alert")).toContainText("Formal print is blocked");
  await expect(print).toBeDisabled();
  await page.emulateMedia({ media: "print" });
  await expect(page.locator(".tx-print-blocked-note")).toBeVisible();
  await expect(page.locator("ef-print-document")).toBeHidden();
  await page.emulateMedia({ media: "screen" });
  await page.screenshot({ path: `${SHOTS}/05-print-blocked.png` });
  await page.getByRole("button", { name: "Print anyway, labelled incomplete" }).click();
  await expect(print).toBeEnabled();
  await print.click();
  await expect.poll(() => page.evaluate(() => window.__printed)).toBe(1);
  await page.emulateMedia({ media: "print" });
  await expect(page.locator(".tx-print-cover .tx-print-incomplete")).toContainText("INCOMPLETE OUTPUT");
  // Writing a PDF is a Chromium capability; the print view itself is checked in every engine.
  if (page.context().browser().browserType().name() === "chromium") await page.pdf({ path: "test-results/print-all-incomplete.pdf", format: "Letter" });
});

test("S10/S11 a second brand changes Forma and Folio together", async ({ page, open }) => {
  const read = () => page.evaluate(() => {
    const app = getComputedStyle(document.querySelector(".tx-app"));
    const heading = getComputedStyle(document.querySelector("main h1"));
    return {
      background: app.backgroundColor,
      headingFont: heading.fontFamily,
      folioAccent: app.getPropertyValue("--ef-print-accent").trim(),
      folioFont: app.getPropertyValue("--ef-print-font-family").trim(),
      brand: document.querySelector(".tx-app").getAttribute("data-forma-brand"),
    };
  });
  await open(reportHash());
  await loaded(page);
  const helix = await read();
  await open(reportHash(HARBOR));
  await loaded(page);
  const harbor = await read();
  await page.screenshot({ path: `${SHOTS}/04-cover-harbor.png`, fullPage: true });
  expect(helix.brand).toBe("echelon");
  expect(harbor.brand).toBe("example-harbor");
  expect(harbor.background).not.toBe(helix.background);
  expect(harbor.headingFont).not.toBe(helix.headingFont);
  expect(harbor.folioAccent).not.toBe(helix.folioAccent);
  expect(harbor.folioFont).not.toBe(helix.folioFont);
});

test("S13 keyboard: skip link, contents and focus on navigation", async ({ page, open }) => {
  await open(reportHash(CONFIG, "&view=doc&doc=findings"));
  await expect(page.locator("main h1").first()).toHaveText("Findings");
  // Navigation moves focus to the new content; start from the top instead.
  await page.evaluate(() => document.activeElement?.blur());
  await page.keyboard.press("Tab");
  await expect(page.locator(".forma-skip-link")).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page.locator("#tx-main")).toBeFocused();
  await page.locator(".tx-pager__next").focus();
  await page.keyboard.press("Enter");
  await expect(page.locator("main h1").first()).toHaveText("Supporting Evidence");
});

test("S16 incomplete retrieval is shown, never presented as complete", async ({ page, open, github }) => {
  github.failures.set(`${FIXTURE_ROOT}/chronology.md`, 500);
  await open(reportHash(CONFIG, "&view=combined"));
  await expect(page.locator(".tx-coverage").first()).toContainText("5 of 6 documents loaded");
  await expect(page.locator("#doc-chronology")).toContainText("could not be loaded");
  await expect(page.locator(".tx-nav__list li[data-tx-state=failed]")).toHaveCount(1);
});

test("S17 malicious Markdown stays inert", async ({ page, open }) => {
  const dialogs = [];
  page.on("dialog", (d) => { dialogs.push(d.message()); void d.dismiss(); });
  await open(reportHash(CONFIG, "&view=doc&doc=findings"));
  await expect(page.locator("main")).toContainText("Source formatting check");
  expect(await page.locator(".tx-app script, .tx-app [onclick], .tx-app a[href^='javascript:']").count()).toBe(0);
  await page.locator("main").getByText("do not follow").click({ force: true }).catch(() => {});
  expect(dialogs).toEqual([]);
});

test("rate limiting is explained", async ({ page, open, github }) => {
  github.rateLimited = true;
  await open(reportHash());
  await expect(page.locator(".tx-app")).toContainText(/rate limit/i);
});

test("accessibility: no serious axe violations on cover and document", async ({ page, open }) => {
  for (const hash of [reportHash(), reportHash(CONFIG, "&view=doc&doc=findings"), reportHash(CONFIG, "&view=print&print=doc&doc=summary")]) {
    await open(hash);
    await expect(page.locator(".forma-spinner")).toHaveCount(0);
    const results = await new AxeBuilder({ page }).include(".tx-app").withTags(["wcag2a", "wcag2aa"]).analyze();
    const serious = results.violations.filter((v) => v.impact === "serious" || v.impact === "critical");
    expect(serious.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).slice(0, 3).join(", ")}`)).toEqual([]);
  }
});

const deviceTest = (name, device, shot) =>
  test(`S12 ${name}: readable with no horizontal scrolling`, async ({ browser, site }) => {
    const context = await browser.newContext(typeof device === "function" ? device(browser) : device);
    const github = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: filesFrom(FIXTURE_ROOT, FIXTURE_ROOT) });
    await github.install(context);
    const page = await context.newPage();
    for (const hash of [reportHash(), reportHash(CONFIG, "&view=doc&doc=chronology"), reportHash(CONFIG, "&view=doc&doc=supporting-evidence"), reportHash(CONFIG, "&view=print")]) {
      await page.goto(site + hash);
      await expect(page.locator(".tx-app")).toBeVisible();
      await expect(page.locator(".forma-spinner")).toHaveCount(0);
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(overflow, hash).toBeLessThanOrEqual(0);
    }
    await page.goto(site + reportHash(CONFIG, "&view=doc&doc=findings"));
    await expect(page.locator("main h1").first()).toHaveText("Findings");
    await page.screenshot({ path: `${SHOTS}/${shot}`, fullPage: false });
    await context.close();
  });

deviceTest("iPhone", iPhone, "06-iphone-findings.png");
deviceTest("320px", { viewport: { width: 320, height: 640 } }, "07-320-findings.png");
deviceTest("tablet", { viewport: { width: 820, height: 1180 } }, "08-tablet-findings.png");

test("repository selection works without a terminal (phone)", async ({ browser, site }) => {
  const context = await browser.newContext(iPhone(browser));
  const github = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: filesFrom(FIXTURE_ROOT, FIXTURE_ROOT) });
  await github.install(context);
  const page = await context.newPage();
  await page.goto(site + "#/");
  await page.getByLabel("Repository or directory address").fill(`https://github.com/kemiller2002/textus/tree/main/${FIXTURE_ROOT}`);
  await page.getByRole("button", { name: "Choose documents" }).first().click();
  await page.getByLabel("chronology.md").check();
  await page.getByLabel("summary.md", { exact: true }).check();
  await page.getByLabel("Report title").fill("Two documents");
  await page.getByRole("button", { name: "Open report" }).first().click();
  await expect(page.locator(".tx-cover h1")).toHaveText("Two documents");
  await expect(page.locator(".tx-cover__contents li")).toHaveCount(2);
  await expect(page.locator(".tx-cover__contents li").first()).toContainText("Chronology");
  await page.screenshot({ path: `${SHOTS}/09-iphone-selection-report.png` });
  await context.close();
});

test("the report header leads back to the opening page", async ({ page, open }) => {
  await open(reportHash(CONFIG, "&view=doc&doc=findings"));
  await expect(page.locator("main h1").first()).toHaveText("Findings");
  await page.locator(".forma-site-header [data-tx-home]").click();
  await expect(page).toHaveURL(/#\/$/);
  await expect(page.getByLabel("GitHub personal access token")).toBeVisible();
  // And a report opens again from there.
  await page.goBack();
  await expect(page.locator("main h1").first()).toHaveText("Findings");
});
