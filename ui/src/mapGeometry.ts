/** Where the map is looking: a zoom level and the cell in the middle. */
export type View = { zoom: number; cx: number; cy: number };

/** The smallest rectangle that holds every room, in cells. */
export type Bounds = { minX: number; minZ: number; maxX: number; maxZ: number };

export const MIN_ZOOM = 0.6;
export const MAX_ZOOM = 12;

/** Margin around the rooms, in cells, so nothing touches the edge. */
const MARGIN = 2;

const EMPTY: Bounds = { minX: 0, minZ: 0, maxX: 8, maxZ: 6 };

type Footprint = { x: number; z: number; width: number; height: number };

/** The rectangle that holds every room, with no room counted twice. */
export function boundsOf(rooms: Footprint[]): Bounds {
  if (rooms.length === 0) return EMPTY;

  let minX = Infinity;
  let minZ = Infinity;
  let maxX = -Infinity;
  let maxZ = -Infinity;

  for (const room of rooms) {
    minX = Math.min(minX, room.x);
    minZ = Math.min(minZ, room.z);
    maxX = Math.max(maxX, room.x + Math.max(1, room.width));
    maxZ = Math.max(maxZ, room.z + Math.max(1, room.height));
  }

  return { minX, minZ, maxX, maxZ };
}

/** The visible canvas in cells, margin included. */
export function canvasSize(bounds: Bounds): { width: number; height: number } {
  return {
    width: Math.max(8, bounds.maxX - bounds.minX + MARGIN * 2),
    height: Math.max(6, bounds.maxZ - bounds.minZ + MARGIN * 2),
  };
}

/** Zoom 1 with the whole map in the middle. */
export function homeView(bounds: Bounds): View {
  return { zoom: 1, cx: (bounds.minX + bounds.maxX) / 2, cy: (bounds.minZ + bounds.maxZ) / 2 };
}

export function clampZoom(zoom: number): number {
  return Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, zoom));
}

export function zoomed(view: View, factor: number): View {
  return { ...view, zoom: clampZoom(view.zoom * factor) };
}

/** The viewBox string for the SVG: what part of the map is on screen. */
export function viewBox(bounds: Bounds, view: View): string {
  const { width, height } = canvasSize(bounds);
  const vw = width / view.zoom;
  const vh = height / view.zoom;

  return `${view.cx - vw / 2} ${view.cy - vh / 2} ${vw} ${vh}`;
}

/** The visible rectangle in cells, which the dotted background fills. */
export function viewportRect(bounds: Bounds, view: View): { x: number; y: number; width: number; height: number } {
  const { width, height } = canvasSize(bounds);
  const w = width / view.zoom;
  const h = height / view.zoom;

  return { x: view.cx - w / 2, y: view.cy - h / 2, width: w, height: h };
}

/** Drag by a number of screen pixels, so the map moves under the pointer. */
export function panned(view: View, dxPixels: number, dyPixels: number, pixelsWide: number, bounds: Bounds): View {
  const { width } = canvasSize(bounds);
  const perPixel = width / view.zoom / Math.max(1, pixelsWide);

  return { zoom: view.zoom, cx: view.cx - dxPixels * perPixel, cy: view.cy - dyPixels * perPixel };
}

/** Room labels only make sense when a room is wide enough on screen. */
export function labelsVisible(view: View): boolean {
  return view.zoom >= 1;
}

/** The grid of cell lines is only drawn near the rooms and only when zoomed in. */
export function gridVisible(bounds: Bounds, view: View): boolean {
  return view.zoom >= 0.85 && bounds.maxX - bounds.minX < 400 && bounds.maxZ - bounds.minZ < 400;
}
