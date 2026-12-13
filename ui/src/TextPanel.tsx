import { useEffect, useMemo, useState } from "react";
import { api } from "./api";
import type { StringsResult, StringWriteResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
  dryRun: boolean;
};

/// <summary>
/// The three string tables: every key with the text it holds, in file order. One key
/// is edited in a copy of the table, and the copy is read back. A text longer than
/// one line wraps, so nothing is cut.
/// </summary>
export function TextPanel({ onNotice, dryRun }: Props) {
  const [table, setTable] = useState<string>("ST_GameText");
  const [data, setData] = useState<StringsResult | null>(null);
  const [query, setQuery] = useState<string>("");
  const [key, setKey] = useState<string>("");
  const [text, setText] = useState<string>("");
  const [last, setLast] = useState<StringWriteResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(name: string) {
    setBusy(true);

    try {
      const result = await api.strings(name);
      setData(result);

      const first = result.entries[0];
      setKey(first?.key ?? "");
      setText(first?.value ?? "");
      setLast(null);
      setError(null);
    } catch (problem) {
      setError(describe(problem));
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load(table);
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const rows = useMemo(() => {
    const list = data?.entries ?? [];
    const needle = query.trim().toLowerCase();

    if (needle.length === 0) return list;

    return list.filter((entry) => entry.key.toLowerCase().includes(needle) || entry.value.toLowerCase().includes(needle));
  }, [data, query]);

  function pick(entry: { key: string; value: string }) {
    setKey(entry.key);
    setText(entry.value);
    setLast(null);
  }

  async function save() {
    if (!data || !key) {
      const text = "Pick a key first.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.stringsSet(data.name, key, text, dryRun);
      setLast(result);
      setError(null);
      onNotice({ kind: "ok", text: result.summary });

      if (!result.dryRun) await load(data.name);
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="chests" data-text-panel="true">
      <div className="chests__head">
        <label className="chests__pick">
          <span>Table</span>
          <select
            value={table}
            data-text-table="true"
            onChange={(event) => {
              setTable(event.target.value);
              void load(event.target.value);
            }}
            disabled={busy}
          >
            {(data?.tables ?? ["ST_GameText", "ST_SystemText", "ST_ScenarioText", "Game.locres"]).map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </label>

        {data && (
          <span className="mono">
            {data.entries.length} key(s) · table id {data.tableId} · {data.bytes.toLocaleString()} bytes · {data.milliseconds} ms
          </span>
        )}

      </div>

      {error && (
        <div className="note note--error" data-text-error="true">
          {error}
        </div>
      )}

      {!data && !error && <div className="note">Reading the string table…</div>}

      {data && (
        <div className="chest-card start-add" data-text-assign="true">
          <header className="chest-card__head">
            <h3>{key || "a key"}</h3>
            <span className="chip">{data.name === "Game.locres" ? "SimpleString" : "SourceString"}</span>
          </header>

          <div className="chest-card__field">
            <div className="sheet-field__head">
              <span className="sheet-field__label">Text</span>
              <span className="sheet-field__name mono">
                {data.name === "Game.locres" ? key : data.name + "." + key}
              </span>
              <span className="kind kind--name">string</span>
            </div>
            <div className="sheet-field__value">
              <textarea
                className="text__edit"
                value={text}
                rows={3}
                spellCheck={false}
                data-text-value="true"
                onChange={(event) => setText(event.target.value)}
              />
            </div>
          </div>

          <div className="note mono">
            {text.length} character(s) · {text.split("\n").length} line(s) · read back after the write
          </div>

          <button className="btn btn--sm" disabled={busy || !key} data-text-set="true" onClick={() => void save()}>
            {dryRun ? "Check only" : "Set text"}
          </button>
        </div>
      )}

      {last && (
        <div className="note note--ok" data-text-written={last.key}>
          <strong>{last.summary}</strong>
          <div className="mono">
            {last.proved ? "the copy reads back the text" : "the copy was not proved"}
            {last.dryRun ? " · a temporary copy, deleted after the check" : ` · copy ${last.output}`}
          </div>
        </div>
      )}

      {data && (
        <>
          <div className="chests__head">
            <label className="chests__pick">
              <span>Find a key</span>
              <input value={query} placeholder="part of a key or its text" onChange={(event) => setQuery(event.target.value)} data-text-find="true" />
            </label>
            <span className="mono">{rows.length} shown</span>
          </div>

          <div className="text__rows">
            {rows.slice(0, 400).map((entry) => (
              <button
                className={`text__row${entry.key === key ? " is-active" : ""}`}
                key={entry.key}
                data-text-key={entry.key}
                onClick={() => pick(entry)}
              >
                <span className="mono text__row-key">{entry.key}</span>
                <span className="text__row-value">{entry.value}</span>
              </button>
            ))}
          </div>

          {rows.length > 400 && <div className="note">The list stops at 400 rows; type more of a name to narrow it.</div>}

          <div className="note">
            {data.skipped.length === 0
              ? "Every byte of the table is read: the 13-byte header, the table id, the count, each key and value, and the 4-byte tail. Nothing is skipped."
              : `Skipped: ${data.skipped.join("; ")}`}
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
