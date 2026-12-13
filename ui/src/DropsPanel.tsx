import { useEffect, useMemo, useState } from "react";
import { api } from "./api";
import type { DropField, DropWriteResult, DropsResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The drop tables as one grid: a row is an item, a column is a value, and a cell
/// is written to a copy and read back. The enemy table names items; the candle and
/// group tables name pickup effects and container groups, so a cell there is not
/// an item row and is never checked as one.
/// </summary>
export function DropsPanel({ onNotice, dryRun }: Props) {
  const [data, setData] = useState<DropsResult | null>(null);
  const [table, setTable] = useState<string>("enemy");
  const [draft, setDraft] = useState<Record<string, string>>({});
  const [last, setLast] = useState<DropWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);

    try {
      setData(await api.drops());
      setError(null);
    } catch (problem) {
      setError(describe(problem));
      setData(null);
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load();
    // One read when the panel opens; every later read is a button.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const current = useMemo(() => data?.tables.find((item) => item.table === table) ?? null, [data, table]);

  const columns = useMemo(() => {
    const names: string[] = [];

    for (const row of current?.rows ?? []) {
      for (const field of row.fields) if (!names.includes(field.name)) names.push(field.name);
    }

    return names;
  }, [current]);

  async function save(row: string, field: DropField) {
    const id = `${row}.${field.name}`;
    const value = draft[id] ?? field.value;

    setBusy(true);

    try {
      const result = await api.dropSet(table, row, field.name, value, dryRun);
      setLast(result);
      setDraft((values) => {
        const next = { ...values };
        delete next[id];
        return next;
      });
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
    <div className="drops" data-drops-panel="true">
      <aside className="drops__rail">
        <div className="tables__rail-title">Drop tables</div>

        {(data?.tables ?? []).map((item) => (
          <button
            key={item.table}
            className={`sheet-card${item.table === table ? " is-active" : ""}`}
            data-drop-table={item.table}
            onClick={() => {
              setTable(item.table);
              setDraft({});
              setLast(null);
            }}
          >
            <strong>{item.title}</strong>
            <span>{item.error ?? `${item.rows.length} rows · ${item.editable} writable value(s)`}</span>
          </button>
        ))}

        {!data && !error && <div className="note">Reading the drop tables…</div>}
      </aside>

      <div className="drops__grid-wrap">
        {error && (
          <div className="note note--error" data-drops-error="true">
            {error}
          </div>
        )}

        {current && (
          <>
            <div className="drops__head">
              <strong>{current.title}</strong>
              <span className="mono">
                {current.rowStruct} · {Math.round(current.bytes / 1024)} kB
              </span>
            </div>

            <div className="drops__grid" role="table" data-drop-rows={current.rows.length}>
              <div className="drops__row is-head" role="row">
                <span className="drops__name" role="columnheader">
                  Row
                </span>
                {columns.map((name) => (
                  <span key={name} role="columnheader" className="drops__cell mono">
                    {name}
                  </span>
                ))}
              </div>

              {current.rows.map((row) => (
                <div className="drops__row" role="row" key={row.name} data-drop-row={row.name}>
                  <span className="drops__name" role="rowheader">
                    {row.name}
                  </span>

                  {columns.map((name) => {
                    const field = row.fields.find((item) => item.name === name);

                    if (!field) return <span className="drops__cell is-empty" key={name} />;

                    const id = `${row.name}.${name}`;
                    const value = draft[id] ?? field.value;
                    const changed = value !== field.value;

                    return (
                      <span className="drops__cell" key={name} data-drop-field={`${row.name}.${name}`}>
                        {field.editable ? (
                          <>
                            <input
                              className={changed ? "is-changed" : ""}
                              value={value}
                              spellCheck={false}
                              onChange={(event) => setDraft({ ...draft, [id]: event.target.value })}
                              onKeyDown={(event) => {
                                if (event.key === "Enter" && changed) void save(row.name, field);
                              }}
                            />
                            <button
                              className={`btn btn--sm${changed ? "" : " btn--ghost"}`}
                              disabled={busy}
                              data-drop-set={`${row.name}.${name}`}
                              onClick={() => void save(row.name, field)}
                            >
                              {dryRun ? "Check" : "Set"}
                            </button>
                          </>
                        ) : (
                          <span className="drops__read mono">{field.value || "not set"}</span>
                        )}
                      </span>
                    );
                  })}
                </div>
              ))}
            </div>

            {last && (
              <div className="note note--ok" data-drop-written={last.row}>
                <strong>{last.summary}</strong>
                <div className="mono">
                  {last.rowsBefore} rows · {last.bytesBefore} → {last.bytesAfter} bytes · every other row unchanged{" "}
                  {String(last.sameRows)}
                </div>
                <div className="mono">{last.dryRun ? "a temporary copy, deleted after the check" : `copy ${last.output}`}</div>
              </div>
            )}

            <div className="note">
              {table === "enemy"
                ? "A row is an item and its number is a weight, not a chance out of one. The gate checks that every item named here has an item row."
                : table === "candle"
                  ? "A row is a pickup effect, such as HeartSmall. The game has no item row for these, so the gate does not check them as items."
                  : "A group names a common drop and a rare drop. Phase 42 checks that both names exist in the candle table."}
            </div>
          </>
        )}
      </div>
    </div>
  );
}

function describe(problem: unknown): string {
  return problem instanceof Error ? problem.message : String(problem);
}
