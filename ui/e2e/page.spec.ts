import { expect, test } from "@playwright/test";

/**
 * The page tests run against the built server and a test game folder, made by
 * e2e/serve.mjs from the repo's own fixture. Nothing here writes to a game.
 */

test.beforeEach(async ({ page }) => {
  await page.request.post("/api/revert", { data: {} });
  await page.goto("/");
  await expect(page.locator("[data-room]").first()).toBeVisible();
});

test("draws MAP_000 with every room in its area colour", async ({ page }) => {
  await expect(page.locator("[data-room]")).toHaveCount(118);
  await expect(page.locator(".map__title")).toContainText("MAP_000.cvr");

  await expect(page.locator(".legend__row")).toHaveCount(6);
  await expect(page.locator(".legend")).toContainText("MET");

  const fills = await page.locator("[data-room] rect").evaluateAll((nodes) =>
    nodes.slice(0, 40).map((node) => node.getAttribute("fill")),
  );

  expect(new Set(fills).size).toBeGreaterThan(1);
  expect(fills.every((fill) => /^#[0-9a-f]{6}$/i.test(fill ?? ""))).toBe(true);
});

test("a room moves, the page says so, and undo puts it back", async ({ page }) => {
  const start = await page.locator("#move-x").count();
  expect(start).toBe(0);

  await page.locator('[data-room="DAC_005"]').click();
  await expect(page.locator(".room-name")).toHaveText("DAC_005");

  const beforeX = await page.locator("#move-x").inputValue();
  const beforeZ = await page.locator("#move-z").inputValue();

  await page.fill("#move-x", "24");
  await page.fill("#move-z", "-6");
  await page.getByRole("button", { name: "Move", exact: true }).click();

  await expect(page.locator(".footer")).toContainText("DAC_005 moved to (24, -6)");
  await expect(page.locator("#move-x")).toHaveValue("24");

  await page.getByRole("button", { name: "Undo" }).click();

  await expect(page.locator(".footer")).toContainText("Change taken back");
  await expect(page.locator("#move-x")).toHaveValue(beforeX);
  await expect(page.locator("#move-z")).toHaveValue(beforeZ);
});

test("duplicate adds a room, compare lists it, and undo takes it away", async ({ page }) => {
  await page.locator('[data-room="DAC_005"]').click();
  await page.getByRole("button", { name: "Duplicate" }).click();

  await expect(page.locator("[data-room]")).toHaveCount(119);

  await page.getByRole("button", { name: "Compare with disk" }).click();
  await expect(page.locator(".diff__row--added")).toHaveCount(1);
  await expect(page.locator(".diff")).toContainText("DAC_");

  await page.getByRole("button", { name: "Undo" }).click();
  await expect(page.locator("[data-room]")).toHaveCount(118);
});

test("the keyboard moves a room by one cell and takes it back", async ({ page }) => {
  await page.locator('[data-room="DAC_005"]').click();

  const beforeX = Number(await page.locator("#move-x").inputValue());
  const beforeZ = Number(await page.locator("#move-z").inputValue());

  await page.locator(".map").click({ position: { x: 5, y: 5 } });
  await page.locator('[data-room="DAC_005"]').click();
  await page.keyboard.press("ArrowRight");

  await expect(page.locator(".footer")).toContainText(`DAC_005 moved to (${beforeX + 1}, ${beforeZ})`);
  await expect(page.locator("#move-x")).toHaveValue(String(beforeX + 1));

  await page.keyboard.press("Control+z");

  await expect(page.locator("#move-x")).toHaveValue(String(beforeX));
});
