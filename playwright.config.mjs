import { defineConfig, devices } from "@playwright/test";

// Browser tests run the built public shell (site-dist) exactly as GitHub
// Pages serves it, with GitHub itself replaced by a deterministic double.
export default defineConfig({
  testDir: "tests/browser",
  timeout: 60_000,
  expect: { timeout: 20_000 },
  fullyParallel: true,
  workers: process.env.CI ? 2 : 3,
  reporter: [["list"]],
  use: { trace: "off" },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"], viewport: { width: 1280, height: 900 } } },
  ],
});
