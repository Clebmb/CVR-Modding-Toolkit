import type {
  SaveEditState,
  SeedRunsState,
  SaveEditResult,
  ActorPropertyReport,
  AppState,
  ChestsResult,
  LayersResult,
  SoundResult,
  CollisionResult,
  PatrolResult,
  ProgressionResult,
  ItemResult,
  DropPoolResult,
  FlipbookResult,
  TextShowsResult,
  FlagResult,
  CollisionWriteResult,
  StringsResult,
  StringWriteResult,
  SoundWriteResult,
  PlacementsResult,
  PlacementWriteResult,
  StartsResult,
  StartWriteResult,
  LayerWriteResult,
  ChestWriteResult,
  DropWriteResult,
  DropsResult,
  GameTableReport,
  TablesResult,
  TableAddResult,
  TableWriteResult,
  TilesResult,
  TileWriteResult,
  DiffResult,
  GateResult,
  GamesResult,
  ChangesResult,
  InstallResult,
  LibraryChangeResult,
  LibraryItemReport,
  LibraryResult,
  MapsResult,
  ModCheckResult,
  ModInstallResult,
  ModPackResult,
  ModUndoResult,
  RevertRoomResult,
  SeedKeepResult,
  SeedsResult,
  ModsResult,
  ModUninstallResult,
  InstalledPaksResult,
  PakInstallResult,
  PakUndoResult,
  RoomActorsResult,
  RoomEditResult,
  RoomInstallResult,
  SeedPickResult,
  SeedSaveResult,
  RoomArtResult,
  RoomCheckResult,
  SaveFileReport,
  SavesResult,
  WriteResult,
} from "./types";

export class ApiError extends Error {
  constructor(
    readonly code: string,
    message: string,
    readonly status: number,
  ) {
    super(message);
    this.name = "ApiError";
  }
}

async function call<T>(path: string, body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method: body === undefined ? "GET" : "POST",
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  const text = await response.text();
  const payload = text.length > 0 ? JSON.parse(text) : null;

  if (!response.ok) {
    const error = payload?.error;
    throw new ApiError(error?.code ?? "http_error", error?.message ?? `request failed with ${response.status}`, response.status);
  }

  return payload as T;
}

