/*
 * A game folder for the page tests: one real layout, copied from the repo's
 * fixtures, and the few files the content index looks for. It is made in the
 * system temp folder and deleted when the tests end, so the tests never read or
 * write your own copy of the game.
 *
 * The server is the built CLI, so the tests prove the same binary a person runs.
 */
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { copyFile, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { homedir, tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const repo = resolve(here, "../..");

const PORT = 1749;

const exe =
  process.env.CVR_EXE ??
  [
    join(repo, "tools/Cvr.Cli/bin/Debug/net8.0/cvr.exe"),
    join(repo, "tools/Cvr.Cli/bin/Release/net8.0/cvr.exe"),
  ].find((path) => existsSync(path));

if (!exe) {
  console.error("serve.mjs: build the CLI first: dotnet build tools/Cvr.sln");
  process.exit(1);
}

const root = await mkdtemp(join(tmpdir(), "cvr-page-"));
const game = join(root, "game");

await mkdir(join(game, "Maps"), { recursive: true });
await copyFile(join(repo, "tools/fixtures/MAP_000.cvr"), join(game, "Maps/MAP_000.cvr"));

for (const area of ["DAC", "MET", "UMZ", "END", "STR"]) {
  await mkdir(join(game, "Content/Level", area), { recursive: true });
  await writeFile(join(game, "Content/Level", area, `${area}_000.umap`), "");
}

await mkdir(join(game, "Content/Level/Transition"), { recursive: true });
await writeFile(join(game, "Content/Level/Transition/Transition.umap"), "");

await mkdir(join(game, "Config"), { recursive: true });
await writeFile(join(game, "Config/DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

// A save with no layout name in it, for the seed panel's compare step.
await writeFile(join(game, "blank.sav"), "a save with no layout name in it");

// The workspace file and the saved imports live here, never in your own folder.
const state = join(root, "state");
await mkdir(state, { recursive: true });

/*
 * A mod folder for the Mods panel, inside the game copy. The test packs it, installs
 * it into the same copy and takes it out again, so no real game folder is touched.
 */
const modSource = join(game, "mod-source");
await mkdir(join(modSource, "Maps"), { recursive: true });
await copyFile(join(repo, "tools/fixtures/MAP_000.cvr"), join(modSource, "Maps/MOD_000.cvr"));
await writeFile(
  join(modSource, "mod.json"),
  JSON.stringify(
    {
      name: "page-mod",
      version: "1.0.0",
      author: "the page test",
      description: "one layout",
      loadOrder: 1,
      files: [{ path: "Maps/MOD_000.cvr" }],
    },
    null,
    2,
  ),
);

/*
 * A .NET installed into the user's folder needs DOTNET_ROOT, and the tests may
 * run from a shell that has none. Point the child at the usual place when the
 * variable is missing, so `npm run test:e2e` works on its own.
 */
const dotnetRoot = process.env.DOTNET_ROOT ?? join(homedir(), ".dotnet");

const env = {
  ...process.env,
  DOTNET_ROOT: dotnetRoot,
  PATH: [dotnetRoot, process.env.PATH].filter(Boolean).join(";"),
};

const server = spawn(exe, ["serve", "--game", game, "--port", String(PORT), "--no-open", "--state", state], {
  stdio: "inherit",
  env,
});

let done = false;

async function stop(code = 0) {
  if (done) return;
  done = true;

  server.kill();
  await rm(root, { recursive: true, force: true }).catch(() => {});

  process.exit(code);
}

process.on("SIGTERM", () => void stop(0));
process.on("SIGINT", () => void stop(0));

server.on("exit", (code) => void stop(code ?? 0));
