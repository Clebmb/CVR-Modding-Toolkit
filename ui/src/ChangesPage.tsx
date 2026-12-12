import { useEffect, useState } from "react";
import { api } from "./api";
import type { ChangeSnapshot, ChangesResult } from "./types";

type Props = {
  onNotice: (notice: { kind: "ok" | "error"; text: string } | null) => void;
  onChanged: () => Promise<void>;
};

/// <summary>The edited layout beside its file, room by room, with a revert for each.</summary>
export function ChangesPage({ onNotice, onChanged }: Props) {
  const [changes, setChanges] = useState<ChangesResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);

    try {
      setChanges(await api.changes());
      setError(null);
    } catch (problem) {
      setChanges(null);
      setError(problem instanceof Error ? problem.message : String(problem));
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function revertRoom(room: string) {
    setBusy(true);

    try {
      const result = await api.revertRoom(room);
      setChanges(result.changes);
      setError(null);
      onNotice({ kind: "ok", text: `put ${room} back: ${result.was}` });
      await onChanged();
    } catch (problem) {
      const text = problem instanceof Error ? problem.message : String(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  async function revertLayout() {
    if (!window.confirm("Load the layout from its file again? Every edit since it was opened is dropped.")) return;

    setBusy(true);

    try {
      await api.revert();
      await onChanged();
      await load();
      onNotice({ kind: "ok", text: "the layout was loaded from its file again" });
    } catch (problem) {
      const text = problem instanceof Error ? problem.message : String(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="content-page" data-changes-page="true">
      <header className="content-page__head">
        <div>
          <h2>Changes</h2>
          <p className="content-page__blurb">
            The open layout beside the file it came from. This is the same comparison the writer keeps, so a room
            that reads the same here reads the same in the file.
          </p>
        </div>

        <div className="shelf-row__actions">
          <button className="btn btn--ghost btn--sm" onClick={() => void load()} disabled={busy}>
            Refresh
          </button>
          <button className="btn btn--sm" onClick={() => void revertLayout()} disabled={busy || !changes}>
            Revert the whole layout
          </button>
        </div>
      </header>

      {changes && (
        <>
          <div className="content-page__chips">
            <div className="chip" data-changes-count={changes.total}>
              <strong>{changes.total}</strong> change{changes.total === 1 ? "" : "s"}
              <span>· {changes.added} added</span>
              <span>· {changes.removed} removed</span>
              <span>· {changes.moved} moved</span>
              <span>· {changes.changed} changed</span>
            </div>
            <span className="mono content-page__root">against {changes.against}</span>
          </div>
        </>
      )}

      {error && <div className="note note--error" data-changes-error="true">{error}</div>}

      {changes && changes.total === 0 && (
        <div className="note" data-changes-empty="true">
          The layout is the same as its file. Edit a room, and the change shows up here.
        </div>
      )}

      {changes && changes.rooms.length > 0 && (
        <div className="shelf">
          {changes.rooms.map((row) => (
            <div className="shelf-row" key={row.room} data-change-row={row.room}>
              <div className="shelf-row__head">
                <strong>{row.room}</strong>
                <span className="shelf-row__note">{row.kind}</span>
              </div>
              <div className="shelf-row__meta mono">{row.text}</div>

              <table className="diff-table">
                <thead>
                  <tr>
                    <th />
                    <th>In the file</th>
                    <th>In the layout</th>
                  </tr>
                </thead>
                <tbody>
                  <Side label="Place" before={row.before && `${row.before.x}, ${row.before.z}`} after={row.after && `${row.after.x}, ${row.after.z}`} />
                  <Side label="Save room" before={row.before && yesNo(row.before.save)} after={row.after && yesNo(row.after.save)} />
                  <Side label="Size" before={size(row.before)} after={size(row.after)} />
                  <Side label="Type" before={row.before?.type ?? null} after={row.after?.type ?? null} />
                  <Side label="Music" before={row.before?.music || null} after={row.after?.music || null} />
                </tbody>
              </table>

              <div className="shelf-row__actions">
                {row.canRevert ? (
                  <button className="btn btn--sm" onClick={() => void revertRoom(row.room)} disabled={busy}>
                    Put {row.room} back
                  </button>
                ) : (
                  <span className="note" data-change-why={row.room}>{row.why}</span>
                )}
              </div>
            </div>
          ))}
        </div>
      )}
    </section>
  );
}

function Side({ label, before, after }: { label: string; before: string | null; after: string | null }) {
  const differs = before !== after;

  return (
    <tr className={differs ? "diff-table__row is-diff" : "diff-table__row"}>
      <th>{label}</th>
      <td>{before ?? "—"}</td>
      <td>{after ?? "—"}</td>
    </tr>
  );
}

function yesNo(value: boolean): string {
  return value ? "yes" : "no";
}

function size(room: ChangeSnapshot | null): string | null {
  return room && room.width !== null && room.height !== null ? `${room.width} × ${room.height}` : null;
}
