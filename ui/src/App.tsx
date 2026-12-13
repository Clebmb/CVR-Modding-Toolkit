import { useCallback, useEffect, useLayoutEffect, useMemo, useState } from "react";
import { ApiError, api } from "./api";
import { shortcutFor } from "./keyboard";
import { ChangesPage } from "./ChangesPage";
import { ModsPage } from "./ModsPage";
import { ContentPage } from "./ContentPage";
import { SeedsPage } from "./SeedsPage";
import { TablesPage } from "./TablesPage";
import { MapView } from "./MapView";
import type {
  ActorPropertyReport,
  ActorPropertyRow,
  AppState,
  DropWriteResult,
  DropsResult,
  DiffResult,
  GameFolderInfo,
  GamesResult,
  InstallResult,
  MapSummary,
  ModCheckResult,
  ModInstallResult,
  ModPackResult,
  ModUndoResult,
  ModsResult,
  PakInstallResult,
  PakUndoResult,
  Room,
  RoomActorsResult,
  RoomEditResult,
  RoomInstallResult,
  SeedPickResult,
  SeedSaveResult,
  RoomArtResult,
  RoomCheckResult,
  WriteResult,
} from "./types";

type Notice = { kind: "ok" | "error" | "info"; text: string };

export function App() {
  const [state, setState] = useState<AppState | null>(null);
  const [maps, setMaps] = useState<MapSummary[]>([]);
  const [folder, setFolder] = useState("");
  const [selected, setSelected] = useState<string | null>(() => readMemory()?.selected ?? null);
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [writePath, setWritePath] = useState(() => readMemory()?.writePath ?? "");
  const [force, setForce] = useState(false);
  const [lastWrite, setLastWrite] = useState<WriteResult | null>(null);
  const [installName, setInstallName] = useState("MAP_000.cvr");
  const [lastInstall, setLastInstall] = useState<InstallResult | null>(null);
  const [lastUndo, setLastUndo] = useState<ModUndoResult | null>(null);
  const [tab, setTab] = useState<"map" | "tables" | "packs" | "mods" | "textures" | "scripts" | "changes" | "seeds">("map");
  const [pos, setPos] = useState({ x: 0, z: 0 });
  const [addArea, setAddArea] = useState("DAC");
  // A room made here can have an entered size and one door on a side chosen, so a
  // new map holds no door that faces nothing.
  const [newName, setNewName] = useState("NEW_000.cvr");
  const [roomWidth, setRoomWidth] = useState(1);
  const [roomHeight, setRoomHeight] = useState(1);
  const [doorSide, setDoorSide] = useState("right");
  const [pairContinue, setPairContinue] = useState(false);
  const [addPos, setAddPos] = useState({ x: 0, z: 0 });
  const [diff, setDiff] = useState<DiffResult | null>(null);
  const [actors, setActors] = useState<RoomActorsResult | null>(null);
  // One actor of the room package, and what the room editor did to a copy of it.
  const [actorName, setActorName] = useState("");
  const [actorPlace, setActorPlace] = useState({ x: 0, y: 0, z: 0 });
  const [actorDz, setActorDz] = useState(200);
  const [roomEdit, setRoomEdit] = useState<RoomEditResult | null>(null);
  const [roomInstalled, setRoomInstalled] = useState<RoomInstallResult | null>(null);
  // Every property of the picked actor, with the name the game has for it.
  const [properties, setProperties] = useState<ActorPropertyReport | null>(null);
  const [propDraft, setPropDraft] = useState<Record<string, string>>({});
  const [writtenProps, setWrittenProps] = useState<Record<string, string>>({});
  // A click on the map can put a copy in a room, or move the picked actor.
  const [placeMode, setPlaceMode] = useState(false);
  const [moveMode, setMoveMode] = useState(false);
  // The game's drop tables, and the one value per row this build may write.
  const [drops, setDrops] = useState<DropsResult | null>(null);
  const [dropDraft, setDropDraft] = useState<Record<string, string>>({});
  const [lastDrop, setLastDrop] = useState<DropWriteResult | null>(null);
  // What the game's randomizer would do with one seed text, and what a save says.
  const [seedText, setSeedText] = useState("MAP_000.CVR");
  const [seedPick, setSeedPick] = useState<SeedPickResult | null>(null);
  const [seedSavePath, setSeedSavePath] = useState("");
  const [seedCompare, setSeedCompare] = useState<SeedSaveResult | null>(null);
  const [roomCheck, setRoomCheck] = useState<RoomCheckResult | null>(null);
  // The room view is a view, not a rewrite: two switches, both off at first.
  const [showArt, setShowArt] = useState(false);
  const [showActors, setShowActors] = useState(false);
  const [roomArt, setRoomArt] = useState<RoomArtResult | null>(null);
  const [visibleRooms, setVisibleRooms] = useState<string[]>([]);
  const [artError, setArtError] = useState<string | null>(null);
  // Mods work on whatever folder is connected, and the page names that folder
  // beside every button, so a shipped build never gets confused with a source.
  const [games, setGames] = useState<GamesResult | null>(null);
  const [mods, setMods] = useState<ModsResult | null>(null);
  const [modFolder, setModFolder] = useState("");
  const [modArchive, setModArchive] = useState("");
  const [modForce, setModForce] = useState(false);
  const [modCheck, setModCheck] = useState<ModCheckResult | null>(null);
  const [lastMod, setLastMod] = useState<ModPackResult | ModInstallResult | null>(null);
  // Choice B: one new file in the game's Content/Paks, and the undo of that one file.
  const [pakInstall, setPakInstall] = useState<PakInstallResult | null>(null);
  const [pakUndo, setPakUndo] = useState<PakUndoResult | null>(null);

  const layout = state?.layout ?? null;
  const history = state?.history ?? null;
  const layoutName = layout?.name ?? null;
  const room = useMemo(() => layout?.roomList.find((item) => item.name === selected) ?? null, [layout, selected]);

  const counts = useMemo(() => {
    const findings = layout?.findings ?? [];
    return {
      errors: findings.filter((finding) => finding.level === "error").length,
      warnings: findings.filter((finding) => finding.level === "warning").length,
    };
  }, [layout]);

  useEffect(() => {
    void (async () => {
      try {
        const next = await api.state();
        setState(next);
        setFolder(next.game ?? "");

        if (next.game) {
          const list = await api.maps();
          setMaps(list.maps);
          setMods(await api.mods());
        }

        setGames(await api.games());
      } catch (error) {
        setNotice({ kind: "error", text: describe(error) });
      }
    })();
  }, []);

  useEffect(() => {
    if (layout) {
      setWritePath((current) => (current.length > 0 ? current : layout.suggestedOutput));
      setAddPos({ x: Math.round(layout.roomList.reduce((left, item) => Math.max(left, item.x), 0)) + 2, z: 0 });
    }
  }, [layoutName]);

  useLayoutEffect(() => {
    // Before the paint, so the two number fields always show the room the page
    // has selected, and never the cell of the room before it.
    if (room) setPos({ x: room.x, z: room.z });
  }, [room?.name, room?.x, room?.z]);

  // The install name follows the open layout until the person names another.
  useEffect(() => {
    if (layout?.name) setInstallName(layout.name);
  }, [layout?.name]);

  // A different room means the package answers from the last one are stale.
  useEffect(() => {
    setActors(null);
    setRoomCheck(null);
  }, [room?.name]);

  const onVisible = useCallback((names: string[]) => setVisibleRooms(names), []);

  // Art and actors come from the server cache, for the rooms in view only. The
  // request runs after the view settles; the page never waits for it to draw.
  useEffect(() => {
    if (!showArt && !showActors && !placeMode && !moveMode) {
      setRoomArt(null);
      return;
    }

    const wanted = [...new Set([...(selected ? [selected] : []), ...visibleRooms])].slice(0, 8);

    if (wanted.length === 0) return;

    let live = true;

    void (async () => {
      try {
        const result = await api.roomArt(wanted);
        if (live) {
          setRoomArt(result);
          setArtError(null);
        }
      } catch (error) {
        if (live) setArtError(describe(error));
      }
    })();

    return () => {
      live = false;
    };
  }, [showArt, showActors, placeMode, moveMode, selected, visibleRooms]);

  const artByRoom = useMemo(
    () => Object.fromEntries((roomArt?.rooms ?? []).map((item) => [item.room, item])),
    [roomArt],
  );

  // A click on the map becomes a place only when a room's world size is known, and
  // that size comes with the room art. No art, no click: the buttons say why.
  const clickPlace = useMemo(
    () => Object.values(artByRoom).some((item) => item.layers.some((layer) => layer.worldWidth > 0)),
    [artByRoom],
  );

  // The selection and the write path belong to the person, so they outlive a reload.
  useEffect(() => {
    writeMemory({ selected, writePath });
  }, [selected, writePath]);

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      const action = shortcutFor({
        key: event.key,
        ctrlKey: event.ctrlKey,
        metaKey: event.metaKey,
        shiftKey: event.shiftKey,
        altKey: event.altKey,
        target: event.target as HTMLElement | null,
      });

      if (!action || busy) return;

      switch (action.kind) {
        case "undo":
          if (!history?.canUndo) return;
          event.preventDefault();
          undo();
          break;
        case "redo":
          if (!history?.canRedo) return;
          event.preventDefault();
          redo();
          break;
        case "duplicate":
          if (!room) return;
          event.preventDefault();
          duplicate(room);
          break;
        case "remove":
          if (!room) return;
          event.preventDefault();
          void run(() => api.remove(room.name), `${room.name} removed`);
          setSelected(null);
          break;
        case "clear":
          setSelected(null);
          break;
        case "nudge": {
          if (!room) return;

          event.preventDefault();
          const x = room.x + action.dx;
          const z = room.z + action.dz;
          void run(() => api.move(room.name, x, z), `${room.name} moved to (${x}, ${z})`);
          break;
        }
      }
    }

    window.addEventListener("keydown", onKey);

    return () => window.removeEventListener("keydown", onKey);
  });

  async function connect() {
    if (folder.trim().length === 0) return;

    setBusy(true);
    setNotice(null);

    try {
      const next = await api.connect(folder.trim());
      setState(next);

      const list = await api.maps();
      setMaps(list.maps);

      const first = list.maps.find((map) => map.name === "MAP_000.cvr") ?? list.maps[0];

      if (first) {
        const opened = await api.open(first.name);
        setState(opened);
        setSelected(null);
      }

      setNotice({ kind: "ok", text: `Connected ${next.game ?? folder}` });
      void refreshMods();
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function refreshMods() {
    try {
      setMods(await api.mods());
    } catch {
      // No game folder yet is not an error for this panel.
      setMods(null);
    }
  }

  /**
   * Read the layout list again. A mod install or uninstall changes the files in
   * Maps, so the list has to be read again or its badges keep the old file.
   */
  async function refreshLayouts() {
    if (!state?.game) return;

    try {
      const list = await api.maps();
      setMaps(list.maps);
    } catch {
      // No game folder is already shown by the empty list.
    }
  }

  async function packMod() {
    if (modFolder.trim().length === 0) {
      setNotice({ kind: "error", text: "Name the mod folder to pack." });
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.modPack(modFolder.trim(), modArchive.trim());
      setLastMod(result);
      setModArchive(result.archive);
      setModCheck(null);
      setNotice({ kind: "ok", text: result.summary });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function verifyMod() {
    if (modArchive.trim().length === 0) {
      setNotice({ kind: "error", text: "Name the archive to check." });
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.modVerify(modArchive.trim());
      setModCheck(result);
      setNotice({
        kind: result.ok ? "ok" : "error",
        text: result.ok
          ? `${result.manifest.name} ${result.manifest.version}: ${result.files} file(s) match their hashes, ${result.milliseconds} ms`
          : `${result.bad} of ${result.files} file(s) changed or are missing`,
      });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function installMod() {
    if (!state?.game) {
      setNotice({ kind: "error", text: "Connect a game folder first." });
      return;
    }

    if (modArchive.trim().length === 0) {
      setNotice({ kind: "error", text: "Pack or name an archive first." });
      return;
    }

    const where = games?.current?.kind === "shipped" ? `${games.current.name} (${state.game})` : state.game;
    const name = modCheck?.manifest.name ?? fileName(modArchive.trim());

    if (!window.confirm(`Install ${name} into ${where}?\n\nEach file goes into the game folder, and a file that is there is kept as .bak.`)) {
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.modInstall(modArchive.trim(), modForce);
      setLastMod(result);
      await refreshMods();
      await refreshLayouts();
      setNotice({ kind: "ok", text: result.summary });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  /**
   * Choice B: the pack goes into Content/Paks as one new file. Nothing the game ships
   * is written over, and no package of the game's is rebuilt.
   */
  async function installPak() {
    if (!state?.game) return;

    if (modArchive.trim().length === 0) {
      setNotice({ kind: "error", text: "Pack or name an archive first." });
      return;
    }

    if (!window.confirm(`Install ${fileName(modArchive.trim())} into ${state.game}\\Content\\Paks?\n\nIt goes in as one new file. Nothing of the game's own is touched.`)) {
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.pakInstall(modArchive.trim());
      setPakInstall(result);
      setPakUndo(null);
      setNotice({ kind: "ok", text: result.summary });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  /** Take away the one file the install added. Nothing else is touched. */
  async function undoPak(name: string) {
    if (!state?.game) return;

    if (!window.confirm(`Remove ${name} from ${state.game}\\Content\\Paks?\n\nThat one file goes, and nothing else.`)) {
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.pakUndo(name);
      setPakUndo(result);
      setPakInstall(null);
      setNotice({ kind: "ok", text: result.summary });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function uninstallMod(name: string) {
    if (!state?.game) return;

    if (!window.confirm(`Remove ${name} from ${state.game}?\n\nThe files it put there are taken away, and the ones it replaced come back.`)) {
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.modUninstall(name);
      await refreshMods();
      await refreshLayouts();
      setNotice({ kind: result.removed > 0 ? "ok" : "info", text: result.summary });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function refreshState() {
    try {
      setState(await api.state());
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    }
  }

  async function undoMod(name: string) {
    if (!state?.game) return;

    if (!window.confirm(`Undo the install of ${name} in ${state.game}?\n\nThe files it replaced come back, and the files it added are taken away.`)) {
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.modUndo(name);
      setLastUndo(result);
      setMods(result.mods);
      await refreshLayouts();
      setNotice({ kind: "ok", text: result.summary });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function connectTo(path: string) {
    setFolder(path);
    setBusy(true);
    setNotice(null);

    try {
      const next = await api.connect(path);
      setState(next);

      const list = await api.maps();
      setMaps(list.maps);

      const first = list.maps.find((map) => map.name === "MAP_000.cvr") ?? list.maps[0];

      if (first) {
        const opened = await api.open(first.name);
        setState(opened);
        setSelected(null);
      }

      setNotice({ kind: "ok", text: `Connected ${next.game ?? path}` });
      setGames(await api.games());
      await refreshMods();
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function open(name: string) {
    setBusy(true);
    setNotice(null);

    try {
      const next = await api.open(name);
      setState(next);
      setSelected(null);
      setLastWrite(null);
      setDiff(null);
      setNotice({ kind: "ok", text: `Opened ${name}` });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function run(action: () => Promise<AppState>, message: string) {
    setBusy(true);
    setNotice(null);

    try {
      const next = await action();
      setState(next);
      setNotice({ kind: "ok", text: message });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  function move() {
    if (!room) return;
    void run(() => api.move(room.name, pos.x, pos.z), `${room.name} moved to (${pos.x}, ${pos.z})`);
  }

  function toggleSave(target: Room) {
    void run(() => api.setSave(target.name, !target.save), target.save ? "Save flag cleared" : "Save flag set");
  }

  function remove(target: Room) {
    void run(() => api.remove(target.name), `${target.name} removed`);
    setSelected(null);
  }

  function add() {
    void run(
      () => api.add(addArea, addPos.x, addPos.z, roomWidth, roomHeight, [`${doorSide}:${middle(roomWidth, roomHeight, doorSide)}`]),
      `Room added to ${addArea} at (${addPos.x}, ${addPos.z})`,
    );
  }

  function newMap() {
    void run(() => api.newMap(newName.trim()), `New map ${newName.trim()} made`);
    setSelected(null);
    setLastWrite(null);
    setLastInstall(null);
    setDiff(null);
  }

  function pair(target: Room) {
    void run(
      () =>
        api.pair(
          target.name,
          doorSide,
          addArea,
          roomWidth,
          roomHeight,
          pairContinue
            ? [
                `${opposite(doorSide)}:${middle(roomWidth, roomHeight, opposite(doorSide))}`,
                `${doorSide}:${middle(roomWidth, roomHeight, doorSide)}`,
              ]
            : [`${opposite(doorSide)}:${middle(roomWidth, roomHeight, opposite(doorSide))}`],
        ),
      `Room paired beside ${target.name} on its ${doorSide} side`,
    );
  }

  function revert() {
    void run(() => api.revert(), "Loaded from disk again");
    setSelected(null);
    setLastWrite(null);
    setDiff(null);
  }

  function duplicate(target: Room) {
    void run(() => api.duplicate(target.name), `${target.name} duplicated`);
  }

  function undo() {
    void run(() => api.undo(), "Change taken back");
  }

  function redo() {
    void run(() => api.redo(), "Change put back");
  }

  /** A draft value per property, so a row can be changed before it is written. */
  function draftOf(report: ActorPropertyReport): Record<string, string> {
    const draft: Record<string, string> = {};
    report.rows.forEach((row) => {
      draft[row.path] = row.value;
    });
    return draft;
  }

  function reimport() {
    void run(() => api.reimport(), "The layout was read again and a new import was saved");
  }

  async function listActors(target: Room) {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.roomActors(target.name);
      setActors(result);
      setNotice({ kind: "ok", text: `${result.actors.length} actors in ${target.name}` });
    } catch (error) {
      setActors(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function loadProperties(target: Room, actor: string) {
    setBusy(true);
    setNotice(null);

    try {
      const report = await api.roomProperties(target.name, actor);
      setProperties(report);
      setPropDraft(draftOf(report));
      setWrittenProps({});
      setNotice({
        kind: "ok",
        text: `${report.rows.length} properties on ${actor}: ${report.editable} can be changed, ${report.readOnly} are read only`,
      });
    } catch (error) {
      setProperties(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function setProperty(target: Room, row: ActorPropertyRow) {
    if (!actorName) return;

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.roomProperty(target.name, actorName, row.owner, row.name, row.part, propDraft[row.path] ?? row.value);
      setRoomEdit(result);
      setWrittenProps({ ...writtenProps, [row.path]: propDraft[row.path] ?? row.value });
      setNotice({ kind: "ok", text: `${result.change}. The copy holds it; install the copy to put it in the game` });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  /** A click on the map: place a copy of the picked actor there, or move it there. */
  async function onMapPlace(target: Room, point: { x: number; z: number } | null) {
    if (!room || !actorName) {
      setNotice({ kind: "error", text: "Pick the room and the actor first. The picked actor is the one that is copied or moved." });
      return;
    }

    if (!point) {
      setNotice({
        kind: "error",
        text: `The size of ${target.name} is not known, so a click there cannot be a place. A room's size comes with its room art, and the game keeps its image decoder inside its own executable, so this build draws no room art. Use Copy actor below: it writes a copy at a place you type.`,
      });
      return;
    }

    setBusy(true);
    setNotice(null);

    try {
      if (moveMode) {
        if (target.name !== room.name) {
          setNotice({ kind: "error", text: "A move only changes the picked room. Turn on Place a copy to put one in another room." });
          return;
        }

        const result = await api.roomMove(target.name, actorName, point.x, actorPlace.y, point.z);
        setRoomEdit(result);
        setNotice({ kind: "ok", text: `${result.change}. The copy is in the edits folder; install it to put it in the game.` });
        await listActors(target);
        return;
      }

      const result = await api.roomPlace(room.name, actorName, target.name === room.name ? null : target.name, point.x, 0, point.z);
      setRoomEdit(result);
      setNotice({ kind: "ok", text: `${result.change}. The copy is in the edits folder; install it to put it in the game.` });

      if (target.name === room.name) await listActors(target);
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function loadDrops() {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.drops();
      setDrops(result);

      const draft: Record<string, string> = {};
      result.tables.forEach((table) =>
        table.rows.forEach((row) => row.fields.forEach((field) => {
          draft[`${table.table}.${row.name}.${field.name}`] = field.value;
        })),
      );
      setDropDraft(draft);

      const rows = result.tables.reduce((total, table) => total + table.rows.length, 0);
      setNotice({ kind: "ok", text: `${result.tables.length} drop tables hold ${rows} rows between them` });
    } catch (error) {
      setDrops(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function saveDrop(table: string, row: string, field: string) {
    const key = `${table}.${row}.${field}`;

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.dropSet(table, row, field, dropDraft[key] ?? "");
      setLastDrop(result);
      setNotice({
        kind: "ok",
        text: `${result.summary}. ${result.sameRows ? "Every other row is unchanged." : "Check the other rows."} The copy is in the edits folder, not in the game.`,
      });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function askSeed() {
    setBusy(true);
    setNotice(null);
    setSeedCompare(null);

    try {
      const pick = await api.seed(seedText);
      setSeedPick(pick);
      setNotice({
        kind: "ok",
        text: `Seed ${pick.text || "(empty)"} gives ${pick.seed} and picks ${pick.file}`,
      });
    } catch (error) {
      setSeedPick(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function compareSeed() {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.seedSave(seedText, seedSavePath.trim());
      setSeedPick(result.pick);
      setSeedCompare(result);
      setNotice({ kind: result.matches === false ? "info" : "ok", text: result.answer });
    } catch (error) {
      setSeedCompare(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function openSeed() {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.seedOpen(seedText);
      setState(result.state);
      setSeedPick(result.pick);
      setSelected(null);
      setNotice({ kind: "ok", text: `Opened ${result.pick.file}, the layout this seed picks` });
    } catch (error) {
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function editRoom(kind: "move" | "duplicate" | "delete") {
    if (!room) return;

    setBusy(true);
    setNotice(null);

    try {
      const result =
        kind === "move"
          ? await api.roomMove(room.name, actorName, actorPlace.x, actorPlace.y, actorPlace.z)
          : kind === "duplicate"
            ? await api.roomDuplicate(room.name, actorName, actorDz)
            : await api.roomDelete(room.name, actorName);

      setRoomEdit(result);
      setActors((current) => (current ? { ...current, actors: result.actors } : current));
      setNotice({
        kind: result.checks.actorsMatch && result.checks.othersUnchanged ? "ok" : "error",
        text: `${result.change} (${result.changedBytes} byte(s) changed in a copy)`,
      });
    } catch (error) {
      setRoomEdit(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function installRoom() {
    if (!room) return;

    setBusy(true);
    setNotice(null);

    try {
      const result = await api.roomInstall(room.name);
      setRoomInstalled(result);
      setNotice({ kind: "ok", text: `${room.name}.umap installed (${result.bytes} bytes)` });
    } catch (error) {
      setRoomInstalled(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function checkRoom(target: Room) {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.roomCheck(target.name);
      setRoomCheck(result);
      setNotice({
        kind: result.sameBytes ? "ok" : "error",
        text: result.sameBytes ? "The written copy is the same bytes" : "The written copy differs from the original",
      });
    } catch (error) {
      setRoomCheck(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function compare() {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.diff();
      setDiff(result);
      setNotice({
        kind: result.total === 0 ? "ok" : "info",
        text: result.total === 0 ? "The layout matches the file on disk." : `${result.total} difference(s) against the file on disk.`,
      });
    } catch (error) {
      setDiff(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function install() {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.install(installName, force);
      setLastInstall(result);
      setNotice({ kind: "ok", text: result.summary });

      const next = await api.state();
      setState(next);

      const list = await api.maps();
      setMaps(list.maps);
    } catch (error) {
      setLastInstall(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  async function write() {
    setBusy(true);
    setNotice(null);

    try {
      const result = await api.write(writePath, force);
      setLastWrite(result);
      setDiff(null);
      setNotice({ kind: "ok", text: `Wrote ${result.bytes} bytes to ${result.path}` });

      const next = await api.state();
      setState(next);

      if (state?.game) {
        const list = await api.maps();
        setMaps(list.maps);
      }
    } catch (error) {
      setLastWrite(null);
      setNotice({ kind: "error", text: describe(error) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="shell" data-busy={busy ? "true" : "false"}>
      <header className="header">
        <div className="brand">
          <Crest />
          <div>
            <div className="brand__title">CVR Modding Toolkit</div>
            <div className="brand__sub">layout editor</div>
          </div>
        </div>

        <div className="header__spacer" />

        <div className="game">
          <label htmlFor="game-folder">Game folder</label>
          <input
            id="game-folder"
            type="text"
            value={folder}
            spellCheck={false}
            placeholder="C:\Games\CVR\CVR"
            onChange={(event) => setFolder(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === "Enter") void connect();
            }}
          />
          <button className="btn" onClick={() => void connect()} disabled={busy}>
            Connect
          </button>
        </div>

        {games && games.folders.length > 0 && (
          <div className="folders" data-games={games.folders.length}>
            <span className="folders__label">Known folders</span>
            {games.folders.map((known: GameFolderInfo) => (
              <button
                key={known.path}
                className={`folder-btn${known.kind === "shipped" ? " folder-btn--shipped" : ""}${state?.game === known.path ? " is-active" : ""}`}
                data-folder-kind={known.kind}
                data-folder-name={known.name}
                title={known.isGame ? `${known.path} — ${known.layouts} layout(s)` : `${known.path} — ${known.why}`}
                disabled={busy || !known.isGame}
                onClick={() => void connectTo(known.path)}
              >
                <strong>{known.name}</strong>
                <span>{known.isGame ? `${known.layouts} layout${known.layouts === 1 ? "" : "s"}` : "not a game folder"}</span>
              </button>
            ))}
          </div>
        )}

        {state?.index && (
          <span className="chip chip--live" title={state.index.game}>
            <span className="chip__dot" />
            <strong>{state.index.packages}</strong> packages
            <span>· {state.index.buildStamp}</span>
            {state.index.cached && <span>· cache {state.index.milliseconds} ms</span>}
          </span>
        )}
      </header>

      <nav className="tabs" role="tablist" aria-label="Tools">
        {(
          [
            ["map", "Map editor", "rooms, actors and drops"],
            ["tables", "Game data", "saves, gate, chests, drops, every table"],
            ["packs", "Packs", "your own content packs"],
            ["mods", "Mods", "packs in the game folder"],
            ["textures", "Textures", "art, one file each"],
            ["scripts", "Scripts", "hook mods and scripts"],
            ["changes", "Changes", "the layout beside its file"],
            ["seeds", "Seeds", "pick, see, keep"],
          ] as const
        ).map(([id, title, note]) => (
          <button
            key={id}
            role="tab"
            aria-selected={tab === id}
            className={`tab${tab === id ? " is-active" : ""}`}
            data-tab={id}
            onClick={() => {
              setTab(id);
              setNotice(null);
            }}
          >
            <span className="tab__title">{title}</span>
            <span className="tab__note">{note}</span>
          </button>
        ))}
      </nav>

      {tab === "changes" && <ChangesPage onNotice={setNotice} onChanged={refreshState} />}
      {tab === "seeds" && <SeedsPage onNotice={setNotice} onOpenMap={() => setTab("map")} refresh={refreshState} />}
      {tab === "tables" && <TablesPage onNotice={setNotice} />}
      {tab === "mods" && <ModsPage onNotice={setNotice} />}
      {(tab === "packs" || tab === "textures" || tab === "scripts") && (
        <ContentPage shelf={tab} onNotice={setNotice} />
      )}

      <div className={`main${tab === "map" ? "" : " is-hidden"}`}>
        <aside className="panel panel--scroll">
          <div className="panel__head">
            <span className="panel__title">Layouts</span>
            <button
              className="btn btn--ghost btn--sm"
              disabled={busy || !state?.game}
              onClick={() => {
                void (async () => {
                  try {
                    const list = await api.maps();
                    setMaps(list.maps);
                  } catch (error) {
                    setNotice({ kind: "error", text: describe(error) });
                  }
                })();
              }}
            >
              Refresh
            </button>
          </div>

          <div className="list">
            {maps.length === 0 && <div className="note">Connect a game folder to list its layouts.</div>}

            {maps.map((map) => (
              <button
                key={map.name}
                className={`map-row${map.name === layoutName ? " is-active" : ""}`}
                data-map-row={map.name}
                onClick={() => void open(map.name)}
                disabled={busy}
              >
                <span>
                  <span className="map-row__name">{map.name}</span>
                  <br />
                  <span className="map-row__meta">
                    {map.rooms} rooms · {map.saveRooms} save
                  </span>
                </span>
                <CountBadge errors={map.errors} warnings={map.warnings} />
              </button>
            ))}
          </div>

          {layout && (
            <div className="legend">
              <span className="panel__title">Areas in this layout</span>
              {layout.areas.map((area) => (
                <div className="legend__row" key={area.code}>
                  <span className="swatch" style={{ background: area.hex }} />
                  <span className="legend__code">{area.code}</span>
                  <span className="legend__count">{area.rooms}</span>
                </div>
              ))}
            </div>
          )}
        </aside>

        <section className="panel panel--map">
          {layout ? (
            <>
              <MapView
                rooms={layout.roomList}
                selected={selected}
                onSelect={setSelected}
                art={artByRoom}
                showArt={showArt}
                showActors={showActors}
                onVisible={onVisible}
                placing={placeMode || moveMode}
                onPlace={onMapPlace}
              />

              <div className="map__overlay">
                <div className="map__title">
                  {layout.name}
                  {layout.dirty && <span className="dirty-dot" title="Edited, not written" />}
                </div>
                <div className="map__sub">
                  {layout.rooms} rooms · {layout.saveRooms} save rooms · {counts.errors} errors · {counts.warnings} warnings
                </div>

                <div className="map__switches">
                  <label className="switch">
                    <input type="checkbox" checked={showActors} onChange={(event) => setShowActors(event.target.checked)} />
                    <span>Actors</span>
                  </label>
                  <label className="switch">
                    <input type="checkbox" checked={showArt} onChange={(event) => setShowArt(event.target.checked)} />
                    <span>Room art</span>
                  </label>
                </div>
              </div>

              <div className="map__actions">
                <button
                  className="icon-btn"
                  title={history?.undoLabel ? `Undo: ${history.undoLabel} (Ctrl+Z)` : "Nothing to undo"}
                  aria-label="Undo"
                  disabled={busy || !history?.canUndo}
                  onClick={undo}
                >
                  ↶
                </button>
                <button
                  className="icon-btn"
                  title={history?.redoLabel ? `Redo: ${history.redoLabel} (Ctrl+Y)` : "Nothing to redo"}
                  aria-label="Redo"
                  disabled={busy || !history?.canRedo}
                  onClick={redo}
                >
                  ↷
                </button>
                <span className="map__actions__split" />
                <button className="btn btn--sm btn--ghost" onClick={() => void compare()} disabled={busy}>
                  Compare with disk
                </button>
              </div>
            </>
          ) : (
            <div className="empty">
              <div className="empty__card">
                <h2>Open a castle layout</h2>
                <p>
                  Put your game folder above and press Connect. The page lists the files in <code>Maps</code>, draws a layout,
                  and shows what the validator finds.
                </p>
                <p>For example: <code>C:\Games\CVR</code></p>
              </div>
            </div>
          )}
        </section>

        <aside className="panel panel--scroll">
          <div className="section">
            <div className="section__title">
              <span>Room</span>
              {layout && (
                <button className="btn btn--ghost btn--sm" onClick={revert} disabled={busy || !layout.dirty}>
                  Reload from disk
                </button>
              )}
            </div>

            {room ? (
              <>
                <div className="room-head">
                  <span className="room-name">{room.name}</span>
                  <span className="pill" style={{ color: room.hex, borderColor: room.hex }}>
                    {room.area}
                  </span>
                  <span className="pill">{room.type}</span>
                </div>

                <dl className="kv">
                  <dt>cell</dt>
                  <dd>
                    {room.x}, {room.z}
                  </dd>
                  <dt>size</dt>
                  <dd>
                    {room.width} × {room.height}
                  </dd>
                  <dt>music</dt>
                  <dd>{room.music}</dd>
                  <dt>save</dt>
                  <dd>{room.save ? "yes" : "no"}</dd>
                </dl>

                <div className="field-row">
                  <label htmlFor="move-x">x</label>
                  <input
                    id="move-x"
                    type="number"
                    value={pos.x}
                    onChange={(event) => setPos({ ...pos, x: Number(event.target.value) })}
                  />
                  <label htmlFor="move-z">z</label>
                  <input
                    id="move-z"
                    type="number"
                    value={pos.z}
                    onChange={(event) => setPos({ ...pos, z: Number(event.target.value) })}
                  />
                  <button className="btn btn--primary btn--sm" onClick={move} disabled={busy}>
                    Move
                  </button>
                </div>

                <div className="field-row">
                  <button className="btn btn--sm" onClick={() => toggleSave(room)} disabled={busy}>
                    {room.save ? "Clear save flag" : "Set save flag"}
                  </button>
                  <button className="btn btn--sm" onClick={() => duplicate(room)} disabled={busy} title="Copy this room beside itself (Ctrl+D)">
                    Duplicate
                  </button>
                  <button className="btn btn--danger btn--sm" onClick={() => remove(room)} disabled={busy} title="Remove this room (Delete)">
                    Remove
                  </button>
                </div>

                <div className="hint">
                  Arrows move the room · Ctrl+Z undo · Ctrl+Y redo · Delete removes · Ctrl+D duplicates
                </div>

                {room.findings.length > 0 && (
                  <div className="findings">
                    {room.findings.map((finding, index) => (
                      <div className={`finding finding--${finding.level}`} key={`${finding.code}-${index}`}>
                        <span className="finding__level">{finding.level}</span>
                        <span className="finding__body">
                          <span className="finding__code">{finding.code}</span>
                          <br />
                          {finding.message}
                        </span>
                      </div>
                    ))}
                  </div>
                )}
              </>
            ) : (
              <div className="note">Select a room on the map, or in the findings list.</div>
            )}
          </div>

          {room && (
            <div className="section">
              <div className="section__title">
                <span>Room package</span>
                <span className="mono">{room.name}.umap</span>
              </div>

              <div className="field-row">
                <button className="btn btn--sm" onClick={() => void listActors(room)} disabled={busy}>
                  List actors
                </button>
                <button className="btn btn--sm" onClick={() => void checkRoom(room)} disabled={busy}>
                  Check write
                </button>
              </div>

              {actors && (
                <div className="field-row">
                  <label htmlFor="actor-name">actor</label>
                  <select
                    id="actor-name"
                    value={actorName}
                    onChange={(event) => {
                      setActorName(event.target.value);
                      setProperties(null);
                      setWrittenProps({});
                      const picked = actors.actors.find((actor) => actor.name === event.target.value);
                      if (picked) setActorPlace({ x: Math.round(picked.x), y: Math.round(picked.y), z: Math.round(picked.z) });
                    }}
                  >
                    <option value="">pick one</option>
                    {actors.actors.map((actor) => (
                      <option key={actor.name} value={actor.name}>
                        {actor.name}
                      </option>
                    ))}
                  </select>
                </div>
              )}

              {actors && actorName && (
                <div className="field-row">
                  <label>click the map to</label>
                  <span className="mono" title="A click needs the size that comes with room art">
                    {clickPlace ? "a click is ready" : "a click waits for art"}
                  </span>
                  <button
                    className={placeMode ? "btn btn--primary btn--sm" : "btn btn--sm"}
                    title={clickPlace ? "Arm the click: pick a room on the map" : "A click needs the room's size, and the size comes with room art"}
                    onClick={() => {
                      setPlaceMode(!placeMode);
                      setMoveMode(false);
                    }}
                    disabled={busy || !clickPlace}
                  >
                    Place a copy
                  </button>
                  <button
                    className={moveMode ? "btn btn--primary btn--sm" : "btn btn--sm"}
                    onClick={() => {
                      setMoveMode(!moveMode);
                      setPlaceMode(false);
                    }}
                    disabled={busy}
                  >
                    Move the picked one
                  </button>
                </div>
              )}

              {actors && actorName && !clickPlace && (
                <div className="hint">
                  A click needs the room's size, and the size comes with room art. The game keeps its image decoder inside its
                  own executable, so this build draws no room art and the two click buttons stay off. <strong>Copy actor</strong> below
                  writes a copy at a place you type, and that works today.
                </div>
              )}

              {actors && actorName && (
                <div className="field-row">
                  <button className="btn btn--sm" onClick={() => room && void loadProperties(room, actorName)} disabled={busy}>
                    Properties
                  </button>
                  {properties && (
                    <span className="mono">
                      {properties.rows.length} rows · {properties.editable} editable · {properties.milliseconds} ms
                    </span>
                  )}
                </div>
              )}

              {properties && room && (
                <div className="props" data-props={properties.rows.length} data-actor={properties.actor}>
                  {["actor", "root"].map((owner) => {
                    const rows = properties.rows.filter((row) => row.owner === owner);
                    if (rows.length === 0) return null;

                    return (
                      <div className="props__group" key={owner}>
                        <div className="props__title">{owner === "actor" ? "The actor" : "Its root part"}</div>
                        {rows.map((row) => (
                          <div className={row.editable ? "prop" : "prop prop--read"} key={row.path} data-prop={row.path}>
                            <span className="prop__label">{row.label}</span>
                            <span className="prop__name mono" title={row.kind}>
                              {row.name}
                              {row.part ? `.${row.part}` : ""}
                            </span>
                            {row.editable ? (
                              <input
                                className="prop__value"
                                value={propDraft[row.path] ?? row.value}
                                onChange={(event) => setPropDraft({ ...propDraft, [row.path]: event.target.value })}
                              />
                            ) : (
                              <span className="prop__value prop__value--read">{row.value || row.kind}</span>
                            )}
                            {row.editable && (
                              <button className="btn btn--sm" onClick={() => void setProperty(room, row)} disabled={busy}>
                                Set
                              </button>
                            )}
                            {writtenProps[row.path] !== undefined && <span className="prop__written">in the copy</span>}
                          </div>
                        ))}
                      </div>
                    );
                  })}

                  <div className="hint">
                    Read from the room map, with the name the game has and a plain label beside it. A value marked read only is shown and not
                    written. Set writes a copy in the toolkit's edits folder; the install button puts that copy in the game.
                  </div>
                </div>
              )}

              {actors && (
                <div className="field-row">
                  <label htmlFor="actor-x">place</label>
                  <input id="actor-x" type="number" value={actorPlace.x} onChange={(event) => setActorPlace({ ...actorPlace, x: Number(event.target.value) })} />
                  <input id="actor-y" type="number" value={actorPlace.y} onChange={(event) => setActorPlace({ ...actorPlace, y: Number(event.target.value) })} />
                  <input id="actor-z" type="number" value={actorPlace.z} onChange={(event) => setActorPlace({ ...actorPlace, z: Number(event.target.value) })} />
                  <button className="btn btn--sm" onClick={() => void editRoom("move")} disabled={busy || !actorName}>
                    Move actor
                  </button>
                </div>
              )}

              {actors && (
                <div className="field-row">
                  <label htmlFor="actor-dz">copy by Z</label>
                  <input id="actor-dz" type="number" value={actorDz} onChange={(event) => setActorDz(Number(event.target.value))} />
                  <button className="btn btn--sm" onClick={() => void editRoom("duplicate")} disabled={busy || !actorName}>
                    Copy actor
                  </button>
                  <button className="btn btn--sm" onClick={() => void editRoom("delete")} disabled={busy || !actorName}>
                    Delete actor
                  </button>
                </div>
              )}

              {actors && (
                <div className="field-row">
                  <button className="btn btn--sm" onClick={() => void installRoom()} disabled={busy || !roomEdit}>
                    Install the edited copy in the game
                  </button>
                </div>
              )}

              {roomEdit && (
                <div className="note note--ok" data-room-edit={roomEdit.kind}>
                  <div>{roomEdit.change}</div>
                  <div className="mono">
                    {roomEdit.bytesBefore} → {roomEdit.bytesAfter} bytes · {roomEdit.changedBytes} changed · {roomEdit.added} added · {roomEdit.removed} removed
                  </div>
                  <div className="mono">
                    sha256 {roomEdit.sha256Before.slice(0, 12)} → {roomEdit.sha256After.slice(0, 12)} · copy {roomEdit.output}
                  </div>
                </div>
              )}

              {roomInstalled && (
                <div className="note note--ok" data-room-installed={roomInstalled.room}>
                  <div>{roomInstalled.target} ({roomInstalled.bytes} bytes)</div>
                  <div className="mono">{roomInstalled.backup ? `the package there is kept as ${roomInstalled.backup}` : "there was no package to keep"}</div>
                </div>
              )}

              {actors && (
                <div className="note note--actors" data-actors={String(actors.actors.length)}>
                  <div>
                    {actors.actors.length} actors in {actors.bytes} bytes, read in {actors.milliseconds} ms
                  </div>
                  <div className="mono" style={{ whiteSpace: "pre-wrap" }}>
                    {actors.kinds.map((kind) => `${kind.kind} ${kind.count}`).join(" · ")}
                  </div>
                  <div className="mono" style={{ whiteSpace: "pre-wrap" }}>
                    {actors.actors
                      .slice(0, 6)
                      .map((actor) => `${actor.class} ${actor.name} at (${Math.round(actor.x)}, ${Math.round(actor.y)}, ${Math.round(actor.z)})`)
                      .join("\n")}
                    {actors.actors.length > 6 ? `\n… ${actors.actors.length - 6} more in the list above` : ""}
                  </div>
                </div>
              )}

              {roomCheck && (
                <div className="note" data-check={roomCheck.sameBytes ? "same" : "different"}>
                  <div>
                    {roomCheck.sameBytes ? "Every byte survived" : "The bytes changed"} ·{" "}
                    {roomCheck.sameActors ? "same actors" : "actors changed"} · {roomCheck.actors} actors
                  </div>
                  <div className="mono">
                    read {roomCheck.readMilliseconds} ms, write {roomCheck.writeMilliseconds} ms · copy {roomCheck.copy}
                  </div>
                </div>
              )}

              <div className="note">
                Reads the room map with the package reader. Move, copy and delete write a copy in the toolkit's edits folder; only the install
                button writes in the game folder, and it keeps the package that was there as .bak.
              </div>
            </div>
          )}

          <div className="section" data-drops="true">
            <div className="section__title">
              <span>Drops</span>
              {drops && <span className="mono">{drops.tables.length} tables</span>}
            </div>

            <div className="field-row">
              <button className="btn btn--sm" onClick={() => void loadDrops()} disabled={busy}>
                Read the drop tables
              </button>
              <span className="mono">Content/DataTable</span>
            </div>

            {drops &&
              drops.tables.map((table) => (
                <div className="drop-table" key={table.table} data-drop-table={table.table}>
                  <div className="drop-table__title">
                    {table.title} · {table.rows?.length ?? 0} rows · {table.rowStruct}
                  </div>

                  {table.error && <div className="note note--error">{table.error}</div>}

                  {(table.rows ?? []).map((row) => (
                    <div className="drop-row" key={row.name} data-drop-row={row.name}>
                      <span className="drop-row__name">{row.name}</span>
                      <span className="drop-row__fields">
                        {row.fields.map((field) => {
                          const key = `${table.table}.${row.name}.${field.name}`;

                          return (
                            <span className="drop-field" key={field.column}>
                              <span className="drop-field__name mono">{field.name}</span>
                              {field.editable ? (
                                <>
                                  <input
                                    className="drop-field__value"
                                    value={dropDraft[key] ?? field.value}
                                    onChange={(event) => setDropDraft({ ...dropDraft, [key]: event.target.value })}
                                  />
                                  <button
                                    className="btn btn--sm"
                                    onClick={() => void saveDrop(table.table, row.name, field.name)}
                                    disabled={busy}
                                  >
                                    Set
                                  </button>
                                </>
                              ) : (
                                <span className="drop-field__read mono">{field.value || field.kind}</span>
                              )}
                            </span>
                          );
                        })}
                      </span>
                    </div>
                  ))}
                </div>
              ))}

            {lastDrop && (
              <div className="note note--ok" data-drop-written={lastDrop.row}>
                <div>{lastDrop.summary}</div>
                <div className="mono">
                  {lastDrop.rowsBefore} rows · {lastDrop.bytesBefore} → {lastDrop.bytesAfter} bytes · other rows unchanged {String(lastDrop.sameRows)}
                </div>
                <div className="mono">copy {lastDrop.output}</div>
              </div>
            )}

            <div className="note">
              A row is an item: <b>Potion</b> in the enemy table, <b>HeartSmall</b> in the candle table. A column keeps a build suffix in the
              package, so <b>DropRatio_3_D4…</b> shows as <b>DropRatio</b>. A set writes a copy in the toolkit's edits folder, and the tables have
              no install button yet: a copy is not put in the game from the page.
            </div>
          </div>

          <div className="section" data-room-art="true">
            <div className="section__title">
              <span>Room art</span>
              {roomArt && (
                <span className="mono">
                  {roomArt.cache.entries} rooms · {(roomArt.cache.bytes / 1024).toFixed(1)} kB
                </span>
              )}
            </div>

            {!showArt && !showActors ? (
              <div className="note">Turn on <b>Actors</b> or <b>Room art</b> on the map to read the rooms in view.</div>
            ) : artError ? (
              <div className="note note--error">{artError}</div>
            ) : !roomArt ? (
              <div className="note">Reading the rooms in view…</div>
            ) : (
              <>
                {room && artByRoom[room.name] && (
                  <div className="art-room" data-art-room={room.name}>
                    <div className="mono">
                      {room.name}: {(artByRoom[room.name].actors ?? []).length} actors · read in {artByRoom[room.name].milliseconds} ms
                      {artByRoom[room.name].cached ? " · from the cache" : " · first read"}
                    </div>

                    {artByRoom[room.name].error && <div className="note note--error">{artByRoom[room.name].error}</div>}

                    <div className="art-layers">
                      {(artByRoom[room.name].layers ?? []).map((layer) => (
                        <div className={layer.status === "ready" ? "art-layer art-layer--ready" : "art-layer"} key={layer.name} data-art-status={layer.status}>
                          <span className="art-layer__name">{layer.name}</span>
                          <span className="art-layer__text">
                            {layer.status === "ready"
                              ? `${layer.width} × ${layer.height} · ${(layer.bytes / 1024).toFixed(0)} kB`
                              : `cannot show — ${layer.reason}`}
                          </span>
                        </div>
                      ))}
                    </div>

                    {!artByRoom[room.name].layers.some((layer) => layer.status === "ready") && (
                      <div className="note">No layer of this room could be decoded. Nothing is drawn for it, and no art is guessed.</div>
                    )}

                    <div className="art-sprites" data-art-sprites={String((artByRoom[room.name].sprites ?? []).filter((sprite) => sprite.image).length)}>
                      <div className="mono">
                        actor images: {(artByRoom[room.name].sprites ?? []).filter((sprite) => sprite.image).length} of{" "}
                        {(artByRoom[room.name].sprites ?? []).length} classes
                      </div>

                      {(artByRoom[room.name].sprites ?? []).map((sprite) => (
                        <div className={sprite.image ? "art-layer art-layer--ready" : "art-layer"} key={sprite.class} data-sprite-status={sprite.image ? "ready" : "none"}>
                          <span className="art-layer__name">{sprite.class}</span>
                          <span className="art-layer__text">
                            {sprite.image
                              ? `${sprite.width} × ${sprite.height} · ${sprite.texture}`
                              : `no image — ${sprite.reason}`}
                          </span>
                          {sprite.image && (
                            <img
                              className="art-sprite"
                              data-sprite-image={sprite.class}
                              src={`data:image/png;base64,${sprite.image}`}
                              alt={`${sprite.class} at ${sprite.width} × ${sprite.height}`}
                              style={{ width: `${Math.min(96, Math.max(24, sprite.width * 3))}px`, height: `${Math.min(160, Math.max(24, sprite.height * 3))}px` }}
                            />
                          )}
                        </div>
                      ))}
                    </div>
                  </div>
                )}

                <div className="note" data-art-cache={String(roomArt.cache.entries)}>
                  {roomArt.rooms.length} rooms in this answer, {roomArt.milliseconds} ms for the whole answer · cache holds{" "}
                  {(roomArt.cache.bytes / 1024).toFixed(1)} kB for {roomArt.cache.entries} room(s).
                  Actors sit at their own x and z, scaled into the room rectangle.
                </div>
              </>
            )}
          </div>

          {diff && (
            <div className="section">
              <div className="section__title">
                <span>Differences</span>
                <button className="btn btn--ghost btn--sm" onClick={() => setDiff(null)} aria-label="Close the difference list">
                  Close
                </button>
              </div>

              <div className={diff.total === 0 ? "note note--ok" : "note"}>
                {diff.total === 0
                  ? "This layout matches the file on disk."
                  : `${diff.total} difference(s) against ${fileName(diff.against)}`}
              </div>

              {diff.changes.length > 0 && (
                <div className="diff">
                  {diff.changes.map((change, index) => (
                    <button
                      key={`${change.kind}-${change.room}-${index}`}
                      className={`diff__row diff__row--${change.kind}`}
                      onClick={() => setSelected(change.room)}
                    >
                      <span className="diff__kind">{change.kind}</span>
                      <span className="diff__text">{change.text}</span>
                    </button>
                  ))}
                </div>
              )}
            </div>
          )}

          <div className="section">
            <div className="section__title">
              <span>Findings</span>
              <CountBadge errors={counts.errors} warnings={counts.warnings} />
            </div>

            {!layout ? (
              <div className="note">Open a layout first.</div>
            ) : layout.findings.length === 0 ? (
              <div className="note note--ok">No findings. This layout is clean.</div>
            ) : (
              <div className="findings">
                {layout.findings.map((finding, index) => (
                  <button
                    key={`${finding.code}-${finding.room}-${index}`}
                    className={`finding finding--${finding.level}`}
                    onClick={() => {
                      if (finding.room) setSelected(finding.room);
                    }}
                  >
                    <span className="finding__level">{finding.level}</span>
                    <span className="finding__body">
                      <span className="finding__room">{finding.room || "layout"}</span>{" "}
                      <span className="finding__code">{finding.code}</span>
                      <br />
                      {finding.message}
                    </span>
                  </button>
                ))}
              </div>
            )}
          </div>

          <div className="section" data-seed="true">
            <div className="section__title">Seed</div>

            <div className="field-row">
              <label htmlFor="seed-text">seed text</label>
              <input id="seed-text" type="text" value={seedText} spellCheck={false} onChange={(event) => setSeedText(event.target.value)} />
              <button className="btn btn--sm" onClick={() => void askSeed()} disabled={busy}>
                What would the game pick?
              </button>
            </div>

            {seedPick && (
              <div className="note" data-seed-pick={seedPick.file}>
                <div>
                  seed number <b>{seedPick.seed}</b> · one draw gives index <b>{seedPick.index}</b> · the game would pick <b>{seedPick.file}</b>
                </div>
                <div className="mono">pool, in the order the folder reader gave it ({seedPick.folder}):</div>
                <div className="mono" style={{ whiteSpace: "pre-wrap" }}>
                  {seedPick.pool.map((name, index) => `${index === seedPick.index ? ">" : " "} ${index}. ${name}`).join("\n")}
                </div>
                <div className="note" data-seed-note="unproven">
                  {seedPick.note}
                </div>
              </div>
            )}

            <div className="field-row">
              <button className="btn btn--sm" onClick={() => void openSeed()} disabled={busy || !seedPick}>
                Open the picked layout
              </button>
            </div>

            <div className="field-row">
              <label htmlFor="seed-save">save file</label>
              <input
                id="seed-save"
                type="text"
                value={seedSavePath}
                spellCheck={false}
                placeholder="C:/…/Data0.sav"
                onChange={(event) => setSeedSavePath(event.target.value)}
              />
              <button className="btn btn--sm" onClick={() => void compareSeed()} disabled={busy || seedSavePath.trim().length === 0}>
                Compare with a save
              </button>
            </div>

            {seedCompare && (
              <div className="note" data-seed-compare={seedCompare.matches === null ? "unknown" : seedCompare.matches ? "same" : "different"}>
                <div>{seedCompare.save.message}</div>
                <div>{seedCompare.answer}</div>
              </div>
            )}

            <div className="note">
              Follows the game's rule as it was read from the randomizer: MD5 of the seed text, one draw of the engine stream, one index into
              the layouts in Maps. The file order from disk is unproven, and one game run with a known seed confirms it.
            </div>
          </div>

          <div className="section" data-new-map="true">
            <div className="section__title">New map</div>

            <div className="field-row">
              <label htmlFor="new-name">file name</label>
              <input
                id="new-name"
                type="text"
                value={newName}
                spellCheck={false}
                onChange={(event) => setNewName(event.target.value)}
              />
              <button className="btn btn--primary btn--sm" onClick={newMap} disabled={busy || newName.trim().length === 0}>
                Make a new map
              </button>
            </div>

            <div className="note">
              A new map starts with no rooms. A name that is already in the game's Maps folder is refused, so a shipped file is
              never replaced. Add a start room first: STR, one cell, one door.
            </div>
          </div>

          <div className="section">
            <div className="section__title">Add a room</div>

            <div className="field-row">
              <label htmlFor="room-width">size</label>
              <input
                id="room-width"
                type="number"
                min={1}
                value={roomWidth}
                onChange={(event) => setRoomWidth(Math.max(1, Number(event.target.value)))}
              />
              <input
                id="room-height"
                type="number"
                min={1}
                value={roomHeight}
                onChange={(event) => setRoomHeight(Math.max(1, Number(event.target.value)))}
              />
              <label htmlFor="door-side">door</label>
              <select id="door-side" value={doorSide} onChange={(event) => setDoorSide(event.target.value)}>
                <option value="left">left</option>
                <option value="right">right</option>
                <option value="up">up</option>
                <option value="down">down</option>
              </select>
            </div>

            <div className="field-row">
              <select id="add-area" value={addArea} onChange={(event) => setAddArea(event.target.value)} disabled={!layout || busy}>
                {(state?.areas ?? []).map((area) => (
                  <option key={area.code} value={area.code}>
                    {area.code} {area.shipped ? `· ${area.rooms} rooms` : "· reserved"}
                  </option>
                ))}
              </select>
              <label htmlFor="add-x">x</label>
              <input
                id="add-x"
                type="number"
                value={addPos.x}
                onChange={(event) => setAddPos({ ...addPos, x: Number(event.target.value) })}
              />
              <label htmlFor="add-z">z</label>
              <input
                id="add-z"
                type="number"
                value={addPos.z}
                onChange={(event) => setAddPos({ ...addPos, z: Number(event.target.value) })}
              />
            </div>

            <div className="field-row">
              <button className="btn btn--sm" onClick={add} disabled={!layout || busy}>
                Add room
              </button>
              <button className="btn btn--sm" onClick={() => room && pair(room)} disabled={!room || busy} title="Put a room beside the selected room, with the doors meeting">
                Pair beside {room?.name ?? "a room"}
              </button>
            </div>

            <label className="check">
              <input type="checkbox" checked={pairContinue} onChange={(event) => setPairContinue(event.target.checked)} />
              Leave a door for the next room
            </label>
            <div className="note">
              The name is the area code and the first free number, as the Map Builder does it. A paired room is placed so one of its
              doors meets a door of the room selected, so no door faces nothing.
            </div>
          </div>

          <div className="section">
            <div className="section__title">Write the layout</div>

            <input
              type="text"
              value={writePath}
              spellCheck={false}
              disabled={!layout || busy}
              onChange={(event) => setWritePath(event.target.value)}
            />

            <label className="check">
              <input type="checkbox" checked={force} onChange={(event) => setForce(event.target.checked)} />
              Write even when the layout has errors
            </label>

            <button className="btn btn--primary" onClick={() => void write()} disabled={!layout || busy}>
              Write .cvr
            </button>

            {lastWrite && (
              <div className="note note--ok">
                {lastWrite.bytes} bytes · sha256 {lastWrite.sha256.slice(0, 16)}…
                <div className="mono">{lastWrite.path}</div>
                {lastWrite.backup && <div className="mono">kept {lastWrite.backup.path}</div>}
                {lastWrite.writtenIntoGameFolder && <div>This file is inside the game's Maps folder.</div>}
              </div>
            )}

            <div className="note">Nothing is written until you press this button. An existing file is kept as .bak.</div>
          </div>

          <div className="section" data-install-section>
            <div className="section__title">Install in the game</div>

            {state?.game ? (
              <>
                <div className="note mono">game folder · {state.game}</div>

                <label className="field-label" htmlFor="install-name">File name in Maps</label>
                <input
                  id="install-name"
                  type="text"
                  value={installName}
                  spellCheck={false}
                  disabled={!layout || busy}
                  onChange={(event) => setInstallName(event.target.value)}
                />

                <label className="check">
                  <input type="checkbox" checked={force} onChange={(event) => setForce(event.target.checked)} />
                  Install even when the layout has errors
                </label>

                <button className="btn btn--primary" onClick={() => void install()} disabled={!layout || busy}>
                  Write and install {installName || "the layout"}
                </button>

                {lastInstall && (
                  <div className="note note--ok" data-install-result={lastInstall.unchanged ? "unchanged" : "changed"}>
                    <div>{lastInstall.summary}</div>
                    <div className="mono">{lastInstall.maps}</div>
                    {lastInstall.changes.map((change) => (
                      <div className="mono" key={change.path}>
                        {change.action} {fileName(change.path)} · {change.bytes} B · sha256 {change.sha256.slice(0, 12)}…
                      </div>
                    ))}
                  </div>
                )}

                {lastInstall && (
                  <div className="note" data-playtest="steps">
                    <strong>To see it in the game</strong>
                    <ol className="steps">
                      <li>Start the game.</li>
                      <li>Choose New Game. To keep your save, choose Continue and go to the castle map.</li>
                      <li>Open the castle map and look at the cell where the room is now.</li>
                      <li>The room is on the new cell, and its old cell is empty.</li>
                      <li>Walk into the room. The room loads as it did before.</li>
                    </ol>
                    <strong>Send back</strong>
                    <ol className="steps">
                      <li>A screenshot of the castle map.</li>
                      <li>What happened when you walked into the room.</li>
                      <li>The save files from the game's SaveGame folder.</li>
                      <li>The file names in Maps, as this page lists them below.</li>
                      <li>The seed text, if the game shows one when you start a randomized run.</li>
                    </ol>
                    <div>The same sitting can answer the seed rule and O1 and O2. Do the playtest first; the rest are short runs with another file in Maps. The steps are in docs/RUNNING.md, section 6.</div>
                  </div>
                )}

                <div className="note">This writes into the game folder. Nothing goes there until you press the button above. A file that is there is kept as .bak.</div>
              </>
            ) : (
              <div className="note">Connect a game folder to install the layout into it.</div>
            )}
          </div>

          <div className="section" data-mods-section>
            <div className="section__title">
              <span>Mods</span>
              {mods && (
                <span className="mono" data-mod-count={mods.mods.length}>
                  {mods.mods.length} installed
                </span>
              )}
            </div>

            {!state?.game ? (
              <div className="note">Connect a game folder to list and install mods.</div>
            ) : (
              <>
                <div className={mods?.shipped ? "note note--ok" : "note"} data-mods-folder={mods?.kind ?? "unknown"}>
                  mods go into {state.game}
                  {mods?.kind === "shipped" && <div>This is the shipped build: the folder the game reads when it runs.</div>}
                  {mods?.kind === "source" && <div>This is the source project, not the build the game runs.</div>}
                </div>

                {mods && mods.mods.length === 0 && <div className="note" data-mods-empty="true">No mod is installed in this folder.</div>}

                {mods && mods.mods.length > 0 && (
                  <div className="mods">
                    {mods.mods.map((mod) => (
                      <div className="mod-row" key={mod.name} data-mod-row={mod.name}>
                        <div className="mod-row__head">
                          <strong data-mod-title>{mod.name}</strong>
                          <span className="mono">{mod.version}</span>
                        </div>
                        <div className="mono">{mod.author || "no author"} · {mod.files} file{mod.files === 1 ? "" : "s"} · load order {mod.loadOrder}</div>
                        <div className="mod-row__actions">
                          <button className="btn btn--ghost btn--sm" onClick={() => void undoMod(mod.name)} disabled={busy}>
                            Undo {mod.name}
                          </button>
                          <button className="btn btn--danger btn--sm" onClick={() => void uninstallMod(mod.name)} disabled={busy}>
                            Remove {mod.name}
                          </button>
                        </div>
                      </div>
                    ))}
                  </div>
                )}

                {lastUndo && (
                  <div className="note note--ok" data-mod-undo={lastUndo.name}>
                    <div>{lastUndo.summary}</div>
                    <div className="mono">
                      {lastUndo.restored} put back · {lastUndo.removed} taken away · {lastUndo.filesBefore} file(s), {lastUndo.bytesBefore} bytes
                      before; {lastUndo.filesAfter} file(s), {lastUndo.bytesAfter} bytes after
                    </div>
                    <div className="mono">A second install does not replace the game's own file, so an undo always goes back to what the game shipped with.</div>
                  </div>
                )}

                <label className="field-label" htmlFor="mod-folder">Mod folder (with mod.json)</label>
                <input
                  id="mod-folder"
                  type="text"
                  value={modFolder}
                  spellCheck={false}
                  placeholder="C:\\work\\my-mod"
                  onChange={(event) => setModFolder(event.target.value)}
                />

                <button className="btn btn--sm" onClick={() => void packMod()} disabled={busy || modFolder.trim().length === 0}>
                  Pack
                </button>

                <label className="field-label" htmlFor="mod-archive">Archive (.cvrmod)</label>
                <input
                  id="mod-archive"
                  type="text"
                  value={modArchive}
                  spellCheck={false}
                  placeholder="C:\\work\\my-mod.cvrmod"
                  onChange={(event) => setModArchive(event.target.value)}
                />

                <div className="field-row">
                  <button className="btn btn--sm" onClick={() => void verifyMod()} disabled={busy || modArchive.trim().length === 0}>
                    Verify
                  </button>
                  <button className="btn btn--primary btn--sm" onClick={() => void installMod()} disabled={busy || modArchive.trim().length === 0}>
                    Install
                  </button>
                </div>

                <label className="check">
                  <input type="checkbox" checked={modForce} onChange={(event) => setModForce(event.target.checked)} />
                  Replace a mod that is already installed
                </label>

                {modCheck && (
                  <div className={modCheck.ok ? "note note--ok" : "note note--error"} data-mod-check={modCheck.ok ? "ok" : "bad"}>
                    <div>
                      {modCheck.manifest.name} {modCheck.manifest.version}: {modCheck.files} file(s), {modCheck.bad} bad · {modCheck.milliseconds} ms
                    </div>
                    {modCheck.entries.map((entry) => (
                      <div className="mono" key={entry.path}>
                        {entry.status} {entry.path} · {entry.bytes} B
                      </div>
                    ))}
                  </div>
                )}

                {lastMod && "archive" in lastMod && (
                  <div className="note note--ok" data-mod-pack={lastMod.manifest.name}>
                    <div>{lastMod.summary}</div>
                    <div className="mono">{lastMod.archive}</div>
                    <div className="mono">sha256 {lastMod.sha256.slice(0, 16)}… · {lastMod.milliseconds} ms</div>
                  </div>
                )}

                <div className="note">
                  This build installs layout mods only: a .cvr under Maps. A path outside Maps, a path with .., and a file
                  that is not a layout are refused. Rooms, sprites, items, audio and text wait for the loader.
                </div>

                <div className="section" data-paks-choice="B">
                  <div className="section__title">
                    <span>Install into the game's Content/Paks</span>
                    {pakInstall && <span className="mono" data-pak-name={pakInstall.name}>{pakInstall.name}</span>}
                  </div>

                  <div className="note">
                    A mod goes in as one Unreal pak in <span className="mono">{state.game}\Content\Paks</span>, beside
                    CVR-Windows.pak. The file is called <span className="mono">ZZZ_toolkit-name_P.pak</span>: the name sorts
                    after CVR-Windows.pak, and the <span className="mono">_P</span> marks a patch pak, which the game mounts
                    after the pak it patches. Nothing the game shipped is written over, and CVR-Windows.pak is never
                    rebuilt.
                  </div>

                  <div className="note" data-pak-load="unknown">
                    This build writes the pak with version 11 and the mount point{" "}
                    <span className="mono">../../../</span>, the same as CVR-Windows.pak, and every file in it is stored. The
                    game is <strong>not yet known to load it</strong>. The game's own tables are compressed with Oodle inside its
                    own container, and the game keeps that decoder inside its executable, so this build cannot read them out.
                  </div>

                  <div className="note">
                    To remove it, press Remove. That takes away the one file and nothing else. The file is read back after
                    the write; if it does not hold the same bytes, the install says so and takes it away again.
                  </div>

                  <div className="field-row">
                    <button
                      className="btn btn--primary btn--sm"
                      data-pak-install="true"
                      onClick={() => void installPak()}
                      disabled={busy || modArchive.trim().length === 0}
                    >
                      Install into Content/Paks
                    </button>
                    {pakInstall && (
                      <button
                        className="btn btn--danger btn--sm"
                        data-pak-remove={pakInstall.name}
                        onClick={() => void undoPak(pakInstall.name)}
                        disabled={busy}
                      >
                        Remove {pakInstall.name}
                      </button>
                    )}
                  </div>

                  {pakInstall && (
                    <div className="note note--ok" data-pak-result={pakInstall.name}>
                      <div>{pakInstall.summary}</div>
                      <div className="mono">{pakInstall.path}</div>
                      <div className="mono">
                        pak version {pakInstall.version} · mount {pakInstall.mountPoint} · {pakInstall.entries.length} file(s)
                      </div>
                      {pakInstall.entries.map((entry) => (
                        <div className="mono" key={entry.path}>
                          {entry.path} at {entry.offset} · {entry.bytes} bytes
                        </div>
                      ))}
                      <div className="mono">
                        {pakInstall.bytes} bytes · sha256 {pakInstall.sha256.slice(0, 16)}…
                        {pakInstall.unchanged ? " · nothing was written" : " · read back the same"}
                      </div>
                      <div className="note" data-pak-load="unknown">
                        Not yet known to load, and no run is asked for until the game's own table can be read.
                      </div>
                    </div>
                  )}

                  {pakUndo && (
                    <div className="note note--ok" data-pak-undo={pakUndo.name}>
                      <div>{pakUndo.summary}</div>
                      <div className="mono">
                        {pakUndo.filesBefore} file(s) before · {pakUndo.filesAfter} after · removed {pakUndo.path}
                      </div>
                    </div>
                  )}
                </div>
              </>
            )}
          </div>

          <div className="section">
            <div className="section__title">
              <span>Import and storage</span>
              {layout && (
                <button
                  className="btn btn--ghost btn--sm"
                  onClick={reimport}
                  disabled={busy}
                  title="Read the layout file again and save a new import"
                >
                  Import again
                </button>
              )}
            </div>

            {layout?.import ? (
              <div
                className={layout.import.stale ? "note note--stale" : "note"}
                data-import={layout.import.fromCache ? "cache" : "read"}
              >
                <div>
                  {layout.import.fromCache ? "Read from the saved copy" : "Read from the file"} in {layout.import.milliseconds} ms
                </div>
                {layout.import.why && <div>{layout.import.why}</div>}
                {layout.import.record && (
                  <div className="mono">
                    {fileName(layout.import.record.sourcePath)} · {layout.import.record.sourceBytes} B · sha256{" "}
                    {layout.import.record.sourceSha256.slice(0, 12)}… · toolkit {layout.import.record.toolkitVersion}
                  </div>
                )}
                {layout.import.cachePath.length > 0 && (
                  <div className="mono">saved copy {formatBytes(layout.import.cacheBytes)} · {fileName(layout.import.cachePath)}</div>
                )}
                {layout.import.stale && (
                  <div className="status status--error">
                    {layout.import.staleReason ?? "the saved copy is out of date"}. Press Import again to replace it.
                  </div>
                )}
              </div>
            ) : (
              <div className="note" data-import="none">
                No saved copy of this layout yet.
              </div>
            )}

            <div className="note" data-workspace={state?.workspace ? "true" : "false"}>
              {state?.workspace?.error ? (
                <div className="status status--error">{state.workspace.error}</div>
              ) : (
                <div>
                  Workspace {formatBytes(state?.workspace?.bytes ?? 0)}
                  {state?.workspace?.savedAt ? ` · saved ${clock(state.workspace.savedAt)}` : ""}
                </div>
              )}
              {state?.workspace && <div className="mono">{state.workspace.path}</div>}
              <div>{layout?.seed ? `seed ${layout.seed}` : "No seed text on this layout."}</div>
              <div>
                Kept across a reload: the game folder, the open layout, the edits, the seed text and the index. Not kept: the
                undo history and the plugin state, because the editor plugin arrives in phase 13.
              </div>
            </div>
          </div>
        </aside>
      </div>

      <footer className="footer">
        <span>
          <strong>{layout?.rooms ?? 0}</strong> rooms
        </span>
        <span>
          <strong>{layout?.saveRooms ?? 0}</strong> save rooms
        </span>
        <span className={counts.errors > 0 ? "status status--error" : "status"}>
          {counts.errors} errors
        </span>
        <span className={counts.warnings > 0 ? "status status--error" : "status"}>{counts.warnings} warnings</span>
        <span className="footer__spacer" />
        {notice && <span className={notice.kind === "error" ? "status status--error" : "status status--ok"}>{notice.text}</span>}
        {!notice && <span>127.0.0.1 · local only</span>}
      </footer>
    </div>
  );
}

function CountBadge({ errors, warnings }: { errors: number; warnings: number }) {
  if (errors > 0) {
    return (
      <span className="badge badge--error" data-count={`${errors}/${warnings}`}>
        {errors} error{errors === 1 ? "" : "s"}
      </span>
    );
  }

  if (warnings > 0) {
    return (
      <span className="badge badge--warning" data-count={`${errors}/${warnings}`}>
        {warnings} warning{warnings === 1 ? "" : "s"}
      </span>
    );
  }

  return (
    <span className="badge badge--clean" data-count={`${errors}/${warnings}`}>
      clean
    </span>
  );
}

function Crest() {
  return (
    <svg
      width="26"
      height="26"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.4"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <path d="M4 20V9l3-4v4h3V5l3-2 3 2v4h3V5l3 4v11" />
      <path d="M10 20v-5h4v5" />
    </svg>
  );
}

/** The middle cell of one side of a room, as the door text the API takes. */
function middle(width: number, height: number, side: string): string {
  switch (side) {
    case "left":
      return `0,${Math.floor(height / 2)}`;
    case "up":
      return `${Math.floor(width / 2)},${height - 1}`;
    case "down":
      return `${Math.floor(width / 2)},0`;
    default:
      return `${width - 1},${Math.floor(height / 2)}`;
  }
}

function opposite(side: string): string {
  switch (side) {
    case "left":
      return "right";
    case "right":
      return "left";
    case "up":
      return "down";
    default:
      return "up";
  }
}

function fileName(path: string): string {
  const parts = path.split(/[\\/]/);
  return parts[parts.length - 1] || path;
}

type PageMemory = { selected: string | null; writePath: string };

const memoryKey = "cvr.page.v1";

function readMemory(): PageMemory | null {
  try {
    const text = window.localStorage.getItem(memoryKey);
    if (!text) return null;

    const parsed = JSON.parse(text) as Partial<PageMemory>;

    return {
      selected: typeof parsed.selected === "string" ? parsed.selected : null,
      writePath: typeof parsed.writePath === "string" ? parsed.writePath : "",
    };
  } catch {
    return null;
  }
}

function writeMemory(memory: PageMemory) {
  try {
    window.localStorage.setItem(memoryKey, JSON.stringify(memory));
  } catch {
    // Storage can be off, in a private window or by policy. The page then keeps these in memory only.
  }
}

function formatBytes(bytes: number): string {
  return bytes >= 1024 ? `${(bytes / 1024).toFixed(1)} KB` : `${bytes} B`;
}

function clock(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleTimeString();
}

function describe(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  return error instanceof Error ? error.message : String(error);
}
