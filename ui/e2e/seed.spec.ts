import { expect, test } from "@playwright/test";

// The seed panel: one seed text, the pool it read, the one draw, and the pick.
test("the seed panel names the pool, the index and the file, and opens the pick", async ({ page }) => {
  // A second layout in Maps, so the pool has two files and the index means something.
  const state = await (await page.request.get("/api/state")).json();
  await page.request.post("/api/install", { data: { name: "PROBE-SEED.cvr", force: true } });

  await page.goto("/");

  const panel = page.locator("[data-seed]");
  await expect(panel).toBeVisible();

  await page.fill("#seed-text", "MAP_000.CVR");
  await panel.getByRole("button", { name: "What would the game pick?" }).click();

  const expected = await (await page.request.post("/api/seed", { data: { text: "MAP_000.CVR" } })).json();
  const pick = page.locator("[data-seed-pick]");

  await expect(pick).toHaveAttribute("data-seed-pick", expected.file);
  await expect(pick).toContainText(String(expected.seed));
  await expect(pick).toContainText(`index ${expected.index}`);
  await expect(pick).toContainText("MAP_000.cvr");
  await expect(pick).toContainText("PROBE-SEED.cvr");
  await expect(page.locator("[data-seed-note=\"unproven\"]")).toContainText("unproven");

  // The picked layout becomes the open one, so a person can look at the map it makes.
  await panel.getByRole("button", { name: "Open the picked layout" }).click();
  await expect(page.locator(".map__title")).toContainText(expected.file);
  await expect(page.locator(".footer")).toContainText(`Opened ${expected.file}`);

  // A save that holds no pool name is reported, not guessed.
  const save = `${state.game}/blank.sav`;
  await page.fill("#seed-save", save);
  await panel.getByRole("button", { name: "Compare with a save" }).click();
  await expect(page.locator("[data-seed-compare=\"unknown\"]")).toContainText("will not guess");

  await page.request.post("/api/revert", { data: {} });
});
