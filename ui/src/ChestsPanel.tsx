import { useEffect, useState } from "react";
import { api } from "./api";
import type { Chest, ChestWriteResult, ChestsResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The chests of one room, read from the room package: the flag a chest sets when it
/// opens, which way it faces, and the mimic chance. A value is written to a copy of
/// the package and read back. MimicChance is a shape this build does not read, so it
/// is shown and never written.
/// </summary>
export function ChestsPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<ChestsResult | null>(null);
  const [room, setRoom] = useState<string>("");
  const [draft, setDraft] = useState<Record<string, string>>({});
  const [last, setLast] = useState<ChestWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(next?: string) {
    setBusy(true);

    try {
      const result = await api.chests(next);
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

  async function save(chest: Chest, field: string, value: string) {
    const id = `${chest.actor}.${field}`;

    setBusy(true);

    try {
      const result = await api.chestSet(room, chest.actor, field, value, dryRun);
      setLast(result);
      setDraft((values) => {
        const next = { ...values };
        delete next[id];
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
    <div className="chests" data-chests-panel="true">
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
            {data.room ? `${data.chests.length} chest(s) · ${Math.round((data.bytes ?? 0) / 1024)} kB` : `${data.rooms.length} room(s) in the open layout`}
          </span>
        )}

        <button className="btn btn--ghost btn--sm" onClick={() => void load(room || undefined)} disabled={busy}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-chests-error="true">
          {error}
        </div>
      )}

      {!data && !error && <div className="note">Reading the room list…</div>}

      {data && !data.room && <div className="note">{data.note}</div>}

      {data?.room && data.chests.length === 0 && <div className="note">{data.note || "This room holds no chest actor."}</div>}

      <div className="chests__cards">
        {(data?.chests ?? []).map((chest) => (
          <article className="chest-card" key={chest.actor} data-chest={chest.actor}>
            <header className="chest-card__head">
              <h3>{chest.actor}</h3>
              <span className="chip">BP_ItemChest</span>
            </header>

            <Field
              chest={chest}
              name="EventFlag"
              label="Chest event flag"
              value={draft[`${chest.actor}.EventFlag`] ?? chest.eventFlag}
              busy={busy}
              dryRun={dryRun}
              onChange={(value) => setDraft({ ...draft, [`${chest.actor}.EventFlag`]: value })}
              onSet={(value) => void save(chest, "EventFlag", value)}
            />

            <Field
              chest={chest}
              name="IsFacingLeft"
              label="Facing left"
              value={draft[`${chest.actor}.IsFacingLeft`] ?? String(chest.facingLeft ?? "")}
              busy={busy}
              dryRun={dryRun}
              onChange={(value) => setDraft({ ...draft, [`${chest.actor}.IsFacingLeft`]: value })}
              onSet={(value) => void save(chest, "IsFacingLeft", value)}
            />

            <div className="chest-card__read">
              <div className="sheet-field__head">
                <span className="sheet-field__label">Chance it is a mimic</span>
                <span className="sheet-field__name mono">MimicChance</span>
                <span className="kind kind--other">read only</span>
              </div>
              <span className="sheet-field__read mono">
                {chest.mimicReadable ? chest.mimicChance : "a shape this build does not read"}
              </span>
            </div>

            <div className="chest-card__read">
              <div className="sheet-field__head">
                <span className="sheet-field__label">Sprite</span>
                <span className="sheet-field__name mono">Sprite</span>
                <span className="kind kind--object">object</span>
              </div>
              <span className="sheet-field__read mono">{chest.sprite || "not set in this actor"}</span>
            </div>
          </article>
        ))}
      </div>

      {last && (
        <div className="note note--ok" data-chest-written={last.actor}>
          <strong>{last.summary}</strong>
          <div className="mono">
            {last.proved ? "the copy reads back the value" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      <div className="note">
        A chest is an actor in the room package. Its <span className="mono">EventFlag</span> is the flag the game sets when it opens; the gate
        reads no room package, so it cannot check every chest, and says so.
      </div>
    </div>
  );
}

function Field({
  chest,
  name,
  label,
  value,
  busy,
  dryRun,
  onChange,
  onSet,
}: {
  chest: Chest;
  name: string;
  label: string;
  value: string;
  busy: boolean;
  dryRun: boolean;
  onChange: (value: string) => void;
  onSet: (value: string) => void;
}) {
  return (
    <div className="chest-card__field" data-chest-field={`${chest.actor}.${name}`}>
      <div className="sheet-field__head">
        <span className="sheet-field__label">{label}</span>
        <span className="sheet-field__name mono">{name}</span>
        <span className="kind kind--name">value</span>
      </div>

      <div className="sheet-field__value">
        <input value={value} spellCheck={false} onChange={(event) => onChange(event.target.value)} onKeyDown={(event) => {
          if (event.key === "Enter") onSet(value);
        }} />
        <button className="btn btn--sm" disabled={busy} data-chest-set={`${chest.actor}.${name}`} onClick={() => onSet(value)}>
          {dryRun ? "Check" : "Set"}
        </button>
      </div>
    </div>
  );
}

function describe(problem: unknown): string {
  return problem instanceof Error ? problem.message : String(problem);
}
