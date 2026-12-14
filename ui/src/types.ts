export type Finding = {
  code: string;
  level: "error" | "warning";
  room: string;
  offset: number | null;
  message: string;
};

export type FlagPair = {
  name: string;
  inSave: boolean;
  assets: string[];
  note: string;
};

export type FlagResult = {
  savePath: string;
  saveBytes: number;
  saveFlags: number;
  eventAssets: number;
  logicRows: number;
  logicFlagFields: number;
  pairs: FlagPair[];
  sum: string;
  notes: string[];
  milliseconds: number;
};

export type ItemField = {
  name: string;
  value: string;
};

export type ItemKind = {
  table: string;
  fields: ItemField[];
};

export type ItemPoint = {
  row: string;
  field: string;
  asset: string;
  class: string;
  package: string;
  found: boolean;
};

export type ItemDrop = {
  pool: string;
  ratio: string;
  share: number;
};

export type ItemHolder = {
  list: string;
  count: number;
};

export type ItemCard = {
  name: string;
  hasRow: boolean;
  base: ItemField[];
  kinds: ItemKind[];
  points: ItemPoint[];
  drops: ItemDrop[];
  lists: ItemHolder[];
  faults: string[];
};

export type ItemResult = {
  rows: number;
  poolNames: number;
  saveNames: number;
  referenced: number;
  missingRows: number;
  sum: string;
  card: ItemCard;
  missing: string[];
  brokenPoints: ItemPoint[];
  notes: string[];
  milliseconds: number;
};

export type UnlockGate = {
  name: string;
  state: "open" | "closed" | "unproven";
  also: string[];
  note: string;
};

export type ProgressionUnlock = {
  name: string;
  place: number;
  inSave: boolean;
  hasRow: boolean;
  opens: UnlockGate[];
};

export type ProgressionGate = {
  name: string;
  alternatives: string[][];
  state: "open" | "closed" | "unproven";
  missing: string[];
};

export type ProgressionResult = {
  savePath: string;
  progressionTable: string;
  requirementTable: string;
  unlocks: number;
  gates: number;
  inSave: number;
  open: number;
  closed: number;
  unproven: number;
  sum: string;
  order: ProgressionUnlock[];
  gateList: ProgressionGate[];
  notes: string[];
  milliseconds: number;
};

export type TextShow = {
  package: string;
  asset: string;
  count: number;
  tables: string[];
};

export type RichTextTable = {
  name: string;
  path: string;
  rows: number;
  fields: string[];
  holdsText: boolean;
};

export type TextShowsResult = {
  key: string;
  text: string;
  table: string;
  shows: TextShow[];
  richText: RichTextTable[];
  sum: string;
  notes: string[];
  milliseconds: number;
};

export type FlipFrame = {
  index: number;
  sprite: string;
  frameRun: number;
  spritePath: string;
};

export type FlipbookReport = {
  name: string;
  path: string;
  bytes: number;
  frames: FlipFrame[];
  framesPerSecond: number;
  rateStated: boolean;
  sheet: string;
  pixels: string;
  milliseconds: number;
};

export type FlipbookResult = {
  game: string;
  names: string[];
  book: FlipbookReport | null;
  note: string;
};

export type DropPoolItem = {
  item: string;
  ratio: string;
  share: number;
};

export type DropPoolResult = {
  table: string;
  path: string;
  rows: number;
  withRatio: number;
  total: number;
  items: DropPoolItem[];
  withoutRatio: string[];
  baseItemDropRate: number;
  goldenItemDropRate: number;
  ratesNote: string;
  candleGroups: number;
  candleTotal: number;
  notes: string[];
  milliseconds: number;
};

export type PatrolValue = {
  name: string;
  value: string;
};

export type PatrolNode = {
  name: string;
  kind: string;
  class: string;
  parent: string;
  children: string[];
  patrol: boolean;
  values: PatrolValue[];
};

export type PatrolTree = {
  name: string;
  path: string;
  bytes: number;
  nodes: number;
  patrolTasks: number;
  patrolNodes: PatrolNode[];
  note: string;
};

export type PatrolResult = {
  trees: PatrolTree[];
  notes: string[];
  milliseconds: number;
};

export type CollisionSet = {
  name: string;
  package: string;
  widthInTiles: number;
  heightInTiles: number;
  tilesWithShapes: number;
  shapes: number;
};

