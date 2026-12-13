import { useEffect, useMemo, useState } from "react";
import { api } from "./api";

import type { SaveEditResult, SaveEditState, SeedRunsState } from "./types";

type Props = { onNotice: (notice: { kind: "ok" | "error"; text: string }) => void };

/** A name picker that never lists more than a few names at once. */
function Picker({
  label,
  value,
  onChange,
  names,
  testId
}: {
  label: string;
  value: string;
  onChange: (name: string) => void;
  names: string[];
  testId: string;
}) {
  const [typed, setTyped] = useState(false);
  const matches = useMemo(() => {
    const text = value.trim().toLowerCase();
    const all = text.length === 0 ? names : names.filter((name: string) => name.toLowerCase().includes(text));
    return all.slice(0, 8);
  }, [value, names]);

  return (
    <label className="save-field">
      <span>{label}</span>
      <input
        value={value}
        placeholder={`type to find one of ${names.length}`}
        onChange={(event) => {
          setTyped(true);
          onChange(event.target.value);
        }}
        data-save-picker={testId}
        autoComplete="off"
      />
      {typed && matches.length > 0 && (
        <span className="save-matches">
          {matches.map((name) => (
            <button key={name} type="button" className="save-match" onClick={() => onChange(name)}>
              {name}
            </button>
          ))}
          {names.length > 8 && <span className="save-more">{names.length} names in all: type more to narrow</span>}
        </span>
      )}
    </label>
  );
}

