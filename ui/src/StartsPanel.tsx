import { useEffect, useState } from "react";
import { api } from "./api";
import type { StartsResult, StartWriteResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The player starts of one room and the door links the logic table names for it.
/// A start is copied from a start already in the room and moved to a place; the
/// copy and the read-back are the room editor's. The room's DoorList is an array
/// this build reads but does not name the entries of, so door links are shown, not
/// made.
/// </summary>
export function StartsPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<StartsResult | null>(null);
  const [room, setRoom] = useState<string>("");
  const [place, setPlace] = useState({ x: "0", y: "0", z: "0" });
  const [last, setLast] = useState<StartWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(next?: string) {
    setBusy(true);

    try {
      const result = await api.starts(next);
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
    const source = data?.starts[0]?.actor;

    if (!source) {
      const text = "This room holds no start to copy. The gate reports a room with no start.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    const x = Number(place.x);
    const y = Number(place.y);
    const z = Number(place.z);

    if (!Number.isFinite(x) || !Number.isFinite(y) || !Number.isFinite(z)) {
      const text = "A start needs a number for x, y and z, in centimetres.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.startAdd(room, source, x, y, z, dryRun);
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
    <div className="chests" data-starts-panel="true">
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
            {data.room ? `${data.starts.length} start(s) · ${data.doors.length} door link(s)` : `${data.rooms.length} room(s) in the open layout`}
          </span>
        )}

        <button className="btn btn--ghost btn--sm" onClick={() => void load(room || undefined)} disabled={busy}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-starts-error="true">
          {error}
        </div>
      )}

      {!data && !error && <div className="note">Reading the room list…</div>}

      {data && !data.room && <div className="note">{data.note}</div>}

      <div className="chests__cards">
        {(data?.starts ?? []).map((start) => (
          <article className="chest-card" key={start.actor} data-start={start.actor}>
            <header className="chest-card__head">
              <h3>{start.actor}</h3>
              <span className="chip">BP_PlayerStart</span>
            </header>

            {(["x", "y", "z"] as const).map((part) => (
              <div className="chest-card__read" key={part}>
                <div className="sheet-field__head">
                  <span className="sheet-field__label">Place, {part.toUpperCase()}</span>
                  <span className="sheet-field__name mono">RelativeLocation.{part}</span>
                  <span className="kind kind--other">read only</span>
                </div>
                <span className="sheet-field__read mono">{show(start[part])}</span>
              </div>
            ))}
          </article>
        ))}
      </div>

      {data?.room && (
        <div className="chest-card start-add" data-start-add="true">
          <header className="chest-card__head">
            <h3>Add a start</h3>
            <span className="chip">copy of {data.starts[0]?.actor ?? "no start"}</span>
          </header>

          {(["x", "y", "z"] as const).map((part) => (
            <div className="chest-card__field" key={part} data-start-place={part}>
              <div className="sheet-field__head">
                <span className="sheet-field__label">New place, {part.toUpperCase()}</span>
                <span className="sheet-field__name mono">RelativeLocation.{part}</span>
              </div>
              <div className="sheet-field__value">
                <input value={place[part]} spellCheck={false} onChange={(event) => setPlace({ ...place, [part]: event.target.value })} />
              </div>
            </div>
          ))}

          <button className="btn btn--sm" disabled={busy || data.starts.length === 0} data-start-add-move="true" onClick={() => void add()}>
            {dryRun ? "Check only" : "Add start"}
          </button>
        </div>
      )}

      {last && (
        <div className="note note--ok" data-start-written={last.placed}>
          <strong>{last.summary}</strong>
          <div className="mono">
            {last.proved ? "the copy reads back one more start at the place" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      <div className="note" data-door-links="true">
        <strong>Door links, read only.</strong>{" "}
        {data?.room ? (
          data.doors.length === 0 ? (
            <>No `DT_LogicParameter` row names a door of {data.room}. </>
          ) : (
            <>
              {data.doors.length} row(s) in `DT_LogicParameter`: {data.doors.map((door) => `${door.row} → ${door.target || "no target"}`).join(", ")}.{" "}
            </>
          )
        ) : (
          <>Pick a room to see its door links. </>
        )}
        A door is linked through the room row&apos;s `DoorList`, which is an array this build reads but does not name the entries of, so this panel shows
        the links and writes none.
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
