// Full-text search end to end (TXT-019): the real WebAssembly engine, a
// keyboard, a phone, and a source that changes or partly fails.
import { devices } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { test, expect, reportHash, loaded, CONFIG, FIXTURE_ROOT, ORDINARY, repositoryFiles } from "./support/fixtures.mjs";
import { GitHubDouble } from "./support/github-double.mjs";

const SHOTS = "docs/evidence/screenshots";

test("search finds text in a document that was never opened and navigates to the section", async ({ page, open }) => {
  await open(reportHash());
  await page.locator(".tx-masthead").getByRole("link", { name: "Search" }).click();
  await expect(page).toHaveURL(/view=search/);
  const input = page.getByRole("searchbox");
  await input.fill("tide marks");
  await input.press("Enter");
  await expect(page).toHaveURL(/view=search&q=tide%20marks/);
  await expect(page.locator("[data-tx-search-coverage=complete]")).toContainText("All 6 documents were searched");
  const hit = page.locator(".tx-search__hit").first();
  await expect(hit.locator("mark").first()).toHaveText(/tide/i);
  await expect(hit).toContainText("Findings");
  await page.screenshot({ path: `${SHOTS}/10-search-results.png` });
  await hit.getByRole("link").click();
  await expect(page).toHaveURL(/view=doc&doc=findings&at=observations/);
  await expect(page.locator("main h1").first()).toHaveText("Findings");
  await expect(page.locator("#findings--observations")).toBeInViewport();
  // Back returns to the same results, with the query still in the box.
  await page.goBack();
  await expect(page.getByRole("searchbox")).toHaveValue("tide marks");
  await expect(page.locator(".tx-search__hit").first()).toBeVisible();
});

test("a search address is shareable: opening it directly shows the results", async ({ page, open }) => {
  await open(reportHash(CONFIG, "&view=search&q=gasket"));
  await expect(page.locator("[data-tx-search-coverage=complete]")).toBeVisible();
  await expect(page.locator(".tx-search__count")).toContainText(/\d+ match/);
  await expect(page.locator(".tx-search__hit mark").first()).toHaveText(/gasket/i);
  await expect(page).toHaveTitle(/Search - Water Damage Review/);
});

test("search is never labelled complete while a document is unavailable", async ({ page, open, github }) => {
  github.failures.set(`${FIXTURE_ROOT}/chronology.md`, 500);
  await open(reportHash(CONFIG, "&view=search&q=valve"));
  const coverage = page.locator("[data-tx-search-coverage=partial]");
  await expect(coverage).toContainText("Partial results");
  await expect(coverage).toContainText("5 of 6 documents searched");
  await expect(coverage).toContainText("1 could not be loaded");
  await expect(page.locator("[data-tx-search-coverage=complete]")).toHaveCount(0);
});

test("a source change invalidates results on refresh", async ({ page, open, github }) => {
  await open(reportHash(CONFIG, "&view=search&q=zyzzyva"));
  await expect(page.locator(".tx-search__count")).toContainText("No matches");
  github.change({ [`${FIXTURE_ROOT}/findings.md`]: "# Findings\n\nA zyzzyva was observed in the ceiling void.\n" });
  await page.getByRole("button", { name: "Check for updates" }).click();
  await expect(page.locator(".tx-search__hit mark").first()).toHaveText("zyzzyva");
  await open(reportHash(CONFIG, "&view=search&q=tide%20marks"));
  await expect(page.locator(".tx-search__count")).toContainText("No matches");
});

test("search does not delay the first document and matched text is inert", async ({ page, open }) => {
  await open(reportHash(CONFIG, "&view=doc&doc=summary"));
  await expect(page.locator("main h1").first()).toBeVisible();
  const dialogs = [];
  page.on("dialog", (d) => { dialogs.push(d.message()); void d.dismiss(); });
  await open(reportHash(CONFIG, "&view=search&q=script"));
  await expect(page.locator("[data-tx-search-coverage]")).toBeVisible();
  expect(await page.locator(".tx-search__results script, .tx-search__results [onclick]").count()).toBe(0);
  expect(dialogs).toEqual([]);
});

test("search works with the keyboard alone and has no serious accessibility violations", async ({ page, open }) => {
  await open(reportHash(CONFIG, "&view=search"));
  await loaded(page).catch(() => {});
  await page.getByRole("searchbox").focus();
  await page.keyboard.type("\"ceiling stain\"");
  await page.keyboard.press("Enter");
  await expect(page.locator(".tx-search__hit").first()).toBeVisible();
  // Navigation moved focus to the results region; the first result is reachable by Tab.
  await expect(page.locator("#tx-main")).toBeFocused();
  for (let i = 0; i < 6 && !(await page.locator(".tx-search__link").first().evaluate((e) => e === document.activeElement)); i += 1) {
    await page.keyboard.press("Tab");
  }
  await expect(page.locator(".tx-search__link").first()).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page).toHaveURL(/view=doc&doc=/);
  await page.goBack();
  const results = await new AxeBuilder({ page }).include(".tx-app").withTags(["wcag2a", "wcag2aa"]).analyze();
  const serious = results.violations.filter((v) => v.impact === "serious" || v.impact === "critical");
  expect(serious.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).slice(0, 3).join(", ")}`)).toEqual([]);
});

test("search on a phone: usable targets, no horizontal scrolling, whole ordinary corpus covered", async ({ browser, site }) => {
  const context = await browser.newContext(devices["iPhone 13"]);
  const github = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repositoryFiles() });
  await github.install(context);
  const page = await context.newPage();
  await page.goto(site + reportHash(ORDINARY, "&view=search"));
  const input = page.getByRole("searchbox");
  await input.fill("RH-07");
  await page.getByRole("button", { name: "Search" }).click();
  await expect(page.locator("[data-tx-search-coverage=complete]")).toContainText("All 9 documents were searched");
  const documents = await page.locator(".tx-search__hit").evaluateAll((hits) => [...new Set(hits.map((h) => h.getAttribute("data-tx-occurrence")))]);
  expect(documents.sort()).toEqual(["api-reference", "construction-site-b-notes"]);
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow).toBeLessThanOrEqual(0);
  const small = await page.evaluate(() =>
    [...document.querySelectorAll(".tx-search__form input, .tx-search__form button, .tx-search__link")]
      .map((e) => e.getBoundingClientRect()).filter((r) => r.height < 40).length);
  expect(small).toBe(0);
  await page.screenshot({ path: `${SHOTS}/11-iphone-search.png` });
  await context.close();
});
