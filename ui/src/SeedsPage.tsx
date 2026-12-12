import { useEffect, useState } from "react";
import { api } from "./api";
import type { SeedPickResult, SeedsResult } from "./types";

type Props = {
  onNotice: (notice: { kind: "ok" | "error"; text: string } | null) => void;
  onOpenMap: () => void;
  refresh: () => Promise<void>;
};

/// <summary>Pick a seed, see the map it makes, and keep the good ones.</summary>
export function SeedsPage({ onNotice, onOpenMap, refresh }: Props) {
  const [text, setText] = useState("");
  const [pick, setPick] = useState<SeedPickResult | null>(null);
  const [kept, setKept] = useState<SeedsResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function loadKept() {
    try {
      setKept(await api.seeds());
    } catch (problem) {
      setError(problem instanceof Error ? problem.message : String(problem));
    }
  }

  useEffect(() => {
    void loadKept();
  }, []);

  async function pickNow() {
    const value = text.trim();

    if (value.length === 0) return;

    setBusy(true);

    try {
      const result = await api.seed(value);
      setPick(result);
      setError(null);
    } catch (problem) {
      setPick(null);
      const message = problem instanceof Error ? problem.message : String(problem);
      setError(message);
      onNotice({ kind: "error", text: message });
    } finally {
      setBusy(false);
    }
  }

  async function openIt() {
    const value = text.trim();

    if (value.length === 0) return;

    setBusy(true);

    try {
      const result = await api.seedOpen(value);
      setPick(result.pick);
      await refresh();
      onOpenMap();
      onNotice({ kind: "ok", text: `opened ${result.pick.file}` });
    } catch (problem) {
      const message = problem instanceof Error ? problem.message : String(problem);
      setError(message);
      onNotice({ kind: "error", text: message });
    } finally {
      setBusy(false);
    }
  }

  async function keepIt() {
    const value = text.trim();

    if (value.length === 0) return;

    setBusy(true);

    try {
      const result = await api.seedKeep(value);
      setKept(result.seeds);
      setError(null);
      onNotice({ kind: "ok", text: `kept ${result.kept.text}: it picks ${result.kept.layout}` });
    } catch (problem) {
      const message = problem instanceof Error ? problem.message : String(problem);
      setError(message);
      onNotice({ kind: "error", text: message });
    } finally {
      setBusy(false);
    }
  }

  async function forget(seed: string) {
    setBusy(true);

    try {
      setKept(await api.seedForget(seed));
      onNotice({ kind: "ok", text: `forgot ${seed}` });
    } catch (problem) {
      const message = problem instanceof Error ? problem.message : String(problem);
      setError(message);
      onNotice({ kind: "error", text: message });
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="content-page" data-seeds-page="true">
      <header className="content-page__head">
        <div>
          <h2>Seeds</h2>
          <p className="content-page__blurb">
            A seed text picks one layout from the Maps folder. Pick one, open the map it makes, and keep the ones
            worth another run.
          </p>
        </div>

        {kept && (
          <span className="chip" data-seeds-count={kept.count}>
            <strong>{kept.count}</strong> kept
            <span>· order {kept.orderProven ? "proven" : "unproven"}</span>
          </span>
        )}
      </header>

      <div className="note note--warn" data-seed-order="unproven">
        <strong>The pool order is not proven.</strong>{" "}
        {(pick?.note ?? kept?.note) || "The pool is in the order the folder reader returns. One game run with a known seed confirms it."}
      </div>

      <div className="content-page__add">
        <input
          type="text"
          value={text}
          spellCheck={false}
          placeholder="a seed text, such as my-run-7"
          aria-label="seed text to pick"
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === "Enter") void pickNow();
          }}
        />
        <button className="btn btn--sm" onClick={() => void pickNow()} disabled={busy || text.trim().length === 0}>
          Pick
        </button>
      </div>

      {error && <div className="note note--error" data-seeds-error="true">{error}</div>}

      {pick && (
        <div className="seed-card" data-seed-pick={pick.file}>
          <div className="seed-card__head">
            <strong>{pick.file}</strong>
            <span className="mono">seed {pick.seed}</span>
          </div>
          <div className="shelf-row__meta mono">
            index {pick.index} of {pick.pool.length} · {pick.folder}
          </div>
          <div className="shelf-row__actions">
            <button className="btn btn--sm" onClick={() => void openIt()} disabled={busy}>
              Open that map
            </button>
            <button className="btn btn--ghost btn--sm" onClick={() => void keepIt()} disabled={busy}>
              Keep this one
            </button>
          </div>
        </div>
      )}

      {kept && kept.seeds.length === 0 && (
        <div className="note" data-seeds-empty="true">
          No seed is kept yet. Press <strong>Pick</strong>, then <strong>Keep this one</strong>.
        </div>
      )}

      {kept && kept.seeds.length > 0 && (
        <div className="shelf">
          {kept.seeds.map((seed) => (
            <div className="shelf-row" key={seed.text} data-seed-row={seed.text}>
              <div className="shelf-row__head">
                <strong>{seed.text}</strong>
                <span className="shelf-row__note">{seed.layout}</span>
              </div>
              <div className="shelf-row__meta mono">
                seed {seed.seed} · {seed.orderProven ? "order proven" : "order unproven"} · kept {new Date(seed.keptAt).toLocaleDateString()}
              </div>
              <div className="shelf-row__actions">
                <button
                  className="btn btn--ghost btn--sm"
                  onClick={() => {
                    setText(seed.text);
                    void api.seed(seed.text).then(setPick).catch(() => undefined);
                  }}
                  disabled={busy}
                >
                  Show it again
                </button>
                <button className="btn btn--danger btn--sm" onClick={() => void forget(seed.text)} disabled={busy}>
                  Forget
                </button>
              </div>
            </div>
          ))}
        </div>
      )}
    </section>
  );
}
