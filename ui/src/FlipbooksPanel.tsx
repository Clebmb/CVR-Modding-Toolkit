import { useEffect, useState } from "react";
import { api } from "./api";
import type { FlipbookResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// The frames of one PaperFlipbook: each frame names a sprite and how many ticks it
/// runs. The pixels of a sprite are Oodle-compressed, so the view shows the frames and
/// says why it draws no picture. This view writes nothing.
/// </summary>
export function FlipbooksPanel({ onNotice }: Props) {
  const [data, setData] = useState<FlipbookResult | null>(null);
  const [name, setName] = useState<string>("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(next: string) {
    if (!next) {
      try {
        setData(await api.flipbooks());
        setError(null);
      } catch (problem) {
        setError(describe(problem));
      }

      return;
    }

    setBusy(true);

    try {
      const result = await api.flipbooks(next);
      setData(result);
      setError(null);
      onNotice({ kind: "ok", text: `${next}: ${result.book?.frames.length ?? 0} frame(s), read in ${result.book?.milliseconds ?? 0} ms.` });
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load("");
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const names = data?.names ?? [];
  const book = data?.book ?? null;

  return (
    <div className="chests" data-flipbooks-panel="true">
      <div className="chests__head">
        <label className="chests__pick">
          <span>Flipbook</span>
          <select
            value={name}
            data-flipbook-pick="true"
            onChange={(event) => {
              setName(event.target.value);
              void load(event.target.value);
            }}
            disabled={busy || names.length === 0}
          >
            <option value="">Pick a flipbook</option>
            {names.map((item) => (
              <option key={item} value={item}>
                {item}
              </option>
            ))}
          </select>
        </label>

        {book && (
          <span className="mono">
            {book.frames.length} frame(s) · {book.rateStated ? `${book.framesPerSecond} fps` : "no rate in the file"} · {(book.bytes ?? 0).toLocaleString()} bytes
          </span>
        )}
      </div>

      {error && (
        <div className="note note--error" data-flipbook-error="true">
          {error}
        </div>
      )}

      {!book && !error && <div className="note">{data?.note ?? "Pick a flipbook to see its frames."}</div>}

      {book && (
        <>
          <div className="chest-card" data-flipbook-card={book.name}>
            <header className="chest-card__head">
              <h3>{book.name}</h3>
              <span className="chip">{book.sheet || "no sheet"}</span>
            </header>

            <div className="note mono">{book.path}</div>

            <div className="collision__rows">
              {book.frames.map((frame) => (
                <div className="flipbook__frame" key={frame.index} data-flipbook-frame={frame.index}>
                  <div className="collision__row">
                    <span className="mono">frame {frame.index}</span>
                    <span className="mono">{frame.sprite}</span>
                    <span className="mono">runs {frame.frameRun}</span>
                  </div>
                  <div className="note mono">{frame.spritePath}</div>
                </div>
              ))}
            </div>
          </div>

          <div className="note" data-flipbook-pixels="true">
            {book.pixels}
          </div>

          <div className="note">
            The frames above are real names and run lengths from the package. This view writes nothing: a flipbook is an asset, and this build
            changes no asset.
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
