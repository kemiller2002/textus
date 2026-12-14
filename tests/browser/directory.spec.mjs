// Runtime directory publishing (TXT-068, TXT-069, TXT-072, TXT-078,
// TXT-080): paste a directory address on a phone and read, combine and
// print everything in it. No configuration file is read, no files are
// ticked, and nothing is typed in a terminal.
import { test, expect, ORDINARY_ROOT, repositoryFiles, iPhone } from "./support/fixtures.mjs";
import { GitHubDouble } from "./support/github-double.mjs";

const SHOTS = "docs/evidence/screenshots";

// The directory as an ordinary author would have it: no Textus file in it.
const plainDirectory = () => Object.fromEntries(Object.entries(repositoryFiles()).filter(([path]) => !path.endsWith(".yaml")));

const phone = async (browser, files = plainDirectory()) => {
  const context = await browser.newContext(iPhone(browser));
  const github = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files });
  await github.install(context);
  return { context, github, page: await context.newPage() };
};

test("on a phone, a pasted directory address becomes a complete, printable report", async ({ browser, site }) => {
  const { context, github, page } = await phone(browser);
  await page.goto(site + "#/");
  await page.getByLabel("Repository or directory address").fill(`https://github.com/kemiller2002/textus/tree/main/${ORDINARY_ROOT}`);
  await page.getByLabel("Brand").selectOption({ label: "Example Harbor" });
  await page.getByRole("button", { name: "Open as a report" }).click();

  await expect(page.locator(".tx-cover h1")).toHaveText("ordinary-markdown-synthetic");
  await expect(page.locator(".tx-cover__description")).toContainText("No report configuration file was used");
  await expect(page.locator(".tx-cover__contents li")).toHaveCount(9);
  // Path order: construction/site-a before construction/site-b before history ...
  await expect(page.locator(".tx-cover__contents li").first()).toContainText("Notes");
  await expect(page.locator(".tx-cover__contents li").last()).toContainText("Sensor Gateway API");
  expect(github.requests.some((url) => url.endsWith(".yaml"))).toBe(false);
  await page.screenshot({ path: `${SHOTS}/12-iphone-directory-report.png` });

  // The address is the report: it reloads, and can be sent to someone else.
  const address = page.url();
  expect(address).toContain(`dir=${encodeURIComponent(ORDINARY_ROOT)}`);
  expect(address).toContain("brand=example-harbor");
  await page.reload();
  await expect(page.locator(".tx-cover__contents li")).toHaveCount(9);

  await page.goto(`${address}&view=combined`);
  await expect(page.locator(".tx-combined-section")).toHaveCount(9);
  await expect(page.locator(".tx-combined-section").first()).toHaveAttribute("data-tx-occurrence", "construction-site-a-notes");
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);

  await page.goto(`${address}&view=print&print=all`);
  await expect(page.locator(".tx-print-ready")).toContainText("Ready to print: 9 document");
  await context.close();
});

test("a new file in the directory joins the report when the source is checked, with no deployment", async ({ browser, site }) => {
  const { context, github, page } = await phone(browser);
  await page.goto(`${site}#/report?gh=kemiller2002/textus&ref=main&dir=${encodeURIComponent(ORDINARY_ROOT)}&brand=textus`);
  await expect(page.locator(".tx-cover__contents li")).toHaveCount(9);
  github.change({
    [`${ORDINARY_ROOT}/construction/site-c/notes.md`]: "# Site C\n\nAdded after the report was opened.\n",
    [`${ORDINARY_ROOT}/legacy/OLD-NOTES.markdown`]: null,
  });
  await page.getByRole("button", { name: "Get latest" }).click();
  await expect(page.locator(".tx-cover__contents")).toContainText("Site C");
  await expect(page.locator(".tx-cover__contents li")).toHaveCount(9);
  await context.close();
});

test("the default branch is used when none is named, and an empty directory says so", async ({ browser, site }) => {
  const { context, page } = await phone(browser);
  await page.goto(`${site}#/report?gh=kemiller2002/textus&dir=${encodeURIComponent(ORDINARY_ROOT)}&brand=textus`);
  await expect(page.locator(".tx-cover__contents li")).toHaveCount(9);
  await page.goto(`${site}#/report?gh=kemiller2002/textus&dir=${encodeURIComponent(`${ORDINARY_ROOT}/figures`)}&brand=textus`);
  await expect(page.locator("main h1")).toHaveText("There is nothing to publish here");
  await context.close();
});

test("a directory with a project file opens in the order the file gives (TXT-125)", async ({ browser, site }) => {
  // The same directory with its textus.report.yaml left in place.
  const { context, github, page } = await phone(browser, repositoryFiles());
  await page.goto(site + "#/");
  await page.getByLabel("Repository or directory address").fill(`https://github.com/kemiller2002/textus/tree/main/${ORDINARY_ROOT}`);
  await page.getByRole("button", { name: "Open as a report" }).click();

  await expect(page.locator(".tx-cover h1")).toHaveText("Damp Investigation, Lot 14");
  const contents = page.locator(".tx-cover__contents li");
  await expect(contents).toHaveCount(9);
  // The file's order, not path order: the monitoring report first, legacy notes last.
  await expect(contents.first()).toContainText("Monitoring");
  await expect(contents.nth(1)).toContainText("Site A notes");
  await expect(contents.last()).toContainText("Legacy notes");
  expect(github.requests.some((url) => url.endsWith("textus.report.yaml"))).toBe(true);
  await context.close();
});