export type CollisionLayer = {
  name: string;
  collides: boolean;
  cells: number;
  used: number;
  collisionCells: number;
  sets: string[];
};

export type CollisionResult = {
  game: string;
  rooms: string[];
  room: string | null;
  path?: string;
  bytes?: number;
  mapWidth?: number;
  mapHeight?: number;
  tileWidth?: number;
  tileHeight?: number;
  thickness?: number;
  collisionCells?: number;
  shapes?: number;
  sets?: CollisionSet[];
  layers?: CollisionLayer[];
  notes?: string[];
  milliseconds?: number;
  note: string;
};

export type CollisionWriteResult = {
  room: string;
  output: string;
  dryRun: boolean;
  proved: boolean;
  thickness: number;
  bytesBefore: number;
  bytesAfter: number;
  summary: string;
};

export type StringEntry = {
  key: string;
  value: string;
};

export type StringsResult = {
  name: string;
  path: string;
  bytes: number;
  tableId: string;
  tables: string[];
  entries: StringEntry[];
  skipped: string[];
  milliseconds: number;
  note: string;
};

export type StringWriteResult = {
  name: string;
  key: string;
  value: string;
  output: string;
  dryRun: boolean;
  proved: boolean;
  bytesBefore: number;
  bytesAfter: number;
  sha256: string;
  summary: string;
};

export type Room = {
  name: string;
  area: string;
  hex: string;
  x: number;
  z: number;
  save: boolean;
  width: number;
  height: number;
  type: string;
  music: string;
  findings: Finding[];
};

export type ImportRecord = {
  sourcePath: string;
  sourceBytes: number;
  sourceSha256: string;
  toolkitVersion: string;
  importedAt: string;
  milliseconds: number;
};

export type ImportState = {
  fromCache: boolean;
  stale: boolean;
  staleReason: string | null;
  record: ImportRecord | null;
  cachePath: string;
  cacheBytes: number;
  milliseconds: number;
  decision: "file" | "copy";
  why: string;
};

export type RoomActorInfo = {
  name: string;
  class: string;
  x: number;
  y: number;
  z: number;
  pitch: number;
  yaw: number;
  roll: number;
};

export type RoomActorsResult = {
  room: string;
  path: string;
  bytes: number;
  actors: RoomActorInfo[];
  kinds: { kind: string; count: number }[];
  milliseconds: number;
};

export type RoomEditResult = {
  kind: string;
  room: string;
  actor: string;
  change: string;
  output: string;
  backup: string | null;
  bytesBefore: number;
  bytesAfter: number;
  changedBytes: number;
  changes: { offset: number; length: number }[];
  sha256Before: string;
  sha256After: string;
  actors: RoomActorInfo[];
  added: number;
  removed: number;
  changed: number;
  checks: { actorsMatch: boolean; othersUnchanged: boolean; parses: boolean };
};

export type ActorPropertyRow = {
  owner: string;
  name: string;
  part: string;
  path: string;
  label: string;
  kind: string;
  value: string;
  editable: boolean;
};

export type ActorPropertyReport = {
  room: string;
  path: string;
  actor: string;
  class: string;
  rows: ActorPropertyRow[];
  editable: number;
  readOnly: number;
  milliseconds: number;
};

export type DropField = {
  column: string;
  name: string;
  kind: string;
  value: string;
  editable: boolean;
};

export type DropRow = {
  name: string;
  fields: DropField[];
};

export type DropTableReport = {
  table: string;
  title: string;
  path: string;
  rowStruct: string;
  rows: DropRow[];
  editable: number;
  bytes: number;
  milliseconds: number;
  error?: string | null;
};

export type DropsResult = {
  game: string;
  tables: DropTableReport[];
  milliseconds: number;
};

export type RoomTrack = { room: string; music: string };
export type TrackUse = { track: string; rooms: string[] };

export type SoundResult = {
  roomTable: string;
  musicTable: string;
  rooms: RoomTrack[];
  tracks: string[];
  uses: TrackUse[];
  note: string;
};

export type SoundWriteResult = {
  room: string;
  track: string;
  output: string;
  dryRun: boolean;
  proved: boolean;
  summary: string;
};

export type Placement = {
  actor: string;
  spawn: string;
  weight: number;
  x: number;
  y: number;
  z: number;
  scale: number;
};

