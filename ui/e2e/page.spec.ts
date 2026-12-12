import { expect, test, type Page } from "@playwright/test";
import { dirname, join } from "node:path";

type Room = { name: string; x: number; z: number; width: number; height: number };

/** The rooms as the server sees them right now. */
async function rooms(page: Page): Promise<Room[]> {
  const state = await (await page.request.get("/api/state")).json();
  return state.layout.roomList as Room[];
}


/** The first direction the room can move in, tried on the page itself. */
async function firstFreeMove(page: Page, room: Room): Promise<{ key: string; dx: number; dz: number } | null> {
  const candidates = [
    { key: "ArrowRight", dx: 1, dz: 0 },
    { key: "ArrowLeft", dx: -1, dz: 0 },
    { key: "ArrowUp", dx: 0, dz: -1 },
    { key: "ArrowDown", dx: 0, dz: 1 },
  ];

  for (const candidate of candidates) {
    await page.keyboard.press(candidate.key);
    await expect(page.locator(".shell")).toHaveAttribute("data-busy", "false");

    const x = Number(await page.locator("#move-x").inputValue());
    const z = Number(await page.locator("#move-z").inputValue());

    if (x === room.x + candidate.dx && z === room.z + candidate.dz) return candidate;
  }

  return null;
}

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

test("a move onto a room that is already there is refused with a clear message", async ({ page }) => {
  const all = await rooms(page);
  const target = all.find((room) => room.name === "DAC_005")!;
  const mover = all.find((room) => room.name === "STR_000")!;

  await page.locator('[data-room="STR_000"]').click();
  await page.fill("#move-x", String(target.x));
  await page.fill("#move-z", String(target.z));
  await page.getByRole("button", { name: "Move", exact: true }).click();

  await expect(page.locator(".footer")).toContainText(`cell (${target.x}, ${target.z}) is taken by`);
  await expect(page.locator(".footer")).toContainText("move that room first, or pick a free cell");
  await expect(page.locator(".footer .status--error").first()).toBeVisible();

  // Nothing changed: the room is still drawn where it was, and there is nothing to undo.
  const rect = page.locator('[data-room="STR_000"] rect').first();

  await expect(rect).toHaveAttribute("x", String(mover.x));
  await expect(rect).toHaveAttribute("y", String(mover.z));
  await expect(page.getByRole("button", { name: "Undo" })).toBeDisabled();
});

test("ten changes can be taken back one at a time", async ({ page }) => {
  const start = await page.locator("[data-room]").count();
  await page.locator('[data-room="DAC_005"]').click();

  for (let step = 0; step < 10; step++) {
    await page.getByRole("button", { name: "Duplicate" }).click();
    await expect(page.locator("[data-room]")).toHaveCount(start + step + 1);
    await expect(page.locator(".shell")).toHaveAttribute("data-busy", "false");
  }

  for (let step = 10; step >= 1; step--) {
    await page.keyboard.press("Control+z");
    await expect(page.locator("[data-room]")).toHaveCount(start + step - 1);
    await expect(page.locator(".shell")).toHaveAttribute("data-busy", "false");
  }

  await expect(page.locator("[data-room]")).toHaveCount(start);
  await expect(page.getByRole("button", { name: "Undo" })).toBeDisabled();
});

test("the keyboard moves a room by one cell and takes it back", async ({ page }) => {
  const all = await rooms(page);
  const room = all.find((candidate) => candidate.name === "DAC_005")!;

  await page.locator('[data-room="DAC_005"]').click();
  await expect(page.locator(".room-name")).toHaveText("DAC_005");

  const beforeX = room.x;
  const beforeZ = room.z;
  const moved = await firstFreeMove(page, room);

  expect(moved, "DAC_005 has a free cell beside it").not.toBeNull();

  await expect(page.locator("#move-x")).toHaveValue(String(beforeX + moved!.dx));
  await expect(page.locator("#move-z")).toHaveValue(String(beforeZ + moved!.dz));

  await page.keyboard.press("Control+z");

  await expect(page.locator("#move-x")).toHaveValue(String(beforeX));
});