export const api = {
  state: () => call<AppState>("/api/state"),
  maps: () => call<MapsResult>("/api/maps"),
  connect: (folder: string) => call<AppState>("/api/game", { folder }),
  open: (name: string) => call<AppState>("/api/open", { name }),
  move: (room: string, x: number, z: number) => call<AppState>("/api/move", { room, x, z }),
  add: (area: string, x: number, z: number, width?: number, height?: number, doors?: string[]) =>
    call<AppState>("/api/add", { area, x, z, width: width ?? null, height: height ?? null, doors: doors ?? null }),
  newMap: (name: string) => call<AppState>("/api/new", { name }),
  pair: (room: string, side: string, area: string, width?: number, height?: number, doors?: string[]) =>
    call<AppState>("/api/pair", { room, side, area, width: width ?? null, height: height ?? null, doors: doors ?? null }),
  remove: (room: string) => call<AppState>("/api/remove", { room }),
  duplicate: (room: string) => call<AppState>("/api/duplicate", { room }),
  undo: () => call<AppState>("/api/undo", {}),
  redo: () => call<AppState>("/api/redo", {}),
  diff: (path?: string) => call<DiffResult>("/api/diff", { path: path ?? null }),
  setSave: (room: string, save: boolean) => call<AppState>("/api/save", { room, save }),
  revert: () => call<AppState>("/api/revert", {}),
  reimport: () => call<AppState>("/api/reimport", {}),
  write: (path: string, force: boolean) => call<WriteResult>("/api/write", { path, force }),
  roomArt: (rooms: string[]) => call<RoomArtResult>("/api/room/art", { rooms }),
  roomActors: (room: string) => call<RoomActorsResult>("/api/room/actors", { room }),
  roomMove: (room: string, actor: string, x: number, y: number, z: number) =>
    call<RoomEditResult>("/api/room/move", { room, actor, x, y, z }),
  roomDuplicate: (room: string, actor: string, dz: number) =>
    call<RoomEditResult>("/api/room/duplicate", { room, actor, dx: 0, dy: 0, dz }),
  roomDelete: (room: string, actor: string) => call<RoomEditResult>("/api/room/delete", { room, actor }),
  roomInstall: (room: string) => call<RoomInstallResult>("/api/room/install", { room }),
  seed: (text: string) => call<SeedPickResult>("/api/seed", { text }),
  seedSave: (text: string, save: string) => call<SeedSaveResult>("/api/seed/save", { text, save }),
  seedOpen: (text: string) => call<{ pick: SeedPickResult; state: AppState }>("/api/seed/open", { text }),
  roomCheck: (room: string) => call<RoomCheckResult>("/api/room/check", { room }),
  roomProperties: (room: string, actor: string) => call<ActorPropertyReport>("/api/room/properties", { room, actor }),
  roomPlace: (room: string, actor: string, target: string | null, x: number, y: number, z: number) =>
    call<RoomEditResult>("/api/room/place", { room, actor, target, x, y, z }),
  drops: () => call<DropsResult>("/api/drops"),
  dropSet: (table: string, row: string, field: string, value: string, dryRun = false) =>
    call<DropWriteResult>("/api/drop", { table, row, field, value, dryRun }),
  tables: () => call<TablesResult>("/api/tables"),
  table: (key: string) => call<GameTableReport>(`/api/table?key=${encodeURIComponent(key)}`),
  tableSet: (key: string, row: string, field: string, value: string, dryRun: boolean) =>
    call<TableWriteResult>("/api/table/set", { key, row, field, value, dryRun }),
  tableAdd: (key: string, template: string, row: string, values: Record<string, string>, dryRun: boolean) =>
    call<TableAddResult>("/api/table/add", { key, template, row, values, dryRun }),
  gate: () => call<GateResult>("/api/gate"),
  sound: () => call<SoundResult>("/api/sound"),
  soundSet: (room: string, track: string, dryRun: boolean) =>
    call<SoundWriteResult>("/api/sound/set", { room, track, dryRun }),
  flags: () => call<FlagResult>("/api/flags"),
  saveEdit: () => call<SaveEditState>("/api/save-edit"),
  seedRuns: () => call<SeedRunsState>("/api/seed-runs"),
  seedRun: (seed: number) => call<{ id: string; seed: number; sum: string }>("/api/seed-runs", { seed }),
  saveEditWrite: (body: { what: string; name?: string; on?: boolean; deaths?: number }) =>
    call<SaveEditResult>("/api/save-edit", body),
  progression: () => call<ProgressionResult>("/api/progression"),
  item: (name: string) => call<ItemResult>(`/api/item?name=${encodeURIComponent(name)}`),
  textShows: (key: string) => call<TextShowsResult>(`/api/text-shows?key=${encodeURIComponent(key)}`),
  flipbooks: (name?: string) => call<FlipbookResult>(`/api/flipbooks${name ? `?name=${encodeURIComponent(name)}` : ""}`),
  dropPool: () => call<DropPoolResult>("/api/drop-pool"),
  patrol: () => call<PatrolResult>("/api/patrol"),
  collision: (room?: string) => call<CollisionResult>(`/api/collision${room ? `?room=${encodeURIComponent(room)}` : ""}`),
  collisionSet: (room: string, thickness: number, dryRun: boolean) =>
    call<CollisionWriteResult>("/api/collision/set", { room, thickness, dryRun }),
  strings: (table?: string) => call<StringsResult>(`/api/strings${table ? `?table=${encodeURIComponent(table)}` : ""}`),
  stringsSet: (table: string, key: string, value: string, dryRun: boolean) =>
    call<StringWriteResult>("/api/strings/set", { table, key, value, dryRun }),
  placements: (room?: string) => call<PlacementsResult>(`/api/placements${room ? `?room=${encodeURIComponent(room)}` : ""}`),
  placementAdd: (room: string, actor: string, spawn: string, weight: number, x: number, y: number, z: number, dryRun: boolean) =>
    call<PlacementWriteResult>("/api/placement/add", { room, actor, spawn, weight, x, y, z, dryRun }),
  starts: (room?: string) => call<StartsResult>(`/api/starts${room ? `?room=${encodeURIComponent(room)}` : ""}`),
  startAdd: (room: string, actor: string, x: number, y: number, z: number, dryRun: boolean) =>
    call<StartWriteResult>("/api/start/add", { room, actor, x, y, z, dryRun }),
  layers: (room?: string) => call<LayersResult>(`/api/layers${room ? `?room=${encodeURIComponent(room)}` : ""}`),
  roomTiles: (room?: string, layer?: string) =>
    call<TilesResult>(`/api/room/tiles${room ? `?room=${encodeURIComponent(room)}${layer ? `&layer=${encodeURIComponent(layer)}` : ""}` : ""}`),
  roomTile: (room: string, layer: string, x: number, y: number, tile: number | null, flip: number, erase: boolean, dryRun: boolean) =>
    call<TileWriteResult>("/api/room/tile", { room, layer, x, y, tile, flip, erase, dryRun }),
  layerMove: (room: string, actor: string, x: number, y: number, z: number, dryRun: boolean) =>
    call<LayerWriteResult>("/api/layer/move", { room, actor, x, y, z, dryRun }),
  chests: (room?: string) => call<ChestsResult>(`/api/chests${room ? `?room=${encodeURIComponent(room)}` : ""}`),
  chestSet: (room: string, actor: string, field: string, value: string, dryRun: boolean) =>
    call<ChestWriteResult>("/api/chest/set", { room, actor, field, value, dryRun }),
  saves: () => call<SavesResult>("/api/saves"),
  saveFile: (name: string) => call<SaveFileReport>(`/api/save-file?name=${encodeURIComponent(name)}`),
  roomProperty: (room: string, actor: string, owner: string, name: string, part: string, value: string) =>
    call<RoomEditResult>("/api/room/property", { room, actor, owner, name, part, value }),
  install: (name: string, force: boolean) => call<InstallResult>("/api/install", { name, force }),
  games: () => call<GamesResult>("/api/games"),
  mods: () => call<ModsResult>("/api/mods"),
  modPack: (folder: string, output: string) => call<ModPackResult>("/api/mods/pack", { folder, output }),
  modVerify: (file: string) => call<ModCheckResult>("/api/mods/verify", { file }),
  modInstall: (file: string, force: boolean) => call<ModInstallResult>("/api/mods/install", { file, force }),
  modUninstall: (name: string) => call<ModUninstallResult>("/api/mods/uninstall", { name }),
  modUndo: (name: string) => call<ModUndoResult>("/api/mods/undo", { name }),
  pakInstall: (file: string) => call<PakInstallResult>("/api/mods/pak-install", { file }),
  pakUndo: (name: string) => call<PakUndoResult>("/api/mods/pak-undo", { name }),
  installedPaks: () => call<InstalledPaksResult>("/api/mods/paks"),
  content: (kind: string) => call<LibraryResult>(`/api/content?kind=${encodeURIComponent(kind)}`),
  contentAdd: (kind: string, path: string) => call<LibraryChangeResult>("/api/content/add", { kind, path }),
  contentRemove: (kind: string, name: string) => call<LibraryChangeResult>("/api/content/remove", { kind, name }),
  contentItem: (kind: string, name: string) => call<LibraryItemReport>("/api/content/item", { kind, name }),
  changes: () => call<ChangesResult>("/api/changes"),
  revertRoom: (room: string) => call<RevertRoomResult>("/api/changes/revert", { room }),
  seeds: () => call<SeedsResult>("/api/seeds"),
  seedKeep: (text: string) => call<SeedKeepResult>("/api/seed/keep", { text }),
  seedForget: (text: string) => call<SeedsResult>("/api/seed/forget", { text }),
};
