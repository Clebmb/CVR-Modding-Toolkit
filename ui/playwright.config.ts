import { defineConfig } from "@playwright/test";

/**
 * The page tests open the built page from a real local server, on a test game
 * folder made by e2e/serve.mjs, so nothing here touches your own game folder.
 * They use the Edge that is already on the machine (channel msedge), so no
 * browser download is needed.
 */
export default defineConfig({
  testDir: "./e2e",
  timeout: 45_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  reporter: [["list"]],
  use: {
    baseURL: "http://127.0.0.1:1749",
    channel: "msedge",
    viewport: { width: 1500, height: 940 },
  },
  webServer: {
    command: "node e2e/serve.mjs",
    url: "http://127.0.0.1:1749/api/health",
    reuseExistingServer: false,
    timeout: 90_000,
    stdout: "pipe",
  },
});