export type PlacementsResult = {
  game: string;
  rooms: string[];
  room: string | null;
  path?: string;
  bytes?: number;
  placements: Placement[];
  enemies: string[];
  note?: string;
  milliseconds?: number;
};

export type PlacementWriteResult = {
  room: string;
  source: string;
  placed: string;
  spawn: string;
  weight: number;
  output: string;
  dryRun: boolean;
  proved: boolean;
  x: number;
  y: number;
  z: number;
  summary: string;
};

export type Start = {
  actor: string;
  x: number;
  y: number;
  z: number;
  yaw: number;
};

export type DoorLink = { row: string; target: string };

export type StartsResult = {
  game: string;
  rooms: string[];
  room: string | null;
  path?: string;
  bytes?: number;
  starts: Start[];
  doors: DoorLink[];
  note?: string;
  milliseconds?: number;
};

export type StartWriteResult = {
  room: string;
  source: string;
  placed: string;
  output: string;
  dryRun: boolean;
  proved: boolean;
  x: number;
  y: number;
  z: number;
  starts: number;
  summary: string;
};

export type Layer = {
  actor: string;
  tileMap: string;
  x: number;
  y: number;
  z: number;
  yaw: number;
};

export type LayersResult = {
  game: string;
  rooms: string[];
  room: string | null;
  path?: string;
  bytes?: number;
  layers: Layer[];
  note?: string;
  milliseconds?: number;
};

export type LayerWriteResult = {
  room: string;
  actor: string;
  output: string;
  dryRun: boolean;
  proved: boolean;
  x: number;
  y: number;
  z: number;
  summary: string;
};

export type Chest = {
  actor: string;
  eventFlag: string;
  facingLeft: boolean | null;
  mimicChance: string;
  mimicReadable: boolean;
  sprite: string;
};

export type ChestsResult = {
  game: string;
  rooms: string[];
  room: string | null;
  path?: string;
  bytes?: number;
  chests: Chest[];
  note?: string;
  milliseconds?: number;
};

export type ChestWriteResult = {
  room: string;
  actor: string;
  field: string;
  value: string;
  output: string;
  dryRun: boolean;
  proved: boolean;
  summary: string;
};

export type DropWriteResult = {
  table: string;
  row: string;
  field: string;
  value: string;
  output: string;
  backup: string | null;
  bytesBefore: number;
  bytesAfter: number;
  rowsBefore: number;
  rowsAfter: number;
  sameRows: boolean;
  dryRun: boolean;
  summary: string;
};

export type RoomInstallResult = {
  room: string;
  source: string;
  target: string;
  backup: string | null;
  bytes: number;
  sha256: string;
};

export type SeedPickResult = {
  text: string;
  seed: number;
  pool: string[];
  folder: string;
  index: number;
  file: string;
  orderProven: boolean;
  note: string;
};

export type SaveNameResult = {
  path: string;
  name: string | null;
  offset: number;
  message: string;
};

export type SeedSaveResult = {
  pick: SeedPickResult;
  save: SaveNameResult;
  matches: boolean | null;
  answer: string;
};

export type RoomArtLayer = {
  name: string;
  source: string;
  path: string;
  status: "ready" | "missing" | "no-image" | "unreadable";
  reason: string;
  width: number;
  height: number;
  bytes: number;
  image: string | null;
  worldWidth: number;
  worldHeight: number;
};

export type ActorSprite = {
  class: string;
  texture: string;
  width: number;
  height: number;
  image: string | null;
  reason: string;
};

export type RoomArtRoom = {
  room: string;
  path: string;
  milliseconds: number;
  cached: boolean;
  actors: RoomActorInfo[];
  layers: RoomArtLayer[];
  sprites: ActorSprite[];
  error: string | null;
};

export type RoomArtResult = {
  rooms: RoomArtRoom[];
  cache: { entries: number; bytes: number; rooms: string[] };
  milliseconds: number;
};

export type RoomCheckResult = {
  room: string;
  path: string;
  copy: string;
  bytes: number;
  sameBytes: boolean;
  sameActors: boolean;
  actors: number;
  readMilliseconds: number;
  writeMilliseconds: number;
};

export type WorkspaceInfo = {
  path: string;
  bytes: number;
  savedAt: string | null;
  error: string | null;
  restored: boolean;
};

