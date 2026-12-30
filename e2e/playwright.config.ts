import { defineConfig } from "@playwright/test";

export default defineConfig({
  // All tests share one ledger and compare its balances, so they run one after another.
  workers: 1,
  forbidOnly: true,
  reporter: [["list"], ["junit", { outputFile: "/results/e2e-tests.xml" }]],
  outputDir: "/results/e2e",
  use: {
    baseURL: process.env.WEB_URL ?? "http://localhost:3000",
    screenshot: "only-on-failure",
    trace: "retain-on-failure",
  },
});
