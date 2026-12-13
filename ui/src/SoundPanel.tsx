import { useEffect, useMemo, useState } from "react";
import { api } from "./api";
import type { SoundResult, SoundWriteResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// Which track each room plays. The room's MusicId names a row of the music table;
/// the write is the table engine, and the copy is read back. A track no room plays
/// is shown, not called an error: the game holds tracks for scenes and later areas.
/// </summary>
export function SoundPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<SoundResult | null>(null);
  const [room, setRoom] = useState<string>("");
  const [track, setTrack] = useState<string>("");
  const [query, setQuery] = useState<string>("");
  const [last, setLast] = useState<SoundWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);

    try {
      const result = await api.sound();
      setData(result);

      if (!room && result.rooms.length > 0) {
        const first = result.rooms.find((item) => item.music) ?? result.rooms[0];
        setRoom(first.room);
        setTrack(first.music || result.tracks[0] || "");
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
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const rooms = useMemo(() => {
    const list = data?.rooms ?? [];
    const needle = query.trim().toLowerCase();

    return needle.length === 0 ? list : list.filter((item) => item.room.toLowerCase().includes(needle) || item.music.toLowerCase().includes(needle));
  }, [data, query]);

  const unused = (data?.uses ?? []).filter((use) => use.rooms.length === 0).length;

  async function save() {
    if (!room || !track) {
      const text = "Pick a room and a track first.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.soundSet(room, track, dryRun);
      setLast(result);
      setError(null);
      onNotice({ kind: "ok", text: result.summary });

      if (!result.dryRun) await load();
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="chests" data-sound-panel="true">
      <div className="chests__head">
        <label className="chests__pick">
          <span>Room</span>
          <select
            value={room}
            data-sound-room="true"
            onChange={(event) => {
              setRoom(event.target.value);
              const found = data?.rooms.find((item) => item.room === event.target.value);
              if (found?.music) setTrack(found.music);
            }}
            disabled={busy || (data?.rooms.length ?? 0) === 0}
          >
            {(data?.rooms ?? []).map((item) => (
              <option key={item.room} value={item.room}>
                {item.room} — {item.music || "no track"}
              </option>
            ))}
          </select>
        </label>

        {data && (
          <span className="mono">
            {data.rooms.length} room(s) · {data.tracks.length} track(s) · {unused} track(s) no room plays
          </span>
        )}

        <button className="btn btn--ghost btn--sm" onClick={() => void load()} disabled={busy}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-sound-error="true">
          {error}
        </div>
      )}

      {!data && !error && <div className="note">Reading the room and music tables…</div>}

      {data && (
        <div className="chest-card start-add" data-sound-assign="true">
          <header className="chest-card__head">
            <h3>Track for {room || "a room"}</h3>
            <span className="chip">MusicId</span>
          </header>

          <div className="chest-card__field">
            <div className="sheet-field__head">
              <span className="sheet-field__label">Track</span>
              <span className="sheet-field__name mono">DT_MusicParameter</span>
              <span className="kind kind--name">row</span>
            </div>
            <div className="sheet-field__value">
              <select value={track} onChange={(event) => setTrack(event.target.value)} data-sound-track="true">
                {(data.tracks ?? []).map((name) => (
                  <option key={name} value={name}>
                    {name}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <button className="btn btn--sm" disabled={busy} data-sound-set="true" onClick={() => void save()}>
            {dryRun ? "Check only" : "Set track"}
          </button>
        </div>
      )}

      {last && (
        <div className="note note--ok" data-sound-written={last.room}>
          <strong>{last.summary}</strong>
          <div className="mono">
            {last.proved ? "the copy reads back the track" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      {data && <div className="note">{data.note || "Every room row names a track."}</div>}

      {data && (
        <>
          <div className="chests__head">
            <label className="chests__pick">
              <span>Find a room</span>
              <input value={query} placeholder="DAC_" onChange={(event) => setQuery(event.target.value)} data-sound-find="true" />
            </label>
          </div>

          <div className="sound__rooms">
            {rooms.map((item) => (
              <button
                className={`sound__room${item.room === room ? " is-active" : ""}`}
                key={item.room}
                data-sound-used={item.room}
                onClick={() => { setRoom(item.room); setTrack(item.music || data.tracks[0] || ""); }}
              >
                <span className="mono">{item.room}</span>
                <span className="mono">{item.music || "no track"}</span>
              </button>
            ))}
          </div>

        </>
      )}

      <div className="note">
        A room plays the track its <span className="mono">MusicId</span> names. The gate already refuses a name the music table does not hold; a track no
        room plays is not an error, because the game holds tracks for scenes and for later areas.
      </div>
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
