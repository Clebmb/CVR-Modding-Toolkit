import { useEffect, useMemo, useRef, useState } from "react";
import { api } from "./api";
import type { TileWriteResult, TilesResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The tile grid of one room layer, drawn cell by cell. A room's floor, walls and
/// ledges are cells of a Paper2D tile map: each cell names a tile of one sheet.
/// A click paints the chosen tile into a copy of the layer package, or takes the
/// tile away, and the answer says whether the copy read back as asked.
/// </summary>
export function TilesPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<TilesResult | null>(null);
  const [room, setRoom] = useState<string>("");
  const [layer, setLayer] = useState<string>("FG");
  const [tile, setTile] = useState("0");
  const [flip, setFlip] = useState(0);
  const [erase, setErase] = useState(false);
  const [last, setLast] = useState<TileWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const canvas = useRef<HTMLCanvasElement | null>(null);

  async function load(nextRoom?: string, nextLayer?: string) {
    setBusy(true);

    try {
      const result = await api.roomTiles(nextRoom || undefined, nextLayer || undefined);
      setData(result);
      setError(null);
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load();
    // One read when the panel opens; every later read is the room or layer picker.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  async function pickRoom(name: string) {
    setRoom(name);
    setLast(null);
    await load(name, "");
  }

  async function pickLayer(name: string) {
    setLayer(name);
    setLast(null);
    await load(room, name);
  }

  const grid = useMemo(() => {
    const cells = data?.cells;
    const width = data?.width ?? 0;
    const height = data?.height ?? 0;

    return cells && width > 0 && height > 0 ? { cells, width, height } : null;
  }, [data]);

  useEffect(() => {
    const element = canvas.current;

    if (!element || !grid) return;

    const across = Math.max(2, Math.min(14, Math.floor(760 / grid.width)));
    const down = Math.max(2, Math.min(14, Math.floor(520 / grid.height)));
    const size = Math.min(across, down);

    element.width = grid.width * size;
    element.height = grid.height * size;

    const context = element.getContext("2d");

    if (!context) return;

    context.fillStyle = "#0f1216";
    context.fillRect(0, 0, element.width, element.height);

    for (let row = 0; row < grid.height; row++) {
      for (let column = 0; column < grid.width; column++) {
        const value = grid.cells[row * grid.width + column];
        const empty = value === -1 || (value & 0x3fffffff) === 0x3fffffff;

        context.fillStyle = empty ? "#171b21" : colour(value);
        context.fillRect(column * size, row * size, size - (size > 5 ? 1 : 0), size - (size > 5 ? 1 : 0));
      }
    }
  }, [grid]);

  async function click(event: React.MouseEvent<HTMLCanvasElement>) {
    if (!grid || !room || busy) return;

    const element = event.currentTarget;
    const box = element.getBoundingClientRect();
    const column = Math.floor(((event.clientX - box.left) / box.width) * grid.width);
    const row = Math.floor(((event.clientY - box.top) / box.height) * grid.height);

    if (column < 0 || column >= grid.width || row < 0 || row >= grid.height) return;

    const number = Number(tile);

    if (!erase && (!Number.isFinite(number) || number < 0 || !Number.isInteger(number))) {
      const text = "A tile is a whole number from 0. Type the tile number first, or turn on Erase.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.roomTile(room, layer, column, row, erase ? null : number, flip, erase, dryRun);
      setLast(result);
      setError(null);
      onNotice({ kind: "ok", text: result.summary });

      if (!result.dryRun) await load(room, layer);
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  const layers = data?.layers ?? [];

  return (
    <div className="chests" data-tiles-panel="true">
      <div className="chests__head">
        <label className="chests__pick">
          <span>Room</span>
          <select value={room} onChange={(event) => void pickRoom(event.target.value)} disabled={busy || (data?.rooms.length ?? 0) === 0}>
            <option value="">Pick a room</option>
            {(data?.rooms ?? []).map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </label>

        <div className="chests__head" role="tablist" aria-label="Layers">
          {layers.map((item) => (
            <button
              key={item.layer}
              role="tab"
              aria-selected={layer === item.layer}
              className={`chip${layer === item.layer ? " is-active" : ""}`}
              data-tile-layer={item.layer}
              onClick={() => void pickLayer(item.layer)}
              disabled={busy}
            >
              {item.layer} · {item.width} × {item.height} · {item.used} tiles
            </button>
          ))}
        </div>

        <button className="btn btn--ghost btn--sm" onClick={() => void load(room || undefined, room ? layer : undefined)} disabled={busy}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-tiles-error="true">
          {error}
        </div>
      )}

      {!data && !error && <div className="note">Reading the room list…</div>}

      {data && !data.report && <div className="note">{data.note}</div>}

      {data?.report && layers.length === 0 && <div className="note">{data.note || "This room holds no tile layer."}</div>}

      {grid && (
        <>
          <div className="chests__head">
            <label className="chests__pick">
              <span>Tile</span>
              <input value={tile} onChange={(event) => setTile(event.target.value)} inputMode="numeric" style={{ width: 90 }} disabled={busy} data-tile-number="true" />
            </label>

            <label className="chests__pick">
              <span>Flip</span>
              <select value={flip} onChange={(event) => setFlip(Number(event.target.value))} disabled={busy}>
                <option value={0}>none</option>
                <option value={1}>x</option>
                <option value={2}>y</option>
                <option value={3}>x and y</option>
              </select>
            </label>

            <label className="switch" title="A click takes the tile away instead of painting one">
              <input type="checkbox" checked={erase} onChange={(event) => setErase(event.target.checked)} data-tile-erase="true" />
              <span>Erase</span>
            </label>

            <span className="mono">
              {data?.tileSet || "no tile set named"} · {grid.width} × {grid.height}, {grid.cells.length} cells
            </span>
          </div>

          <canvas
            ref={canvas}
            onClick={(event) => void click(event)}
            data-tile-canvas="true"
            style={{ width: "100%", maxWidth: 760, imageRendering: "pixelated", cursor: busy ? "wait" : "crosshair", border: "1px solid rgba(255,255,255,0.08)", borderRadius: 8 }}
          />

          <div className="note">
            A click writes one cell to a copy of <span className="mono">{fileName(data?.path ?? undefined)}</span> and reads it back: the cell must hold the tile you asked
            for, and every other cell must stay as it was. {dryRun ? "Check only is on, so the copy is made, checked and deleted." : "The copy is kept in the edits folder."}
          </div>
        </>
      )}

      {last && (
        <div className="note note--ok" data-tile-written={`${last.x},${last.y}`}>
          <strong>{last.summary}</strong>
          <div className="mono">
            cell ({last.x}, {last.y}) · {last.before} → {last.after} · {last.cellsAfter} cell(s) · {last.proved ? "the copy reads back the cell" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      <div className="note">
        A room's floor and walls are tile cells, so a cell is the smallest part of a room you can change. The game loads cooked packages only: this copy is for
        the source project, where the editor cooks it. Nothing here writes in the game folder.
      </div>
    </div>
  );
}

function colour(value: number) {
  const tile = value & 0x3fffffff;
  const light = 34 + ((tile * 17) % 26);

  return `hsl(${(tile * 47) % 360} 62% ${light}%)`;
}

function fileName(path?: string) {
  if (!path) return "the layer package";

  const parts = path.split(/[\\/]/);

  return parts[parts.length - 1];
}

function describe(problem: unknown) {
  return problem instanceof Error ? problem.message : String(problem);
}
