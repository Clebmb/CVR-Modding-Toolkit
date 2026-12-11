import { describe, expect, it } from "vitest";
import {
  boundsOf,
  canvasSize,
  clampZoom,
  gridVisible,
  homeView,
  labelsVisible,
  panned,
  viewBox,
  viewportRect,
  zoomed,
  MAX_ZOOM,
  MIN_ZOOM,
} from "./mapGeometry";

const rooms = [
  { x: 0, z: 0, width: 2, height: 2 },
  { x: 10, z: 4, width: 1, height: 3 },
];

describe("boundsOf", () => {
  it("holds every room, footprints included", () => {
    expect(boundsOf(rooms)).toEqual({ minX: 0, minZ: 0, maxX: 11, maxZ: 7 });
  });

  it("gives an empty layout a small frame instead of infinity", () => {
    expect(boundsOf([])).toEqual({ minX: 0, minZ: 0, maxX: 8, maxZ: 6 });
  });

  it("treats a room with no size as one cell", () => {
    expect(boundsOf([{ x: 3, z: 3, width: 0, height: 0 }])).toEqual({ minX: 3, minZ: 3, maxX: 4, maxZ: 4 });
  });
});

describe("canvasSize", () => {
  it("adds the margin on both sides", () => {
    expect(canvasSize({ minX: 0, minZ: 0, maxX: 11, maxZ: 7 })).toEqual({ width: 15, height: 11 });
  });

  it("keeps a floor so one room still fills a panel", () => {
    expect(canvasSize({ minX: 4, minZ: 4, maxX: 5, maxZ: 5 })).toEqual({ width: 8, height: 6 });
  });
});

describe("homeView", () => {
  it("puts the middle of the castle in the middle of the panel at zoom 1", () => {
    expect(homeView({ minX: -10, minZ: 0, maxX: 10, maxZ: 8 })).toEqual({ zoom: 1, cx: 0, cy: 4 });
  });
});

describe("zoom", () => {
  it("stops at the limits", () => {
    expect(clampZoom(0.1)).toBe(MIN_ZOOM);
    expect(clampZoom(99)).toBe(MAX_ZOOM);
    expect(clampZoom(2)).toBe(2);
  });

  it("multiplies the zoom and keeps the middle", () => {
    expect(zoomed({ zoom: 1, cx: 5, cy: 6 }, 2)).toEqual({ zoom: 2, cx: 5, cy: 6 });
  });
});

describe("viewBox", () => {
  it("shows the whole canvas at zoom 1", () => {
    expect(viewBox({ minX: 0, minZ: 0, maxX: 11, maxZ: 7 }, { zoom: 1, cx: 5.5, cy: 3.5 })).toBe("-2 -2 15 11");
  });

  it("shows half as much at zoom 2", () => {
    expect(viewBox({ minX: 0, minZ: 0, maxX: 11, maxZ: 7 }, { zoom: 2, cx: 5.5, cy: 3.5 })).toBe("1.75 0.75 7.5 5.5");
  });
});

describe("viewportRect", () => {
  it("matches the viewBox rectangle", () => {
    const view = { zoom: 2, cx: 5.5, cy: 3.5 };
    const rect = viewportRect({ minX: 0, minZ: 0, maxX: 11, maxZ: 7 }, view);

    expect(rect.width).toBe(7.5);
    expect(rect.height).toBe(5.5);
    expect(rect.x + rect.width / 2).toBe(5.5);
  });
});

describe("panned", () => {
  it("moves the middle against the drag, one cell per cell of pointer travel", () => {
    const bounds = { minX: 0, minZ: 0, maxX: 11, maxZ: 7 };

    expect(panned({ zoom: 1, cx: 0, cy: 0 }, 100, 50, 300, bounds)).toEqual({ zoom: 1, cx: -5, cy: -2.5 });
  });
});

describe("detail", () => {
  it("shows labels from zoom 1", () => {
    expect(labelsVisible({ zoom: 0.9, cx: 0, cy: 0 })).toBe(false);
    expect(labelsVisible({ zoom: 1, cx: 0, cy: 0 })).toBe(true);
  });

  it("draws the grid when zoomed in on a map of normal size", () => {
    expect(gridVisible({ minX: 0, minZ: 0, maxX: 44, maxZ: 30 }, { zoom: 1, cx: 22, cy: 15 })).toBe(true);
    expect(gridVisible({ minX: 0, minZ: 0, maxX: 44, maxZ: 30 }, { zoom: 0.7, cx: 22, cy: 15 })).toBe(false);
    expect(gridVisible({ minX: 0, minZ: 0, maxX: 900, maxZ: 900 }, { zoom: 1, cx: 22, cy: 15 })).toBe(false);
  });
});
