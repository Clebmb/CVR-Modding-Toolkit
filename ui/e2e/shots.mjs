/*
 * Screenshots of every new panel, taken headless with the Playwright browser the
 * UI tests already have. Chromium only: your own Edge is never opened.
 *
 * Run with:  node e2e/shots.mjs
 * The server runs on the source project, and its state in a temp folder, so no
 * game folder is written to. The Mods shot uses a temp game copy with one mod in it.
 */
import { spawn } from "node:child_process";
import { copyFile, mkdir, mkdtemp, readdir, rm, symlink, writeFile } from "node:fs/promises";
import { existsSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "@playwright/test";

const here = dirname(fileURLToPath(import.meta.url));
const repo = resolve(here, "../..");
const shots = join(repo, "docs/shots");
const source = "C:/Users/User/Documents/CVR";

const exe = process.env.CVR_EXE ?? join(repo, "tools/Cvr.Cli/bin/Debug/net8.0/cvr.exe");

if (!existsSync(exe)) {
  console.error("shots.mjs: build the CLI first: dotnet build tools/Cvr.sln");
  process.exit(1);
}

const root = await mkdtemp(join(tmpdir(), "cvr-shots-"));
await mkdir(shots, { recursive: true });

const children = [];

function serve(game, state, port) {
  const child = spawn(exe, ["serve", "--game", game, "--port", String(port), "--no-open", "--state", state], {
    env: { ...process.env, DOTNET_ROOT: process.env.DOTNET_ROOT ?? "C:/Users/User/.dotnet" },
    stdio: "ignore",
  });

  children.push(child);
  return child;
}

async function waitFor(port) {
  for (let attempt = 0; attempt < 60; attempt += 1) {
    try {
      const answer = await fetch(`http://127.0.0.1:${port}/api/health`);

      if (answer.ok) return;
    } catch {
      // Not up yet.
    }

    await new Promise((done) => setTimeout(done, 500));
  }

  throw new Error(`the server on ${port} did not answer`);
}

async function api(port, path, body) {
  const answer = await fetch(`http://127.0.0.1:${port}${path}`, {
    method: body === undefined ? "GET" : "POST",
    headers: { "content-type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  return answer.json();
}

function cli(args) {
  return new Promise((done, fail) => {
    const child = spawn(exe, args, { env: { ...process.env, DOTNET_ROOT: process.env.DOTNET_ROOT ?? "C:/Users/User/.dotnet" } });
    let out = "";

    child.stdout.on("data", (chunk) => (out += chunk));
    child.stderr.on("data", (chunk) => (out += chunk));
    child.on("exit", (code) => (code === 0 ? done(out) : fail(new Error(`${args.join(" ")}: ${out}`))));
  });
}

// The browser Playwright already downloaded for the UI tests. Chromium only: your
// Edge is never opened. A newer Playwright may want another build, so take the
// headless shell that is on this machine when the expected one is not there.
const local = join(process.env.LOCALAPPDATA ?? "", "ms-playwright");
const known = [
  join(local, "chromium_headless_shell-1248/chrome-headless-shell-win64/chrome-headless-shell.exe"),
  join(local, "chromium-1248/chrome-win64/chrome.exe"),
].find((path) => existsSync(path));

const browser = await chromium.launch({ headless: true, executablePath: known });
const page = await browser.newPage({ viewport: { width: 1500, height: 940 }, deviceScaleFactor: 1 });
const consoleErrors = [];

page.on("console", (message) => {
  if (message.type() === "error") consoleErrors.push(message.text());
});

page.on("pageerror", (error) => consoleErrors.push(String(error)));

async function shot(name) {
  await page.waitForTimeout(350);
  await page.screenshot({ path: join(shots, name), animations: "disabled" });
  console.log(`shot ${name}`);
}

try {
  /* ---------- the source project: the panels that need real game data ---------- */

  const stateA = join(root, "state-a");
  await mkdir(join(stateA, "content"), { recursive: true });

  // A texture and a pack on the shelves, so those tabs hold something real.
  const pack = join(root, "pack-demo");
  await mkdir(join(pack, "Maps"), { recursive: true });
  await copyFile(join(source, "CVR.png"), join(pack, "Maps", "art.png"));
  await writeFile(
    join(pack, "mod.json"),
    JSON.stringify({ name: "Cozy Demo", version: "1.0.0", author: "Clebmb", description: "a pack to show the shelf", loadOrder: 0, files: [] }, null, 2),
  );

  await cli(["content", "add", "--kind", "textures", "--root", join(stateA, "content"), join(source, "CVR.png")]);
  await cli(["content", "add", "--kind", "packs", "--root", join(stateA, "content"), pack]);
  await cli(["content", "add", "--kind", "scripts", "--root", join(stateA, "content"), join(repo, "examples/hooks/example-mod/ExampleMod.cs")]);

  serve(source, stateA, 1750);
  await waitFor(1750);

  await page.goto("http://127.0.0.1:1750/");
  await page.locator("[data-map-row]").first().waitFor();
  await page.locator("[data-map-row]", { hasText: "MAP_000.cvr" }).click();
  await page.locator("[data-room]").first().waitFor();
  await shot("01-tabs-and-map.png");

  await page.locator('[data-tab="packs"]').click();
  await page.locator('[data-shelf="packs"]').waitFor();
  await shot("02-packs.png");

  await page.locator('[data-tab="textures"]').click();
  await page.locator('[data-shelf="textures"]').waitFor();
  await shot("03-textures.png");

  await page.locator('[data-tab="scripts"]').click();
  await page.locator('[data-shelf="scripts"]').waitFor();
  await shot("04-scripts.png");

  await page.locator('[data-tab="map"]').click();
  await page.locator('[data-room="DAC_000"]').click();
  await page.getByRole("button", { name: "List actors" }).click();
  await page.locator("#actor-name").waitFor();
  await page.locator("#actor-name").selectOption("BP_ItemChest_C_1");
  await page.getByRole("button", { name: "Properties", exact: true }).click();
  await page.locator("[data-props]").waitFor();
  await page.locator("[data-props]").scrollIntoViewIfNeeded();
  await shot("05-properties-chest.png");

  await page.locator("[data-drops]").scrollIntoViewIfNeeded();
  await page.getByRole("button", { name: "Read the drop tables" }).click();
  await page.locator("[data-drop-table]").first().waitFor();
  await shot("06-drops.png");

  // A placement. A click needs a room's world size, which comes with room art, and
  // art decode is blocked. The shot shows that stated, and a real copy made by the
  // typed place: Copy actor writes BP_ItemChest_C_1_copy at the place given.
  await page.getByRole("button", { name: "Place a copy" }).scrollIntoViewIfNeeded();
  console.log(`click place ready: ${await page.getByRole("button", { name: "Place a copy" }).isEnabled()}`);
  await page.getByRole("button", { name: "Copy actor" }).click();
  await page.locator("[data-room-edit]").waitFor();
  await page.waitForTimeout(600);
  await shot("07-placement.png");

  // A real diff: the save flag on one room, then the Changes tab.
  await api(1750, "/api/save", { room: "DAC_000", save: true });
  await page.locator('[data-tab="changes"]').click();
  await page.locator("[data-changes-count]").waitFor();
  await shot("08-changes.png");

  await page.locator('[data-tab="seeds"]').click();
  await page.locator('[data-seeds-page]').waitFor();
  await page.locator("[data-seeds-page] input").first().fill("my-run-7");
  await page.getByRole("button", { name: "Pick", exact: true }).click();
  await page.locator("[data-seed-pick]").waitFor();
  await page.getByRole("button", { name: "Keep this one" }).click();
  await page.locator("[data-seed-row]").first().waitFor();
  await shot("09-seeds.png");

  // The game's own tables: the room sheet on a real room, with one value written to
  // a copy, and the enemy sheet on a real enemy.
  await page.locator('[data-tab="tables"]').click();
  await page.locator("[data-tables-page]").waitFor();
  await page.locator('[data-game-view="tables"]').click();
  await page.locator('[data-table-row="DAC_000"]').click();
  await page.locator('[data-table-field="RoomWidth"]').waitFor();
  await page.locator('[data-table-field="RoomWidth"] input').fill("3");
  await page.locator('[data-set-field="RoomWidth"]').click();
  await page.locator("[data-table-written]").waitFor();
  await shot("11-game-data-rooms.png");

  await page.locator('[data-sheet="Enemies"]').click();
  await page.locator('[data-table-row="Skeleton"]').click();
  await page.locator('[data-table-field="MaxHealth"]').waitFor();
  await shot("12-game-data-enemies.png");

  // The save reader: Data0 as read, with the read-only note, the flag list and its
  // count, then the item lists further down the same panel.
  await page.locator('[data-game-view="saves"]').click();
  await page.locator('[data-save="Data0.sav"]').waitFor();
  await page.locator('[data-save-section="flags"]').waitFor();
  await shot("13-game-data-saves.png");

  await page.locator('[data-save-section="items"]').scrollIntoViewIfNeeded();
  await shot("14-game-data-save-items.png");

  await page.locator('[data-save-section="counts"]').scrollIntoViewIfNeeded();
  await shot("16-game-data-save-counts.png");

  await page.locator('[data-save="System.sav"]').click();
  await page.locator('[data-save-flag="HiddenWalls"]').waitFor();
  await shot("15-game-data-save-system.png");

  // The install gate on the real folder: no error stands, and it lists what it
  // could not prove instead of calling the game clean.
  await page.locator('[data-game-view="gate"]').click();
  await page.locator("[data-gate-verdict]").waitFor({ timeout: 120_000 });
  await shot("17-game-data-gate.png");

  // Phase 38: the item sheets. The weapons sheet on a real weapon, with its
  // catalogue row beside it in the rail.
  await page.locator('[data-game-view="tables"]').click();
  await page.locator('[data-sheet="Weapons"]').click();
  await page.locator('[data-table-row="LeatherWhip"]').click();
  await page.locator('[data-table-field="AttackValue"]').waitFor();
  await shot("19-items-weapons.png");

  // Phase 39: the drop grid. A weight checked with "Check only", so the shot shows
  // the grid and the sentence a check gives without writing anything.
  await page.locator('[data-game-view="drops"]').click();
  await page.locator('[data-drops-panel] [data-drop-row="Potion"]').waitFor();
  await page.locator('[data-table-dry]').check();
  await page.locator('[data-drops-panel] [data-drop-field="Potion.DropRatio"] input').fill("30");
  await page.locator('[data-drops-panel] [data-drop-set="Potion.DropRatio"]').click();
  await page.locator('[data-drops-panel] [data-drop-written="Potion"]').waitFor();
  await shot("20-drops-grid.png");
  await page.locator('[data-table-dry]').uncheck();

  // Phase 41: the chests of one room. A flag checked on a copy, with the mimic
  // chance shown as the shape this build does not read.
  await page.locator('[data-game-view="chests"]').click();
  await page.locator('[data-chests-panel] select').selectOption("DAC_000");
  await page.locator('[data-chest="BP_ItemChest_C_1"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-chests-panel] [data-chest="BP_ItemChest_C_1"]').waitFor();
  await shot("21-chests.png");

  // Phase 42: the container groups. A group, its two drops and the weight between.
  await page.locator('[data-game-view="tables"]').click();
  await page.locator('[data-sheet="Containers"]').click();
  await page.locator('[data-table-row="StrUp"]').click();
  await page.locator('[data-table-field="CommonDrop"]').waitFor();
  await shot("22-containers.png");

  // Phase 30: the layers of one room, with the place of each tile-map part.
  await page.locator('[data-game-view="layers"]').click();
  await page.locator('[data-layers-panel] select').selectOption("DAC_000");
  await page.locator('[data-layer="BP_RoomLayer_C_1"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-table-dry]').check();
  await page.locator('[data-layer-move="BP_RoomLayer_C_1"]').click();
  await page.locator('[data-layer-written="BP_RoomLayer_C_1"]').waitFor({ timeout: 30_000 });
  await shot("23-layers.png");

  // Phase 31: the player starts and the door links. A start checked on a copy.
  await page.locator('[data-game-view="starts"]').click();
  await page.locator('[data-starts-panel] select').selectOption("DAC_000");
  await page.locator('[data-start="PlayerStart_3"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-start-place="z"] input').fill("200");
  await page.locator('[data-start-place="x"] input').fill("100");
  await page.locator('[data-start-add-move]').click();
  await page.locator('[data-start-written]').waitFor({ timeout: 30_000 });
  await page.locator('[data-door-links]').scrollIntoViewIfNeeded();
  await shot("24-starts.png");

  // Phase 35: the enemy placeholders. A Ghoul placed on a copy of the room.
  await page.locator('[data-game-view="placements"]').click();
  await page.locator('[data-placements-panel] select').first().selectOption("DAC_000");
  await page.locator('[data-placement="BP_EnemyPlaceholder_C_6"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-placement-enemy]').selectOption("Ghoul");
  await page.locator('[data-placement-place="x"] input').fill("100");
  await page.locator('[data-placement-place="z"] input').fill("200");
  await page.locator('[data-placement-add-move]').click();
  await page.locator('[data-placement-written]').waitFor({ timeout: 30_000 });
  await page.locator('[data-placement-written]').scrollIntoViewIfNeeded();
  await shot("25-placements.png");

  // Phase 36: the spawner rows. A radius checked on a copy of the table.
  await page.locator('[data-game-view="tables"]').click();
  await page.locator('[data-sheet="Spawners"]').click();
  await page.locator('[data-table-row="Zombie"]').click();
  await page.locator('[data-table-field="SpawnRadius"]').waitFor();
  await page.locator('[data-table-field="SpawnRadius"] input').fill("600");
  await page.locator('[data-set-field="SpawnRadius"]').click();
  await page.locator('[data-table-written]').waitFor({ timeout: 30_000 });
  await shot("26-spawners.png");

  // Phase 46: the music rows. A loop start checked on a copy of the table.
  await page.locator('[data-sheet="Music"]').click();
  await page.locator('[data-table-row="BGM_DarkChapel"]').click();
  await page.locator('[data-table-field="LoopStart"]').waitFor();
  await page.locator('[data-table-field="LoopStart"] input').fill("30720");
  await page.locator('[data-set-field="LoopStart"]').click();
  await page.locator('[data-table-written]').waitFor({ timeout: 30_000 });
  await shot("27-music.png");

  // Phase 47: which track each room plays. A room checked on a copy of the room table.
  await page.locator('[data-game-view="sound"]').click();
  await page.locator('[data-sound-room]').selectOption("DAC_000");
  await page.locator('[data-sound-track]').selectOption("BGM_LostVillage");
  await page.locator('[data-sound-set]').click();
  await page.locator('[data-sound-written="DAC_000"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-sound-written]').scrollIntoViewIfNeeded();
  await shot("28-sound.png");

  // Phase 52: the string tables. One long text checked on a copy of the table.
  await page.locator('[data-game-view="text"]').click();
  await page.locator('[data-text-table]').selectOption("ST_ScenarioText");
  await page.locator('[data-text-key="IntroText_0"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-text-key="IntroText_0"]').click();
  await page.locator('[data-text-value]').fill("You wake in a cold chapel, and the door above is shut.\nThe text runs past one line, so the panel wraps it instead of cutting it.");
  await page.locator('[data-text-set]').click();
  await page.locator('[data-text-written="IntroText_0"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-text-written]').scrollIntoViewIfNeeded();
  await shot("29-text.png");

  // Phase 53: the locres file, in the same picker. One text checked on a copy.
  await page.locator('[data-text-table]').selectOption("Game.locres");
  await page.locator('[data-text-key="GameText.ItemName_ThousandYearEgg"]').waitFor({ timeout: 60_000 });
  await page.locator('[data-text-key="GameText.ItemName_ThousandYearEgg"]').click();
  await page.locator('[data-text-value]').fill("Thousand Year Egg");
  await page.locator('[data-text-set]').click();
  await page.locator('[data-text-written="ItemName_ThousandYearEgg"]').waitFor({ timeout: 60_000 });
  await page.locator('[data-text-written]').scrollIntoViewIfNeeded();
  await shot("30-locres.png");

  // Phase 32: the tile collision of a room. A thickness checked on a copy.
  await page.locator('[data-game-view="collision"]').click();
  await page.locator('[data-collision-room]').selectOption("DAC_000");
  await page.locator('[data-collision-layer="PaperTileLayer_2"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-collision-thickness]').fill("96");
  await page.locator('[data-collision-set]').click();
  await page.locator('[data-collision-written="DAC_000"]').waitFor({ timeout: 30_000 });
  await page.locator('[data-collision-written]').scrollIntoViewIfNeeded();
  await shot("31-collision.png");

  await page.locator('[data-game-view="patrol"]').click();
  await page.locator('[data-patrol-tree="BT_FleaMan"]').waitFor({ timeout: 60_000 });
  await page.locator('[data-patrol-panel]').scrollIntoViewIfNeeded();
  await shot("32-patrol.png");

  await page.locator('[data-game-view="dropPool"]').click();
  await page.locator('[data-drop-pool-item="Potion"]').waitFor({ timeout: 60_000 });
  await shot("33-drop-pool.png");

  await page.locator('[data-game-view="flipbooks"]').click();
  await page.locator('[data-flipbook-pick]').selectOption("FB_DeathSigil");
  await page.locator('[data-flipbook-frame="1"]').waitFor({ timeout: 60_000 });
  await shot("34-flipbooks.png");

  await page.locator('[data-game-view="textShows"]').click();
  await page.locator('[data-text-shows-look]').click();
  await page.locator('[data-text-shows-list]').waitFor({ timeout: 60_000 });
  await shot("35-text-shows.png");

  await page.locator('[data-game-view="flags"]').click();
  await page.locator('[data-flag="STR_000_Intro"]').waitFor({ timeout: 60_000 });
  await shot("36-flags.png");

  await page.locator('[data-game-view="progression"]').click();
  await page.locator('[data-unlock="DoubleJump"]').waitFor({ timeout: 60_000 });
  await shot("37-unlocks.png");

  await page.locator('[data-game-view="items"]').click();
  await page.locator('[data-item-card="Potion"]').waitFor({ timeout: 60_000 });
  await shot("38-items.png");

  await page.locator('[data-game-view="save"]').click();
  await page.locator('[data-save-panel]').waitFor({ timeout: 60_000 });
  await page.locator('[data-seed-block]').waitFor({ timeout: 60_000 });
  await shot("39-save.png");

  await page.locator('[data-game-view="collision"]').click();
  await page.locator('[data-table-dry]').uncheck();

  /* ---------- a temp game copy: Mods with Undo ---------- */

  const stateB = join(root, "state-b");
  const gameB = join(root, "game-b");
  await mkdir(join(gameB, "Maps"), { recursive: true });
  await mkdir(join(gameB, "Content/Level/DAC"), { recursive: true });
  await copyFile(join(source, "Maps", "MAP_000.cvr"), join(gameB, "Maps", "MAP_000.cvr"));

  // The real tables, so the gate has something to read, and a broken copy of the room
  // sheet that points at a music track the game does not have.
  await mkdir(join(gameB, "Content", "DataTable"), { recursive: true });

  for (const name of await readdir(join(source, "Content", "DataTable"))) {
    if (name.endsWith(".uasset")) {
      await copyFile(join(source, "Content", "DataTable", name), join(gameB, "Content", "DataTable", name));
    }
  }

  const broken = join(root, "broken-room.uasset");
  await cli([
    "table", "set",
    "--game", source,
    "--table", "DT_RoomParameter",
    "--row", "DAC_000",
    "--field", "MusicId",
    "--value", "BGM_NoSuchTrack",
    "--out", broken,
  ]);
  await copyFile(broken, join(gameB, "Content", "DataTable", "DT_RoomParameter.uasset"));

  // The enemy classes the gate checks are packages under Character/Enemy. A junction
  // keeps the copy small and the check real.
  await mkdir(join(gameB, "Content"), { recursive: true });
  await symlink(join(source, "Content", "Character"), join(gameB, "Content", "Character"), "junction");

  // The real room packages, so the map in this shot is the real map and not a set
  // of red boxes. Only the .umap files: the art is not needed for this panel.
  for (const area of ["DAC", "MET", "UMZ", "END", "STR", "Transition"]) {
    await mkdir(join(gameB, "Content/Level", area), { recursive: true });

    for (const name of await readdir(join(source, "Content/Level", area))) {
      if (name.endsWith(".umap")) {
        await copyFile(join(source, "Content/Level", area, name), join(gameB, "Content/Level", area, name));
      }
    }
  }

  const mod = join(root, "mod-demo");
  await mkdir(join(mod, "Maps"), { recursive: true });
  await copyFile(join(source, "Maps", "MAP_000.cvr"), join(mod, "Maps", "DEMO.cvr"));
  await writeFile(
    join(mod, "mod.json"),
    JSON.stringify({ name: "demo-layout", version: "1.0.0", author: "Clebmb", description: "one layout, to show an undo", loadOrder: 0, files: [{ path: "Maps/DEMO.cvr" }] }, null, 2),
  );

  await cli(["mod", "install", mod, "--game", gameB]);
  serve(gameB, stateB, 1751);
  await waitFor(1751);

  await page.goto("http://127.0.0.1:1751/");
  await page.locator("[data-mod-row]").first().waitFor({ timeout: 20_000 });
  await page.locator("[data-mods-section]").scrollIntoViewIfNeeded();
  await shot("10-mods-undo.png");

  // A failing fixture: the same gate on a copy of the game whose room sheet names
  // a music track that does not exist. The gate must block.
  await page.locator('[data-tab="tables"]').click();
  await page.locator('[data-game-view="gate"]').click();

  try {
    await page.locator("[data-gate-verdict]").waitFor({ timeout: 120_000 });
  } catch (error) {
    await page.screenshot({ path: join(shots, "18-gate-timeout.png") });
    console.log("the gate did not answer; the panel says:", (await page.locator(".gate").innerText().catch(() => "no gate panel")));
    throw error;
  }

  await shot("18-game-data-gate-blocked.png");

  if (consoleErrors.length > 0) {
    console.log("page errors:");
    for (const error of consoleErrors) console.log(`  ${error}`);
  } else {
    console.log("page errors: none");
  }
} finally {
  await browser.close();
  for (const child of children) child.kill();
  await new Promise((done) => setTimeout(done, 500));
  await rm(root, { recursive: true, force: true }).catch(() => undefined);
}
