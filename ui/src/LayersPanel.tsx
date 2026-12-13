import { useEffect, useState } from "react";
import { api } from "./api";
import type { Layer, LayersResult, LayerWriteResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The layers of one room, read from the room package. A layer is a BP_RoomLayer
/// actor whose tile-map part holds the place: the room stacks a background and a
/// foreground piece with it. The actor itself has no place, so this panel shows and
/// moves the tile-map part. A move goes to a copy of the package and is read back.
/// </summary>
export function LayersPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<LayersResult | null>(null);
  const [room, setRoom] = useState<string>("");
  const [draft, setDraft] = useState<Record<string, { x: string; y: string; z: string }>>({});
  const [last, setLast] = useState<LayerWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(next?: string) {
    setBusy(true);

    try {
      const result = await api.layers(next);
      setData(result);

      if (next && next !== room) {
        setRoom(next);
        setDraft({});
        setLast(null);
      }

      setError(null);
    } catch (problem) {
      setError(describe(problem));
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load();
    // One read when the panel opens; every later read is the room picker.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  function values(layer: Layer) {
    return draft[layer.actor] ?? { x: show(layer.x), y: show(layer.y), z: show(layer.z) };
  }

  function edit(layer: Layer, part: "x" | "y" | "z", value: string) {
    setDraft({ ...draft, [layer.actor]: { ...values(layer), [part]: value } });
  }

  async function move(layer: Layer) {
    const place = values(layer);
    const x = Number(place.x);
    const y = Number(place.y);
    const z = Number(place.z);

    if (!Number.isFinite(x) || !Number.isFinite(y) || !Number.isFinite(z)) {
      const text = `${layer.actor} needs a number for x, y and z, in centimetres.`;
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.layerMove(room, layer.actor, x, y, z, dryRun);
      setLast(result);
      setDraft((all) => {
        const next = { ...all };
        delete next[layer.actor];
        return next;
      });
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

  return (
    <div className="chests" data-layers-panel="true">
      <div className="chests__head">
        <label className="chests__pick">
          <span>Room</span>
          <select value={room} onChange={(event) => void load(event.target.value)} disabled={busy || (data?.rooms.length ?? 0) === 0}>
            <option value="">Pick a room</option>
            {(data?.rooms ?? []).map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </label>

        {data && (
          <span className="mono">
            {data.room ? `${data.layers.length} layer(s) · ${Math.round((data.bytes ?? 0) / 1024)} kB` : `${data.rooms.length} room(s) in the open layout`}
          </span>
        )}

        <button className="btn btn--ghost btn--sm" onClick={() => void load(room || undefined)} disabled={busy}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-layers-error="true">
          {error}
        </div>
      )}

      {!data && !error && <div className="note">Reading the room list…</div>}

      {data && !data.room && <div className="note">{data.note}</div>}

      {data?.room && data.layers.length === 0 && <div className="note">{data.note || "This room holds no layer actor."}</div>}

      <div className="chests__cards">
        {(data?.layers ?? []).map((layer) => {
          const place = values(layer);

          return (
            <article className="chest-card" key={layer.actor} data-layer={layer.actor}>
              <header className="chest-card__head">
                <h3>{layer.actor}</h3>
                <span className="chip">BP_RoomLayer</span>
              </header>

              <div className="chest-card__read">
                <div className="sheet-field__head">
                  <span className="sheet-field__label">Tile map</span>
                  <span className="sheet-field__name mono">TileMap</span>
                  <span className="kind kind--other">read only</span>
                </div>
                <span className="sheet-field__read mono">{layer.tileMap || "not set in this actor"}</span>
              </div>

              {(["x", "y", "z"] as const).map((part) => (
                <div className="chest-card__field" key={part} data-layer-field={`${layer.actor}.${part}`}>
                  <div className="sheet-field__head">
                    <span className="sheet-field__label">Place, {part.toUpperCase()}</span>
                    <span className="sheet-field__name mono">RelativeLocation.{part}</span>
                    <span className="kind kind--name">number</span>
                  </div>
                  <div className="sheet-field__value">
                    <input
                      value={place[part]}
                      spellCheck={false}
                      onChange={(event) => edit(layer, part, event.target.value)}
                      onKeyDown={(event) => {
                        if (event.key === "Enter") void move(layer);
                      }}
                    />
                  </div>
                </div>
              ))}

              <button
                className="btn btn--sm"
                disabled={busy}
                data-layer-move={layer.actor}
                onClick={() => void move(layer)}
              >
                {dryRun ? "Check only" : "Move layer"}
              </button>
            </article>
          );
        })}
      </div>

      {last && (
        <div className="note note--ok" data-layer-written={last.actor}>
          <strong>{last.summary}</strong>
          <div className="mono">
            {last.proved ? "the copy reads back the place" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      <div className="note">
        A layer has no place of its own: its <span className="mono">PaperTileMap</span> part holds the place. Moving the layer moves that part, in a copy of
        the room package. The gate reads the room packages when a layout is named, and it checks chest flags there.
      </div>
    </div>
  );
}

/// A place is a float with a long tail in the package; three places are enough to read.
function show(value: number) {
  return String(Number(value.toFixed(3)));
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