export type Layout = {
  name: string;
  path: string;
  suggestedOutput: string;
  dirty: boolean;
  seed: string | null;
  import: ImportState | null;
  rooms: number;
  saveRooms: number;
  areas: { code: string; rooms: number; hex: string }[];
  roomList: Room[];
  findings: Finding[];
};

export type IndexState = {
  game: string;
  buildStamp: string;
  engine: string;
  packages: number;
  rooms: number;
  cached: boolean;
  milliseconds: number;
};

export type Area = {
  code: string;
  hex: string;
  shipped: boolean;
  rooms: number;
};

export type History = {
  canUndo: boolean;
  canRedo: boolean;
  undoLabel: string | null;
  redoLabel: string | null;
  steps: number;
  undone: number;
};

export type DiffChangeKind = "added" | "removed" | "moved" | "changed";

export type DiffChange = {
  kind: DiffChangeKind;
  room: string;
  fromX: number | null;
  fromZ: number | null;
  toX: number | null;
  toZ: number | null;
  fields: string[];
  text: string;
};

export type DiffResult = {
  against: string;
  total: number;
  added: number;
  removed: number;
  moved: number;
  changed: number;
  changes: DiffChange[];
};

export type AppState = {
  game: string | null;
  index: IndexState | null;
  areas: Area[];
  history: History | null;
  workspace: WorkspaceInfo | null;
  layout: Layout | null;
};

export type MapSummary = {
  name: string;
  rooms: number;
  saveRooms: number;
  bytes: number;
  errors: number;
  warnings: number;
};

export type MapsResult = {
  folder: string;
  maps: MapSummary[];
};

export type InstallChange = {
  path: string;
  action: "added" | "replaced" | "kept";
  bytes: number;
  sha256: string;
};

export type InstallResult = {
  game: string;
  maps: string;
  fileName: string;
  path: string;
  bytes: number;
  sha256: string;
  rooms: number;
  unchanged: boolean;
  summary: string;
  backup: { path: string; sha256: string; bytes: number } | null;
  changes: InstallChange[];
  mapsFiles: { name: string; bytes: number; writtenAt: string }[];
};

export type GameFolderInfo = {
  path: string;
  name: string;
  kind: "shipped" | "source" | "unknown";
  isGame: boolean;
  why: string;
  layouts: number;
  layoutNames: string[];
};

export type GamesResult = {
  folders: GameFolderInfo[];
  current: GameFolderInfo | null;
  shipped: string | null;
};

export type ModManifest = {
  name: string;
  version: string;
  author: string;
  description: string;
  loadOrder: number;
  files: { path: string; bytes: number; sha256: string }[];
};

export type InstalledMod = {
  name: string;
  version: string;
  author: string;
  description: string;
  loadOrder: number;
  files: number;
  folder: string;
  installedAt: string;
};

export type ModsResult = {
  game: string;
  kind: string;
  shipped: boolean;
  count: number;
  mods: InstalledMod[];
};

export type ModPackResult = {
  archive: string;
  bytes: number;
  sha256: string;
  milliseconds: number;
  manifest: ModManifest;
  summary: string;
};

export type ModCheckResult = {
  archive: string;
  ok: boolean;
  bad: number;
  files: number;
  milliseconds: number;
  manifest: ModManifest;
  entries: { path: string; expected: string; actual: string; bytes: number; status: string }[];
};

export type ChangeSnapshot = {
  text: string;
  area: string;
  x: number;
  z: number;
  save: boolean;
  width: number | null;
  height: number | null;
  type: string | null;
  music: string | null;
};

export type RoomChangeRow = {
  room: string;
  kind: "added" | "removed" | "moved" | "changed";
  text: string;
  fields: string[];
  before: ChangeSnapshot | null;
  after: ChangeSnapshot | null;
  canRevert: boolean;
  why: string;
};

export type ChangesResult = {
  against: string;
  total: number;
  added: number;
  removed: number;
  moved: number;
  changed: number;
  rooms: RoomChangeRow[];
};

export type RevertRoomResult = {
  reverts: string;
  was: string;
  changes: ChangesResult;
  state: AppState;
};

export type KeptSeed = {
  text: string;
  layout: string;
  seed: number;
  orderProven: boolean;
  keptAt: string;
};

