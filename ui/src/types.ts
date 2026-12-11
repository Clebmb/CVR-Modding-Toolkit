export type Finding = {
  code: string;
  level: "error" | "warning";
  room: string;
  offset: number | null;
  message: string;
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

export type Layout = {
  name: string;
  path: string;
  suggestedOutput: string;
  dirty: boolean;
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

export type AppState = {
  game: string | null;
  index: IndexState | null;
  areas: Area[];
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

export type WriteResult = {
  path: string;
  bytes: number;
  sha256: string;
  backup: { path: string; sha256: string } | null;
  errors: number;
  warnings: number;
  writtenIntoGameFolder: boolean;
};
