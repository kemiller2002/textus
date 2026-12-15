// A reader's own GitHub token (stopgap for private repositories, D-024):
// entered on the opening page, held in the tab's memory only, sent only to
// the GitHub API. The token here is made up and opens nothing real.
import { test, expect, ORDINARY_ROOT, repositoryFiles } from "./support/fixtures.mjs";
import { GitHubDouble, filesFrom } from "./support/github-double.mjs";

const TOKEN = `github_pat_${"x".repeat(24)}`;
const ADDRESS = `https://github.com/acme/casework/tree/main/${ORDINARY_ROOT}`;

const setup = async (browser) => {
  const context = await browser.newContext();
  // The private repository, and beside it the public Textus repository that themes come from.
  const secret = new GitHubDouble({ owner: "acme", repository: "casework", files: filesFrom(ORDINARY_ROOT, ORDINARY_ROOT), token: TOKEN });
  const open = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repositoryFiles() });
  const page = await context.newPage();
  const seen = [];
  page.on("console", (message) => seen.push(message.text()));
  await context.route("https://api.github.com/**", (route) => route.fallback());
  await open.install(context);
  await context.route("https://api.github.com/repos/acme/**", (route) => secret.handleApi(route));
  await context.route("https://raw.githubusercontent.com/acme/**", (route) => secret.handleRaw(route));
  return { context, page, secret, open, seen };
};

const openAddress = async (page) => {
  await page.getByLabel("Repository or directory address").fill(ADDRESS);
  await page.getByRole("button", { name: "Open as a report" }).click();
};

test("a private repository is refused without a token and opens with one", async ({ browser, site }) => {
  const { context, page, secret, open, seen } = await setup(browser);
  await page.goto(site + "#/");

  // Without a token: fails closed, and says what to do.
  await openAddress(page);
  await expect(page.locator("[data-tx-private-hint='no-token']")).toBeVisible();
  expect(secret.credentialed).toEqual([]);

  // With the token: the report opens and its documents are read.
  await page.goto(site + "#/");
  await page.getByLabel("GitHub personal access token").fill(TOKEN);
  await page.getByRole("button", { name: "Use token in this tab" }).click();
  await expect(page.locator("[data-tx-token='set']")).toBeVisible();
  await expect(page.locator("input[name='token']")).toHaveCount(0);
  await openAddress(page);
  await expect(page.locator(".tx-cover__contents li")).toHaveCount(9);
  await page.goto(page.url() + "&view=combined");
  await expect(page.locator(".tx-coverage").first()).toHaveText(/All 9 documents loaded/);

  // The token went to the GitHub API for that repository, as a bearer header, and nowhere else.
  expect(secret.credentialed.length).toBeGreaterThan(9);
  for (const { url, authorization } of secret.credentialed) {
    expect(url.startsWith("https://api.github.com/repos/acme/casework/")).toBe(true);
    expect(authorization).toBe(`Bearer ${TOKEN}`);
  }
  expect(open.credentialed).toEqual([]);
  // Images are read with the token too and shown from memory (TXT-131): the page's own
  // image elements never ask the raw host, which would refuse them.
  const figure = page.locator("main figure img").first();
  await figure.scrollIntoViewIfNeeded();
  await expect.poll(() => figure.evaluate((img) => img.src.startsWith("data:image/png;base64,") && img.naturalWidth > 0)).toBe(true);
  expect(secret.requests.filter((url) => url.startsWith("https://raw.githubusercontent.com/"))).toEqual([]);

  // It is in no address, no storage, no markup and no console output.
  expect(page.url()).not.toContain(TOKEN);
  expect([...secret.requests, ...open.requests].join("\n")).not.toContain(TOKEN);
  expect(await page.content()).not.toContain(TOKEN);
  expect(seen.join("\n")).not.toContain(TOKEN);
  const stored = await page.evaluate(async () => ({
    local: JSON.stringify(Object.entries(localStorage)),
    session: JSON.stringify(Object.entries(sessionStorage)),
    cookies: document.cookie,
    databases: (await indexedDB.databases?.() ?? []).length,
    caches: (await caches.keys()).length,
  }));
  expect(stored).toEqual({ local: "[]", session: "[]", cookies: "", databases: 0, caches: 0 });
  expect(await context.cookies()).toEqual([]);

  // A reload forgets it: the same address fails closed again.
  const before = secret.credentialed.length;
  await page.reload();
  await expect(page.locator("[data-tx-private-hint='no-token']")).toBeVisible();
  expect(secret.credentialed.length).toBe(before);
  await context.close();
});

test("the token can be forgotten, and something that is not a token is refused", async ({ browser, site }) => {
  const { context, page, secret } = await setup(browser);
  await page.goto(site + "#/");

  await page.getByLabel("GitHub personal access token").fill("hunter2");
  await page.getByRole("button", { name: "Use token in this tab" }).click();
  await expect(page.getByRole("alert")).toContainText("does not look like a GitHub personal access token");
  await expect(page.locator("[data-tx-token='unset']")).toBeVisible();

  await page.getByLabel("GitHub personal access token").fill(TOKEN);
  await page.getByRole("button", { name: "Use token in this tab" }).click();
  await page.getByRole("button", { name: "Forget token" }).click();
  await expect(page.locator("[data-tx-token='unset']")).toBeVisible();
  await expect(page.getByLabel("GitHub personal access token")).toHaveValue("");

  await openAddress(page);
  await expect(page.locator("[data-tx-private-hint='no-token']")).toBeVisible();
  expect(secret.credentialed).toEqual([]);
  await context.close();
});