export type SeedsResult = {
  path: string;
  count: number;
  orderProven: boolean;
  note: string;
  seeds: KeptSeed[];
};

export type SeedKeepResult = {
  kept: KeptSeed;
  orderProven: boolean;
  note: string;
  seeds: SeedsResult;
};

export type LibraryItem = {
  name: string;
  path: string;
  bytes: number;
  files: number;
  modified: string;
  note: string;
};

export type LibraryResult = {
  kind: string;
  root: string;
  count: number;
  files: number;
  bytes: number;
  items: LibraryItem[];
  summary: string;
};

export type LibraryFile = { name: string; bytes: number };

export type LibraryItemReport = {
  kind: string;
  item: LibraryItem;
  files: LibraryFile[];
  text: string | null;
  textName: string;
};

export type LibraryChangeResult = {
  kind: string;
  summary: string;
  listing: LibraryResult;
};

export type ModUndoResult = {
  game: string;
  name: string;
  restored: number;
  removed: number;
  filesBefore: number;
  bytesBefore: number;
  filesAfter: number;
  bytesAfter: number;
  changes: InstallChange[];
  summary: string;
  mods: ModsResult;
};

export type ModInstallResult = {
  game: string;
  unchanged: boolean;
  manifest: ModManifest;
  summary: string;
  changes: { path: string; action: string; bytes: number; sha256: string }[];
};

export type ModUninstallResult = {
  game: string;
  name: string;
  removed: number;
  summary: string;
  changes: { path: string; action: string; bytes: number; sha256: string }[];
};

// The B install: one patch pak in the game's Content/Paks, and the undo of it.
export type PakEntryFile = {
  path: string;
  offset: number;
  payloadOffset: number;
  bytes: number;
  sha256: string;
};

export type PakInstallResult = {
  game: string;
  paks: string;
  name: string;
  path: string;
  source: string;
  version: number;
  mountPoint: string;
  bytes: number;
  sha256: string;
  unchanged: boolean;
  entries: PakEntryFile[];
  summary: string;
};

export type PakUndoResult = {
  game: string;
  paks: string;
  name: string;
  path: string;
  removed: number;
  bytes: number;
  filesBefore: number;
  filesAfter: number;
  summary: string;
};

export type WriteResult = {
  path: string;
  bytes: number;
  sha256: string;
  backup: { path: string; sha256: string } | null;
  errors: number;
  warnings: number;
  writtenIntoGameFolder: boolean;
};

// The game's own tables, read without an editor: a row is a room or an enemy.
export type TableCatalogEntry = {
  key: string;
  title: string;
  file: string;
  bytes: number;
  isSheet: boolean;
};

export type TableGroup = {
  title: string;
  fields: string[];
};

export type TableSheet = {
  key: string;
  title: string;
  blurb: string;
  groups: TableGroup[];
};

export type TablesResult = {
  game: string;
  root: string;
  count: number;
  sheets: TableSheet[];
  tables: TableCatalogEntry[];
  summary: string;
};

export type GameTableField = {
  column: string;
  name: string;
  label: string;
  kind: string;
  value: string;
  editable: boolean;
};

export type GameTableRow = {
  name: string;
  fields: GameTableField[];
};

export type GameTableReport = {
  key: string;
  title: string;
  path: string;
  rowStruct: string;
  sheet: TableSheet | null;
  rows: GameTableRow[];
  editable: number;
  bytes: number;
  milliseconds: number;
};

export type TableWriteResult = {
  table: string;
  row: string;
  field: string;
  value: string;
  output: string;
  backup: string | null;
  dryRun: boolean;
  bytesBefore: number;
  bytesAfter: number;
  rowsBefore: number;
  rowsAfter: number;
  otherValuesUnchanged: boolean;
  summary: string;
  report: GameTableReport;
};

/// <summary>One value inside a save's array, set or map.</summary>
export type SaveEntry = {
  key: string;
  value: string;
};

/// <summary>One property of a save, with the value this build read from it.</summary>
export type SaveProperty = {
  name: string;
  type: string;
  size: number;
  detail: string;
  value: string;
  understood: boolean;
  entries: SaveEntry[];
  offset: number;
};

/// <summary>A save card in the rail: header facts and counts.</summary>
export type SaveSummary = {
  name: string;
  path: string;
  bytes: number;
  saveClass: string | null;
  engine: string | null;
  properties: number;
  notRead: number;
  roundTrips: boolean;
  message: string | null;
};