test("a room package lists its actors, or says why it cannot", async ({ page }) => {
  await page.locator('[data-room="MET_001"]').click();
  await expect(page.locator(".section__title", { hasText: "Room package" })).toBeVisible();

  await page.getByRole("button", { name: "List actors" }).click();

  await expect(page.locator(".footer")).toContainText("no room package at");
});

test("the import line says which side was read and why", async ({ page }) => {
  const importPanel = page.locator("[data-import]");

  await expect(importPanel).toContainText(/Read from the (saved copy|file) in \d+ ms/);
  await expect(importPanel).toContainText(/copy|read|timings/);
});

test("the install button puts the layout in Maps and says what changed", async ({ page }) => {
  const all = await rooms(page);
  const room = all.find((candidate) => candidate.name === "DAC_005")!;

  await page.locator('[data-room="DAC_005"]').click();
  await expect(page.locator("#move-x")).toHaveValue(String(room.x));
  await page.fill("#move-x", "24");
  await page.fill("#move-z", "-6");
  await page.getByRole("button", { name: "Move", exact: true }).click();
  await expect(page.locator("#move-x")).toHaveValue("24");

  // The moved room breaks a door, so an install has to be asked for twice.
  await page.getByLabel("Install even when the layout has errors").check();

  await expect(page.locator("[data-install-section]")).toContainText("Install in the game");
  await expect(page.locator("#install-name")).toHaveValue("MAP_000.cvr");

  // A probe name keeps the test off the fixture the other tests open.
  await page.fill("#install-name", "PROBE-A.cvr");
  await page.getByRole("button", { name: /Write and install PROBE-A.cvr/ }).click();

  const result = page.locator("[data-install-result]");
  await expect(result).toHaveAttribute("data-install-result", "changed");
  await expect(result).toContainText("added PROBE-A.cvr");
  await expect(result).toContainText("PROBE-A.cvr is in the game folder");
  await expect(page.locator("[data-playtest]")).toContainText("Start the game");
  await expect(page.locator("[data-playtest]")).toContainText("SaveGame");

  const state = await (await page.request.get("/api/state")).json();
  expect(state.game).toBeTruthy();
  expect(state.layout.name).toBe("MAP_000.cvr");

  await page.request.post("/api/revert", { data: {} });
});

test("everything the page keeps survives a reload", async ({ page }) => {
  const before = await rooms(page);

  const target = before.find((candidate) => candidate.name === "DAC_005")!;

  await page.locator('[data-room="DAC_005"]').click();
  await expect(page.locator("#move-x")).toHaveValue(String(target.x));
  await page.fill("#move-x", "24");
  await page.fill("#move-z", "-6");
  await page.getByRole("button", { name: "Move", exact: true }).click();

  await expect(page.locator("#move-x")).toHaveValue("24");

  await page.reload();

  // The open layout, the edit in progress and the selection are back.
  await expect(page.locator("[data-room]")).toHaveCount(before.length);
  await expect(page.locator(".map__title")).toContainText("MAP_000.cvr");
  await expect(page.locator("#move-x")).toHaveValue("24");
  await expect(page.locator("#move-z")).toHaveValue("-6");

  // The game folder, the index and the import stamp are back.
  await expect(page.locator("#game-folder")).not.toHaveValue("");
  await expect(page.locator(".chip--live")).toContainText("packages");
  await expect(page.locator("[data-import]")).toContainText("toolkit");
  await expect(page.locator("[data-import]")).toContainText("sha256");

  // The page says where its state lives, and what it does not keep.
  await expect(page.locator("[data-workspace]")).toContainText("workspace.json");
  await expect(page.locator("[data-workspace]")).toContainText("Not kept: the");
  await expect(page.locator("[data-workspace]")).toContainText("undo history");

  // The server agrees: the edit is still in place after the reload.
  const state = await (await page.request.get("/api/state")).json();

  expect(state.layout.dirty).toBe(true);
  expect(state.layout.import.record.toolkitVersion.length).toBeGreaterThan(0);

  // Put the layout back, so the next test starts clean.
  await page.request.post("/api/revert", { data: {} });
});

