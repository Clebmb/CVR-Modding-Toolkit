import { defineConfig } from "vitest/config";

/** Unit tests for the page's own logic. The page tests in e2e/ are Playwright's. */
export default defineConfig({
  test: {
    include: ["src/**/*.test.ts"],
    environment: "node",
  },
});
