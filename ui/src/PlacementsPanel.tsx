import { useEffect, useState } from "react";
import { api } from "./api";
import type { PlacementsResult, PlacementWriteResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The enemy placeholders of one room and the palette of enemy names the game
/// knows. A placement copies a placeholder already in the room and sets the enemy it
/// spawns; the copy, the property write and the read-back are the room editor's.
/// </summary>
export function PlacementsPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<PlacementsResult | null>(null);
  const [room, setRoom] = useState<string>("");
  const [spawn, setSpawn] = useState<string>("Skeleton");
  const [weight, setWeight] = useState<string>("");
  const [place, setPlace] = useState({ x: "0", y: "0", z: "0" });
  const [last, setLast] = useState<PlacementWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(next?: string) {
    setBusy(true);

    try {
      const result = await api.placements(next);
      setData(result);

      if (next && next !== room) {
        setRoom(next);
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

  async function add() {
    const source = data?.placements[0]?.actor;

    if (!source) {
      const text = "This room holds no placeholder to copy, so no enemy can be placed here.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    const x = Number(place.x);
    const y = Number(place.y);
    const z = Number(place.z);

    if (!Number.isFinite(x) || !Number.isFinite(y) || !Number.isFinite(z)) {
      const text = "A placement needs a number for x, y and z, in centimetres.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.placementAdd(room, source, spawn, Number(weight || "0") || 0, x, y, z, dryRun);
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

  return (
    <div className="chests" data-placements-panel="true">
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
            {data.room ? `${data.placements.length} placeholder(s) · ${data.enemies.length} enemy name(s)` : `${data.rooms.length} room(s) in the open layout`}
          </span>
        )}

        <button className="btn btn--ghost btn--sm" onClick={() => void load(room || undefined)} disabled={busy}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-placements-error="true">
          {error}
        </div>
      )}

      {!data && !error && <div className="note">Reading the room list…</div>}

      {data && !data.room && <div className="note">{data.note}</div>}

      <div className="chests__cards">
        {(data?.placements ?? []).map((item) => (
          <article className="chest-card" key={item.actor} data-placement={item.actor}>
            <header className="chest-card__head">
              <h3>{item.actor}</h3>
              <span className="chip">BP_EnemyPlaceholder</span>
            </header>

            <div className="chest-card__read">
              <div className="sheet-field__head">
                <span className="sheet-field__label">Spawns</span>
                <span className="sheet-field__name mono">DefaultSpawn</span>
                <span className="kind kind--name">name</span>
              </div>
              <span className="sheet-field__read mono">{item.spawn || "not set in this actor"}</span>
            </div>

            <div className="chest-card__read">
              <div className="sheet-field__head">
                <span className="sheet-field__label">Weight</span>
                <span className="sheet-field__name mono">DefaultWeight</span>
                <span className="kind kind--other">read only here</span>
              </div>
              <span className="sheet-field__read mono">{item.weight}</span>
            </div>

            <div className="chest-card__read">
              <div className="sheet-field__head">
                <span className="sheet-field__label">Place</span>
                <span className="sheet-field__name mono">RelativeLocation</span>
                <span className="kind kind--other">read only</span>
              </div>
              <span className="sheet-field__read mono">
                ({show(item.x)}, {show(item.y)}, {show(item.z)})
              </span>
            </div>
          </article>
        ))}
      </div>

      {data?.room && (
        <div className="chest-card start-add" data-placement-add="true">
          <header className="chest-card__head">
            <h3>Place an enemy</h3>
            <span className="chip">copy of {data.placements[0]?.actor ?? "no placeholder"}</span>
          </header>

          <div className="chest-card__field">
            <div className="sheet-field__head">
              <span className="sheet-field__label">Enemy</span>
              <span className="sheet-field__name mono">DefaultSpawn</span>
              <span className="kind kind--name">row of DT_EnemyParameter</span>
            </div>
            <div className="sheet-field__value">
              <select value={spawn} onChange={(event) => setSpawn(event.target.value)} data-placement-enemy="true">
                {(data.enemies.length === 0 ? [spawn] : data.enemies).map((name) => (
                  <option key={name} value={name}>
                    {name}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="chest-card__field">
            <div className="sheet-field__head">
              <span className="sheet-field__label">Weight</span>
              <span className="sheet-field__name mono">DefaultWeight</span>
            </div>
            <div className="sheet-field__value">
              <input value={weight} spellCheck={false} placeholder="leave empty for the actor's own" onChange={(event) => setWeight(event.target.value)} />
            </div>
          </div>

          {(["x", "y", "z"] as const).map((part) => (
            <div className="chest-card__field" key={part} data-placement-place={part}>
              <div className="sheet-field__head">
                <span className="sheet-field__label">Place, {part.toUpperCase()}</span>
                <span className="sheet-field__name mono">RelativeLocation.{part}</span>
              </div>
              <div className="sheet-field__value">
                <input value={place[part]} spellCheck={false} onChange={(event) => setPlace({ ...place, [part]: event.target.value })} />
              </div>
            </div>
          ))}

          <button className="btn btn--sm" disabled={busy || data.placements.length === 0} data-placement-add-move="true" onClick={() => void add()}>
            {dryRun ? "Check only" : "Place enemy"}
          </button>
        </div>
      )}

      {last && (
        <div className="note note--ok" data-placement-written={last.placed}>
          <strong>{last.summary}</strong>
          <div className="mono">
            {last.proved ? "the copy reads back the enemy at the place" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      <div className="note">
        A placement needs a placeholder in the room to copy: the panel takes its class, place and sprite, then sets{" "}
        <span className="mono">DefaultSpawn</span> to an enemy the game lists. The gate does not check every placeholder&apos;s enemy: that is one more read
        of the package for each placeholder, and the gate reads the packages it names once.
      </div>
    </div>
  );
}

function show(value: number) {
  return String(Number(value.toFixed(3)));
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
