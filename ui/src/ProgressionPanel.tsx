import { useEffect, useState } from "react";
import { api } from "./api";
import type { ProgressionResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// What unlocks what: one card per unlock in the save's own order, and under each card
/// the requirement gates it opens. A gate that needs two unlocks shows beside both.
/// This view reads and writes nothing.
/// </summary>
export function ProgressionPanel({ onNotice }: Props) {
  const [data, setData] = useState<ProgressionResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);

    try {
      const result = await api.progression();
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

  return (
    <div className="chests" data-progression-panel="true">
      <div className="chests__head">
        <span className="mono">
          {data?.unlocks ?? 0} unlock(s) · {data?.gates ?? 0} requirement gate(s) · {data?.open ?? 0} open, {data?.closed ?? 0} closed,{" "}
          {data?.unproven ?? 0} unproven · {data?.milliseconds ?? 0} ms
        </span>
        <button className="btn btn--sm" disabled={busy} data-progression-read="true" onClick={() => void load()}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-progression-error="true">
          {error}
        </div>
      )}

      {data && (
        <>
          <div className="note" data-progression-sum="true">
            {data.sum}
          </div>

          <ol className="prog__chain" data-progression-list="true">
            {data.order.map((unlock) => (
              <li className="prog__step" key={unlock.name}>
                <div
                  className={`prog__card${unlock.inSave ? "" : " prog__card--absent"}`}
                  data-unlock={unlock.name}
                  data-unlock-state={unlock.inSave ? "held" : "absent"}
                >
                  <header className="prog__head">
                    <span className="mono prog__name">{unlock.name}</span>
                    <span className="prog__place">
                      {unlock.place} of {data.order.length}
                    </span>
                    <span className="chip">{unlock.inSave ? "in the save" : "not in the save"}</span>
                  </header>

                  {!unlock.hasRow && <div className="note">The progression table holds no row with this name.</div>}
                  {unlock.opens.length === 0 && <div className="note">No requirement row names this unlock.</div>}

                  {unlock.opens.length > 0 && (
                    <div className="prog__gates">
                      {unlock.opens.map((gate) => (
                        <span className={`prog__gate is-${gate.state}`} key={gate.name} data-gate={gate.name} data-gate-state={gate.state}>
                          <span className="mono">{gate.name}</span>
                          <span className="prog__with">{gate.note}</span>
                        </span>
                      ))}
                    </div>
                  )}
                </div>
              </li>
            ))}
          </ol>

          <div className="note">
            A requirement row is the gate: one array item is one way through, names inside it are needed together. {data.gates} gate(s) name{" "}
            {data.unlocks} unlock(s), and every name has a row. Which door or room asks for a gate is not in any table: no table row names a gate, the
            game&apos;s own code holds the names, and this build does not read code. So a gate here says what the save holds, not that a door opens. A gate
            that names an unlock with no row, or a save with no ProgressionList, shows as unproven rather than open.
          </div>

          {data.notes.length > 0 && <div className="note">{data.notes.join(" ")}</div>}
          <div className="note mono">
            {data.progressionTable} · {data.requirementTable} · {data.savePath || "no save"}
          </div>
        </>
      )}
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