test("the room view is off at first and says which room it cannot read", async ({ page }) => {
  const actors = page.getByRole("checkbox", { name: "Actors" });
  const art = page.getByRole("checkbox", { name: "Room art" });

  await expect(actors).not.toBeChecked();
  await expect(art).not.toBeChecked();
  await expect(page.locator("[data-room] [data-actor]")).toHaveCount(0);

  await page.locator('[data-room="MET_001"]').click();
  await actors.check();

  await expect(page.locator("[data-room-art]")).toContainText("MET_001");
  await expect(page.locator("[data-room-art]")).toContainText("no room package at");
  await expect(page.locator("[data-art-cache]")).toContainText("cache holds");

  // No package, so no marker is drawn, and nothing is guessed.
  await expect(page.locator("[data-room=\"MET_001\"] [data-actor]")).toHaveCount(0);

  await actors.uncheck();
  await expect(page.locator("[data-room-art]")).toContainText("Turn on");
});

test("the mods panel packs, checks, installs and removes a mod in the test folder", async ({ page }) => {
  const state = await (await page.request.get("/api/state")).json();
  const modSource = `${String(state.game).replace(/[\/]game$/, "")}/mod-source`;

  // The panel names the folder it writes into, and this folder is the copy.
  await expect(page.locator("[data-mods-section]")).toContainText(String(state.game));
  await expect(page.locator("[data-mods-empty]")).toBeVisible();

  await page.locator("#mod-folder").fill(modSource);
  const panel = page.locator("[data-mods-section]");

  await panel.getByRole("button", { name: "Pack", exact: true }).click();

  await expect(page.locator("[data-mod-pack=\"page-mod\"]")).toBeVisible();
  const archive = await page.locator("#mod-archive").inputValue();
  expect(archive).toContain("mod-source.cvrmod");

  await panel.getByRole("button", { name: "Verify", exact: true }).click();
  await expect(page.locator('[data-mod-check="ok"]')).toContainText("page-mod 1.0.0");
  await expect(page.locator('[data-mod-check="ok"]')).toContainText("ok Maps/MOD_000.cvr");

  // A person must confirm before a file goes into a game folder.
  let asked = "";
  page.once("dialog", async (dialog) => {
    asked = dialog.message();
    await dialog.dismiss();
  });
  await panel.getByRole("button", { name: "Install", exact: true }).click();
  expect(asked).toContain("page-mod");
  await expect(page.locator("[data-mod-row]")).toHaveCount(0);

  page.once("dialog", (dialog) => dialog.accept());
  await panel.getByRole("button", { name: "Install", exact: true }).click();

  await expect(page.locator('[data-mod-row="page-mod"]')).toContainText("1.0.0");
  await expect(page.locator('[data-mod-row="page-mod"]')).toContainText("the page test");
  await expect(page.locator('[data-mod-row="page-mod"]')).toContainText("1 file");
  await expect(page.locator("[data-mod-count]")).toHaveText("1 installed");

  // The mod put a layout in Maps, so the Layouts list must show it at once, with
  // the same count the server reads from the new file. A list that is not read
  // again would keep the old files and the old badges.
  await expect(page.locator('[data-map-row="MOD_000.cvr"]')).toBeVisible();
  const maps = await (await page.request.get("/api/maps")).json();
  const listed = maps.maps.find((map: { name: string }) => map.name === "MOD_000.cvr");
  expect(await page.locator('[data-map-row="MOD_000.cvr"] [data-count]').getAttribute("data-count")).toBe(
    `${listed.errors}/${listed.warnings}`,
  );

  // A refused archive keeps the panel and the folder as they were.
  await page.locator("#mod-archive").fill(`${modSource}/not-here.cvrmod`);
  await panel.getByRole("button", { name: "Verify", exact: true }).click();
  await expect(page.locator(".footer")).toContainText("no archive at");

  page.once("dialog", (dialog) => dialog.accept());
  await panel.getByRole("button", { name: "Remove page-mod", exact: true }).click();

  await expect(page.locator("[data-mod-row]")).toHaveCount(0);
  await expect(page.locator("[data-mods-empty]")).toBeVisible();
  await expect(panel.getByRole("button", { name: "Remove page-mod", exact: true })).toHaveCount(0);
});