export function SavePanel({ onNotice }: Props) {
  const [state, setState] = useState<SaveEditState | null>(null);
  const [deaths, setDeaths] = useState("5");
  const [flag, setFlag] = useState("");
  const [item, setItem] = useState("");
  const [entry, setEntry] = useState("");
  const [result, setResult] = useState<SaveEditResult | null>(null);
  const [problems, setProblems] = useState<Record<string, string>>({});
  const [loadProblem, setLoadProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let live = true;

    api
      .saveEdit()
      .then((data) => {
        if (!live) return;
        setState(data);
        setDeaths(data.deaths ?? "0");
        setFlag(data.flags[0] ?? "");
        setItem(data.items[0] ?? "");
        setEntry(data.progression[0] ?? "");
      })
      .catch((problem: unknown) => {
        if (!live) return;
        const text = describe(problem);
        setLoadProblem(text);
        onNotice({ kind: "error", text });
      });

    return () => {
      live = false;
    };
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  async function write(control: string, body: { what: string; name?: string; on?: boolean; deaths?: number }) {
    setBusy(true);
    setProblems((all) => ({ ...all, [control]: "" }));

    try {
      const done = await api.saveEditWrite(body);
      setResult(done);
      setProblems((all) => ({ ...all, [control]: "" }));
      onNotice({ kind: "ok", text: done.sum });
      const again = await api.saveEdit();
      setState(again);
    } catch (problem) {
      const text = describe(problem);
      setProblems((all) => ({ ...all, [control]: text }));
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  if (!state) {
    return loadProblem ? (
      <p className="save-problem" data-save-load-problem>
        {loadProblem} The panel writes nothing until a save reads.
      </p>
    ) : (
      <p className="muted" data-save-waiting>
        Reading the save and the rows of DT_ItemParameter. This takes a moment; the panel shows its controls when both are read.
      </p>
    );
  }

  return (
    <div className="save-panel" data-save-panel>
      <p className="save-intro" data-save-intro>
        The four writes on a copy of the save: a death count, a flag set or cleared, an item added or removed, and a progression entry
        added or removed. The panel names the source and the copy, and a refusal stays beside the control that caused it.
      </p>

      <p className="save-copy" data-save-copy>
        {state.note} The source is <code className="save-path">{state.source}</code> and the copy is{" "}
        <code className="save-path">{state.output}</code>. The source is never written.
      </p>

      {state.tableNote && <p className="save-problem" data-save-table-note>{state.tableNote}</p>}

      <div className="save-grid">
        <section className="save-block" data-save-block="deaths">
          <h4>Death count</h4>
          <label className="save-field">
            <span>Count</span>
            <input value={deaths} onChange={(event) => setDeaths(event.target.value)} inputMode="numeric" data-save-deaths />
          </label>
          <button type="button" disabled={busy} onClick={() => write("deaths", { what: "deaths", deaths: Number(deaths) })}>
            Set the count
          </button>
          {problems.deaths && <p className="save-problem" data-save-problem="deaths">{problems.deaths}</p>}
        </section>

        <section className="save-block" data-save-block="flag">
          <h4>Flags</h4>
          <label className="save-field">
            <span>Flag in the save</span>
            <select value={flag} onChange={(event) => setFlag(event.target.value)} data-save-flag>
              {state.flags.map((name) => (
                <option key={name} value={name}>
                  {name}
                </option>
              ))}
            </select>
          </label>
          <div className="save-buttons">
            <button type="button" disabled={busy} onClick={() => write("flag", { what: "flag", name: flag, on: true })}>
              Set it
            </button>
            <button type="button" disabled={busy} onClick={() => write("flag", { what: "flag", name: flag, on: false })}>
              Clear it
            </button>
          </div>
          {problems.flag && <p className="save-problem" data-save-problem="flag">{problems.flag}</p>}
        </section>

        <section className="save-block" data-save-block="item">
          <h4>Consumable list</h4>
          <Picker label="Item" value={item} onChange={setItem} names={state.rows.length > 0 ? state.rows : state.items} testId="item" />
          <div className="save-buttons">
            <button type="button" disabled={busy} onClick={() => write("item", { what: "item", name: item, on: true })}>
              Add it
            </button>
            <button type="button" disabled={busy} onClick={() => write("item", { what: "item", name: item, on: false })}>
              Remove it
            </button>
          </div>
          {problems.item && <p className="save-problem" data-save-problem="item">{problems.item}</p>}
          <p className="muted save-held">
            The save holds {state.items.length} items; a name comes from the {state.rows.length} rows of DT_ItemParameter.
          </p>
        </section>

        <section className="save-block" data-save-block="progression">
          <h4>Progression list</h4>
          <Picker label="Entry" value={entry} onChange={setEntry} names={state.rows.length > 0 ? state.rows : state.progression} testId="progression" />
          <div className="save-buttons">
            <button type="button" disabled={busy} onClick={() => write("progression", { what: "progression", name: entry, on: true })}>
              Add it
            </button>
            <button type="button" disabled={busy} onClick={() => write("progression", { what: "progression", name: entry, on: false })}>
              Remove it
            </button>
          </div>
          {problems.progression && <p className="save-problem" data-save-problem="progression">{problems.progression}</p>}
          <p className="muted save-held">The save holds {state.progression.length} entries.</p>
        </section>
      </div>

      <SeedRunBlock onNotice={onNotice} />

      {result && (
        <p className="save-result" data-save-result>
          {result.sum}. {result.bytesBefore} bytes before, {result.bytesAfter} after; SHA-256 {result.sha256After.slice(0, 16)}…
        </p>
      )}
    </div>
  );
}

/** A seed test run: recorded here, started by him, compared by the toolkit. */
function SeedRunBlock({ onNotice }: Props) {
  const [data, setData] = useState<SeedRunsState | null>(null);
  const [seed, setSeed] = useState("0");
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  async function load() {
    try {
      setData(await api.seedRuns());
    } catch (error) {
      setProblem(describe(error));
    }
  }

  useEffect(() => {
    void load();
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  async function record() {
    setBusy(true);
    setProblem(null);

    try {
      const done = await api.seedRun(Number(seed));
      onNotice({ kind: "ok", text: done.sum });
      await load();
    } catch (error) {
      setProblem(describe(error));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="save-block" data-seed-block>
      <h4>Seed test run</h4>
      <p className="save-copy" data-seed-sentence>{data?.sentence ?? "Reading the recorded runs…"}</p>
      <p className="muted save-held">
        {data ? `${data.inputs} input file(s) would be recorded: his save, the tables the seed uses, and the .utoc files.` : "…"}
      </p>
      <div className="save-buttons">
        <input value={seed} onChange={(event) => setSeed(event.target.value)} inputMode="numeric" className="save-seed" data-seed-input />
        <button type="button" disabled={busy} onClick={record}>
          Record a run with this seed
        </button>
      </div>
      {problem && <p className="save-problem" data-seed-problem>{problem}</p>}
      {data && data.runs.length > 0 && (
        <ul className="save-runs">
          {data.runs.map((run) => (
            <li key={run.id} data-seed-run>
              seed {run.seed}: {run.sum}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
