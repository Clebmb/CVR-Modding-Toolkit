import { useEffect, useMemo, useState } from "react";
import { api } from "./api";
import type { CollisionResult, CollisionWriteResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The tile collision of one room. A cell collides when its tile set gives that tile
/// a shape; the map's thickness scales those shapes. The thickness is written in a
/// copy of the foreground package and read back. The tile shapes and the layer flags
/// are read only, and the panel says so.
/// </summary>
export function CollisionPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<CollisionResult | null>(null);
  const [room, setRoom] = useState<string>("");
  const [thickness, setThickness] = useState<string>("");
  const [last, setLast] = useState<CollisionWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(next: string) {
    if (!next) {
      try {
        const result = await api.collision();
        setData(result);
        setError(null);
      } catch (problem) {
        setError(describe(problem));
      }

      return;
    }

    setBusy(true);

    try {
      const result = await api.collision(next);
      setData(result);
      setThickness(result.thickness !== undefined ? String(result.thickness) : "");
      setLast(null);
      setError(null);
    } catch (problem) {
      setError(describe(problem));
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load("");
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const rooms = useMemo(() => data?.rooms ?? [], [data]);

  async function save() {
    if (!room) {
      const text = "Pick a room first.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    const value = Number(thickness);

    if (!Number.isFinite(value) || value <= 0) {
      const text = "A thickness has to be a number above 0.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.collisionSet(room, value, dryRun);
      setLast(result);
      setError(null);
      onNotice({ kind: "ok", text: result.summary });

      if (!result.dryRun) await load(room);
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  const sets = data?.sets ?? [];
  const layers = data?.layers ?? [];
  const notes = data?.notes ?? [];
  const shapes = sets.filter((set) => set.shapes > 0).length;

  return (
    <div className="chests" data-collision-panel="true">
      <div className="chests__head">
        <label className="chests__pick">
          <span>Room</span>
          <select
            value={room}
            data-collision-room="true"
            onChange={(event) => {
              setRoom(event.target.value);
              void load(event.target.value);
            }}
            disabled={busy || rooms.length === 0}
          >
            <option value="">Pick a room</option>
            {rooms.map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </label>

        {data?.room && (
          <span className="mono">
            {data.mapWidth}×{data.mapHeight} tiles · {data.collisionCells} colliding cell(s) · {data.shapes} shape(s) ·{" "}
            {data.milliseconds} ms
          </span>
        )}
      </div>

      {error && (
        <div className="note note--error" data-collision-error="true">
          {error}
        </div>
      )}

      {!data?.room && !error && <div className="note">{data?.note ?? "Pick a room to read its collision."}</div>}

      {data?.room && (
        <div className="chest-card start-add" data-collision-edit="true">
          <header className="chest-card__head">
            <h3>Collision of {data.room}</h3>
            <span className="chip">CollisionThickness</span>
          </header>

          <div className="chest-card__field">
            <div className="sheet-field__head">
              <span className="sheet-field__label">Thickness</span>
              <span className="sheet-field__name mono">{data.room}_FG.uasset</span>
              <span className="kind kind--name">number</span>
            </div>
            <div className="sheet-field__value">
              <input
                value={thickness}
                inputMode="decimal"
                data-collision-thickness="true"
                onChange={(event) => setThickness(event.target.value)}
              />
            </div>
          </div>

          <div className="note mono">
            The map is {data.mapWidth}×{data.mapHeight} tiles of {data.tileWidth}×{data.tileHeight} · {(data.bytes ?? 0).toLocaleString()} bytes ·{" "}
            {shapes} tile set(s) with shapes
          </div>

          <button className="btn btn--sm" disabled={busy} data-collision-set="true" onClick={() => void save()}>
            {dryRun ? "Check only" : "Set thickness"}
          </button>
        </div>
      )}

      {last && (
        <div className="note note--ok" data-collision-written={last.room}>
          <strong>{last.summary}</strong>
          <div className="mono">
            {last.proved ? "the copy reads back the thickness" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      {data?.room && (
        <div className="collision__rows">
          {layers.map((layer) => (
            <div className="collision__row" key={layer.name} data-collision-layer={layer.name}>
              <span className="mono">{layer.name}</span>
              <span className="mono">{layer.collides ? "collides" : "no collision flag"}</span>
              <span className="mono">
                {layer.used} of {layer.cells} cell(s)
              </span>
              <span className="mono">{layer.collisionCells} with a shape</span>
              <span className="mono">{layer.sets.join(" · ") || "no tile set"}</span>
            </div>
          ))}
        </div>
      )}

      {data?.room && sets.length > 0 && (
        <div className="note mono">
          {sets.map((set) => `${set.name} ${set.widthInTiles}×${set.heightInTiles}, ${set.tilesWithShapes} tiles with ${set.shapes} shape(s)`).join(" · ")}
        </div>
      )}

      {data?.room && notes.length > 0 && <div className="note">{notes.join(" ")}</div>}

      {data?.note && data.room && <div className="note">{data.note}</div>}
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