test("a map made from nothing pairs its doors and installs into the test folder", async ({ page }) => {
  // A new map starts with no rooms and a name of its own.
  await page.fill("#new-name", "E2E_000.cvr");
  await page.getByRole("button", { name: "Make a new map" }).click();
  await expect(page.locator(".footer")).toContainText("New map E2E_000.cvr made");
  await expect(page.locator("[data-room]")).toHaveCount(0);

  // The start room: STR, one cell, one door on its right.
  await page.selectOption("#add-area", "STR");
  await page.fill("#add-x", "0");
  await page.fill("#add-z", "0");
  await page.fill("#room-width", "1");
  await page.fill("#room-height", "1");
  await page.selectOption("#door-side", "right");
  await page.getByRole("button", { name: "Add room", exact: true }).click();
  await expect(page.locator("[data-room=\"STR_000\"]")).toBeVisible();

  // A DAC room beside it, its door meeting the start room's door.
  await page.locator("[data-room=\"STR_000\"]").click();
  await page.selectOption("#add-area", "DAC");
  await page.getByRole("button", { name: "Pair beside STR_000" }).click();

  await expect(page.locator(".footer")).toContainText("Room paired beside STR_000 on its right side");
  await expect(page.locator("[data-room=\"DAC_000\"]")).toBeVisible();

  const state = await (await page.request.get("/api/state")).json();
  expect(state.layout.rooms).toBe(2);

  // Both doors meet, so the map is clean and the install goes through in one click.
  const findings = state.layout.findings.filter((finding: { level: string }) => finding.level === "error");
  expect(findings).toEqual([]);
  await expect(page.locator("[data-install-section]")).toContainText("Install in the game");
  await expect(page.locator("#install-name")).toHaveValue("E2E_000.cvr");
  await page.getByRole("button", { name: /Write and install E2E_000.cvr/ }).click();

  const result = page.locator("[data-install-result]");
  await expect(result).toHaveAttribute("data-install-result", "changed");
  await expect(result).toContainText("added E2E_000.cvr");

  // The map is in the temp game folder with the two rooms that were made.
  const maps = await (await page.request.get("/api/maps")).json();
  const installed = (maps.maps ?? maps.files ?? []).find((entry: { name?: string; fileName?: string }) =>
    (entry.name ?? entry.fileName) === "E2E_000.cvr",
  );

  expect(installed).toBeTruthy();
});

test("a new map with a shipped name is refused and the shipped file stays", async ({ page }) => {
  await page.fill("#new-name", "MAP_000.cvr");
  await page.getByRole("button", { name: "Make a new map" }).click();

  await expect(page.locator(".footer")).toContainText("'MAP_000.cvr' is already in");
  await expect(page.locator(".footer")).toContainText("pick another name");

  // The shipped file is untouched: it still opens with all 118 rooms.
  const opened = await (await page.request.post("/api/open", { data: { name: "MAP_000.cvr" } })).json();
  expect(opened.layout.name).toBe("MAP_000.cvr");
  expect(opened.layout.rooms).toBe(118);
  expect(opened.layout.roomList.filter((room: { name: string }) => room.name === "STR_000")).toHaveLength(1);
});
