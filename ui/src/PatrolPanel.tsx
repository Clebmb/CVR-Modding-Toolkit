import { useEffect, useState } from "react";
import { api } from "./api";
import type { PatrolResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// The patrol tasks of the game's behaviour trees. A tree is a BT_* package; a patrol
/// task is a node of that tree, and its numbers are the numbers its own blueprint
/// (BTT_*) holds. This view is read only: the numbers live in a blueprint, and this
/// build does not write a blueprint.
/// </summary>
export function PatrolPanel({ onNotice }: Props) {
  const [data, setData] = useState<PatrolResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function load() {
    setBusy(true);

    try {
      const result = await api.patrol();
      setData(result);
      setError(null);
      onNotice({ kind: "ok", text: `${result.trees.length} tree(s) hold a patrol task, read in ${result.milliseconds} ms.` });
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

  const trees = data?.trees ?? [];

  return (
    <div className="chests" data-patrol-panel="true">
      <div className="chests__head">
        <span className="mono">
          {trees.length} tree(s) with a patrol task · {data?.milliseconds ?? 0} ms
        </span>
        <button className="btn btn--sm" disabled={busy} data-patrol-read="true" onClick={() => void load()}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-patrol-error="true">
          {error}
        </div>
      )}

      {!busy && trees.length === 0 && !error && (
        <div className="note">No behaviour tree in this game names a patrol. Each tree file is read, so this answer is real.</div>
      )}

      {trees.map((tree) => (
        <div className="chest-card" key={tree.path} data-patrol-tree={tree.name}>
          <header className="chest-card__head">
            <h3>{tree.name}</h3>
            <span className="chip">
              {tree.patrolTasks} patrol task(s) of {tree.nodes} node(s)
            </span>
          </header>

          <div className="note mono">
            {tree.path} · {(tree.bytes ?? 0).toLocaleString()} bytes
          </div>

          {tree.patrolNodes.map((node) => (
            <div className="patrol__task" key={node.name} data-patrol-task={node.name}>
              <div className="collision__row">
                <span className="mono">{node.name}</span>
                <span className="mono">{node.kind}</span>
                <span className="mono">{node.class}</span>
                <span className="mono">{node.parent ? `under ${node.parent}` : "no parent"}</span>
              </div>

              {node.values.length > 0 ? (
                <div className="patrol__values">
                  {node.values.map((value) => (
                    <div className="collision__row" key={value.name} data-patrol-value={value.name}>
                      <span className="mono">{value.name}</span>
                      <span className="mono">{value.value}</span>
                    </div>
                  ))}
                </div>
              ) : (
                <div className="note">This task holds no number this build can read.</div>
              )}
            </div>
          ))}

          {tree.note && <div className="note">{tree.note}</div>}

        </div>
      ))}

      {data?.notes && data.notes.length > 0 && <div className="note">{data.notes.join(" ")}</div>}

      <div className="note">
        The numbers above are the defaults of the task&apos;s own blueprint, a BTT_* package beside the tree. This build reads them and writes
        no blueprint, so no patrol value can be changed here.
      </div>
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