/// <summary>The saves folder and every .sav file in it.</summary>
export type SavesResult = {
  game: string;
  folder: string;
  count: number;
  files: SaveSummary[];
  note: string;
  summary: string;
};

/// <summary>One finding of the install gate.</summary>
export type GateFinding = {
  code: string;
  level: "error" | "warning" | "unproven";
  file: string;
  row: string;
  field: string;
  room: string;
  message: string;
};

/// <summary>One write the gate dry-ran and read back.</summary>
export type GateWrite = {
  kind: string;
  target: string;
  what: string;
  proven: boolean;
  note: string;
};

/// <summary>The gate's answer for the connected game folder.</summary>
export type GateResult = {
  game: string;
  layout: string | null;
  errors: number;
  unproven: number;
  warnings: number;
  canInstall: boolean;
  summary: string;
  note: string;
  findings: GateFinding[];
  writes: GateWrite[];
  staysUnproven: string[];
};

/// <summary>One save, every property it holds, and the read-only sentence.</summary>
export type SaveFileReport = {
  name: string;
  path: string;
  bytes: number;
  saveClass: string;
  engine: string;
  branch: string;
  packages: string;
  saveVersion: number;
  customVersions: number;
  terminator: string;
  properties: SaveProperty[];
  notRead: { name: string; type: string; size: number }[];
  roundTrips: boolean;
  readOnly: string;
};

export type SaveEditState = {
  source: string;
  output: string;
  bytes: number;
  deaths?: string;
  flags: string[];
  items: string[];
  progression: string[];
  rows: string[];
  tableNote?: string | null;
  note: string;
};

export type SaveEditResult = {
  sum: string;
  bytesBefore: number;
  bytesAfter: number;
  sha256After: string;
  changes: { property: string; before: string; after: string }[];
  output: string;
};

export type SeedRunsState = {
  game: string;
  inputs: number;
  sentence: string;
  runs: { seed: number; id: string; preparedUtc: string; sum: string; same: boolean; changes: string[] }[];
};

/// <summary>One pack this toolkit wrote into the game's Content/Paks folder.</summary>
export type InstalledPak = {
  name: string;
  path: string;
  bytes: number;
  modified: string;
  sha256: string;
  readable: boolean;
  version: number;
  entries: number;
  mount: string;
  summary: string;
};

/// <summary>One value of a new row: what the template held, and what was asked for.</summary>
export type TableRowValue = {
  field: string;
  before: string;
  after: string;
};

/// <summary>One added row, and the checks the copy passed.</summary>
export type TableAddResult = {
  table: string;
  template: string;
  row: string;
  output: string;
  backup: string | null;
  dryRun: boolean;
  bytesBefore: number;
  bytesAfter: number;
  rowsBefore: number;
  rowsAfter: number;
  changed: TableRowValue[];
  otherRowsUnchanged: boolean;
  summary: string;
};

/// <summary>One tile layer of a room: its size and how many cells hold a tile.</summary>
export type TileLayerInfo = {
  layer: string;
  path: string;
  bytes: number;
  tileSet: string;
  width: number;
  height: number;
  cells: number;
  used: number;
  layers: number;
};

/// <summary>The tile grid of one room layer: every cell's tile number, and the layers the room holds.</summary>
export type TilesResult = {
  game: string;
  rooms: string[];
  report: string | null;
  picked?: string | null;
  path?: string | null;
  tileSet: string;
  width: number;
  height: number;
  cells: number[];
  layers: TileLayerInfo[];
  note: string;
};

/// <summary>One painted or erased cell, and the checks the copy passed.</summary>
export type TileWriteResult = {
  room: string;
  layer: string;
  kind: string;
  x: number;
  y: number;
  before: number;
  after: number;
  output: string;
  backup: string | null;
  dryRun: boolean;
  proved: boolean;
  cellsBefore: number;
  cellsAfter: number;
  cellsChanged: number;
  bytesBefore: number;
  bytesAfter: number;
  summary: string;
};

/// <summary>The one list of installed packs, and the command that puts one back.</summary>
export type InstalledPaksResult = {
  game: string;
  paks: string;
  files: number;
  count: number;
  bytes: number;
  undo: string;
  summary: string;
  packs: InstalledPak[];
};
