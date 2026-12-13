import { useEffect, useState } from "react";
import { api } from "./api";
import type { InstalledPaksResult } from "./types";

type Props = {
  onNotice: (notice: { kind: "ok" | "error"; text: string } | null) => void;
};

/// <summary>
/// The one list of what this toolkit put in the game's packed file folder, and the one
/// remove. The list reads; the remove asks once before it takes the file away, and the
/// sentence under the list says what puts the pack back.
/// </summary>
export function ModsPage({ onNotice }: Props) {
  const [list, setList] = useState<InstalledPaksResult | null>(null);
  const [pending, setPending] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);

    try {
      const result = await api.installedPaks();
      setList(result);
      setError(null);
    } catch (problem) {
      setError(problem instanceof Error ? problem.message : String(problem));
      setList(null);
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load();
    // One read when the page opens; every later read is a button.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  async function remove(name: string) {
    setBusy(true);

    try {
      const result = await api.pakUndo(name);
      await load();
      onNotice({ kind: "ok", text: result.summary });
      setPending(null);
    } catch (problem) {
      const text = problem instanceof Error ? problem.message : String(problem);
      setError(text);
      onNotice({ kind: "error", text });
      setPending(null);
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="content-page" data-mods-page="true">
      <header className="content-page__head">
        <div>
          <h2>Mods in the game folder</h2>
          <p className="content-page__blurb">
            The packs this toolkit wrote into <span className="mono">Content/Paks</span>. It names only its own files, so
            the game's own packages show as a count and never as a mod. A remove takes one file away and nothing else.
          </p>
        </div>

        {list && (
          <span className="chip" data-mods-count={list.count}>
            <strong>{list.count}</strong> pack{list.count === 1 ? "" : "s"}
            <span>· {list.files} file{list.files === 1 ? "" : "s"} in the folder</span>
            <span>· {list.bytes} bytes</span>
          </span>
        )}
      </header>

      {error && (
        <div className="note note--error" data-mods-error="true">
          {error}
        </div>
      )}

      <div className="content-page__tools">
        <button className="btn btn--sm" onClick={() => void load()} disabled={busy}>
          Read the list again
        </button>
        {list && <span className="mono">{list.paks}</span>}
      </div>

      {list && list.packs.length === 0 && (
        <div className="shelf-empty" data-mods-empty="true">
          <div className="shelf-empty__card">
            <span className="shelf-empty__mark">▦</span>
            <strong>No pack from this toolkit is in the game folder</strong>
            <p>
              A pack goes in from the <em>Packs</em> tab: build it with <span className="mono">cvr text pak</span>, then
              install it. It shows here once it is in the folder.
            </p>
          </div>
        </div>
      )}

      {list && list.packs.length > 0 && (
        <div className="shelf shelf--cards">
          {list.packs.map((pack) => (
            <div className="shelf-row" key={pack.name} data-mod-row={pack.name}>
              <div className="shelf-row__head">
                <strong>{pack.name}</strong>
                <span className="shelf-row__note">{pack.summary}</span>
              </div>
              <div className="shelf-row__meta mono">
                {pack.readable ? `version ${pack.version} · ${pack.entries} file${pack.entries === 1 ? "" : "s"} · ` : ""}
                {pack.bytes} bytes · {new Date(pack.modified).toLocaleString()} · sha256 {pack.sha256.slice(0, 12)}…
              </div>

              {pending === pack.name ? (
                <div className="shelf-row__actions" data-mod-confirm={pack.name}>
                  <span>Remove this one file from the game folder?</span>
                  <button className="btn btn--danger btn--sm" onClick={() => void remove(pack.name)} disabled={busy}>
                    Yes, remove it
                  </button>
                  <button className="btn btn--ghost btn--sm" onClick={() => setPending(null)} disabled={busy}>
                    Cancel
                  </button>
                </div>
              ) : (
                <div className="shelf-row__actions">
                  <button className="btn btn--danger btn--sm" onClick={() => setPending(pack.name)} disabled={busy}>
                    Remove
                  </button>
                </div>
              )}
            </div>
          ))}
        </div>
      )}

      {list && (
        <aside className="note" data-mod-undo="true">
          <strong>Undo</strong>
          <p>{list.undo}</p>
          <p>{list.summary}</p>
        </aside>
      )}
    </section>
  );
}
