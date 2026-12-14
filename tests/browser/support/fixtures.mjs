import { test as base, expect, devices } from "@playwright/test";
import { serve } from "./static-server.mjs";
import { GitHubDouble, filesFrom } from "./github-double.mjs";

/**
 * The iPhone 13 profile for whichever engine is running. Chromium and WebKit
 * take it whole; Firefox has no mobile emulation, so it gets the viewport,
 * touch and user agent without the mobile flag.
 */
export const iPhone = (browser) => {
  const { defaultBrowserType, ...device } = devices["iPhone 13"];
  void defaultBrowserType;
  if (browser.browserType().name() !== "firefox") return device;
  const { isMobile, ...rest } = device;
  void isMobile;
  return rest;
};

export const FIXTURE_ROOT = "examples/helix-note-synthetic";
export const CONFIG = `${FIXTURE_ROOT}/textus.report.yaml`;
export const HARBOR = `${FIXTURE_ROOT}/textus.report.harbor.yaml`;
// A complete report assembled from ordinary Markdown not written for Textus.
export const ORDINARY_ROOT = "examples/ordinary-markdown-synthetic";
export const ORDINARY = `${ORDINARY_ROOT}/textus.report.yaml`;
// The synthetic approved themes live beside the fixtures in the double (themes/<key>/variables.css).
export const THEMES_ROOT = "themes";
export const repositoryFiles = () => ({ ...filesFrom(FIXTURE_ROOT, FIXTURE_ROOT), ...filesFrom(ORDINARY_ROOT, ORDINARY_ROOT), ...filesFrom(THEMES_ROOT, THEMES_ROOT) });
export const reportHash = (config = CONFIG, extra = "") =>
  `#/report?gh=kemiller2002/textus&ref=main&config=${encodeURIComponent(config)}${extra}`;

export const test = base.extend({
  site: [async ({}, use) => {
    const { server, url } = await serve({ root: "site-dist", base: "/textus/" });
    await use(url);
    server.close();
  }, { scope: "worker" }],
  github: async ({ context }, use) => {
    const github = new GitHubDouble({
      owner: "kemiller2002",
      repository: "textus",
      files: repositoryFiles(),
    });
    await github.install(context);
    await use(github);
  },
  open: async ({ page, site, github }, use) => {
    await use(async (hash) => {
      void github;
      await page.goto(site + hash);
      await expect(page.locator(".tx-app")).toBeVisible();
    });
  },
});

export { expect };

/** Wait until the report reports that every document has loaded. */
export const loaded = async (page) =>
  expect(page.locator(".tx-coverage").first()).toHaveText(/All \d+ documents loaded/);
