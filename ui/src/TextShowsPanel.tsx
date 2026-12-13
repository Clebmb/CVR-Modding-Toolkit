import { useState } from "react";
import { api } from "./api";
import type { TextShowsResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// Where one text shows: the widgets that name its key, the string table it comes
/// from, and the rich-text tables beside it. This view reads and writes nothing.
/// </summary>
export function TextShowsPanel({ onNotice }: Props) {
  const [key, setKey] = useState<string>("MenuText_Save");
  const [data, setData] = useState<TextShowsResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function look(next: string) {
    if (!next.trim()) {
      const text = "Type a key first, for example MenuText_Save.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.textShows(next.trim());
      setData(result);
      setError(null);
      onNotice({ kind: "ok", text: result.sum });
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      setData(null);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="chests" data-text-shows-panel="true">
      <div className="chests__head">
        <label className="chests__pick">
          <span>Key</span>
          <input
            value={key}
            data-text-shows-key="true"
            onChange={(event) => setKey(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === "Enter") void look(key);
            }}
          />
        </label>
        <button className="btn btn--sm" disabled={busy} data-text-shows-look="true" onClick={() => void look(key)}>
          Look up
        </button>
      </div>

      {error && (
        <div className="note note--error" data-text-shows-error="true">
          {error}
        </div>
      )}

      {!data && !error && (
        <div className="note">
          Type a key of one of the three string tables. The view finds the widgets that name it, so you can see where the text shows.
        </div>
      )}

      {data && (
        <>
          <div className="chest-card" data-text-shows-card={data.key}>
            <header className="chest-card__head">
              <h3>{data.key}</h3>
              <span className="chip">{data.table}</span>
            </header>

            <div className="note mono" data-text-shows-text="true">
              {data.text || "(this key holds no text)"}
            </div>

            <div className="note" data-text-shows-sum="true">
              {data.sum}
            </div>
          </div>

          {data.shows.length > 0 && (
            <div className="collision__rows" data-text-shows-list="true">
              {data.shows.map((show) => (
                <div className="flipbook__frame" key={show.package} data-text-shows-widget={show.asset}>
                  <div className="collision__row">
                    <span className="mono">{show.asset}</span>
                    <span className="mono">{show.count} time(s)</span>
                    <span className="mono">{show.tables.join(" · ") || "no table name beside it"}</span>
                  </div>
                  <div className="note mono">{show.package}</div>
                </div>
              ))}
            </div>
          )}

          {data.richText.length > 0 && (
            <div className="note" data-text-shows-richtext="true">
              Rich-text tables:{" "}
              {data.richText
                .map((table) => `${table.name}: ${table.rows} row(s), ${table.holdsText ? "holds a text field" : "holds no text field"}; fields ${table.fields.join(", ")}`)
                .join(" · ")}
            </div>
          )}

          {data.richText.length > 0 && (
            <div className="note">
              A rich-text table is a style, not a sentence: it holds a font, colours and brushes. So a text shows in the widgets that name its key,
              and this view shows those widgets. Most of the 1,412 keys are named by the game&apos;s code rather than by a widget, and this build
              cannot see code: a key with no widget here is reported as such, not guessed.
            </div>
          )}

          {data.notes.length > 0 && <div className="note">{data.notes.join(" ")}</div>}
          <div className="note mono">{data.milliseconds} ms</div>
        </>
      )}
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
