import { useEffect, useState } from "react";
import { api } from "./api";
import type { FlagResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// One row per flag: the save's word on it, and the assets that name it. A flag the
/// save holds with no asset, and an asset whose flag the save never set, are the two
/// rows a person hunts when progression breaks, so they are marked. Nothing is written.
/// </summary>
export function FlagsPanel({ onNotice }: Props) {
  const [data, setData] = useState<FlagResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [only, setOnly] = useState(false);

  async function load() {
    setBusy(true);

    try {
      const result = await api.flags();
      setData(result);
      setError(null);
      onNotice({ kind: "ok", text: result.sum });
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
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const pairs = (data?.pairs ?? []).filter((pair) => !only || pair.note.length > 0);

  return (
    <div className="chests" data-flags-panel="true">
      <div className="chests__head">
        <span className="mono">
          {data?.saveFlags ?? 0} flag(s) in the save · {data?.eventAssets ?? 0} event asset(s) · {data?.logicRows ?? 0} logic row(s),{" "}
          {data?.logicFlagFields ?? 0} of them with a flag field · {data?.milliseconds ?? 0} ms
        </span>
        <label className="chests__pick">
          <span>Orphans only</span>
          <input type="checkbox" checked={only} data-flags-only="true" onChange={(event) => setOnly(event.target.checked)} />
        </label>
        <button className="btn btn--sm" disabled={busy} data-flags-read="true" onClick={() => void load()}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-flags-error="true">
          {error}
        </div>
      )}

      {data && (
        <>
          <div className="note" data-flags-sum="true">
            {data.sum}
          </div>

          <div className="collision__rows" data-flags-list="true">
            {pairs.map((pair) => (
              <div
                className={`flipbook__frame${pair.note.length > 0 ? " flags__orphan" : ""}`}
                key={pair.name}
                data-flag={pair.name}
                data-flag-state={pair.inSave ? "set" : "unset"}
              >
                <div className="collision__row">
                  <span className="mono">{pair.name}</span>
                  <span className="mono">{pair.inSave ? "in the save" : "not in the save"}</span>
                </div>
                <div className="note mono">{pair.assets.length > 0 ? pair.assets.join(" · ") : "no asset names it"}</div>
                {pair.note && <div className="note">{pair.note}</div>}
              </div>
            ))}
          </div>

          <div className="note">
            The logic table is read too, and it pairs with no flag: all {data.logicRows} rows are named after a room or a door and hold a target,
            so no row holds a flag. That is why the pairing here is the save against the room events. A flag whose name the game builds at run time
            would look absent here; nothing in this save shows such a name, and this build says what it finds rather than guessing.
          </div>

          <div className="note mono">{data.savePath}</div>
        </>
      )}
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
