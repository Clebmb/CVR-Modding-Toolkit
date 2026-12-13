import { useEffect, useState } from "react";
import { api } from "./api";
import type { LibraryItemReport, LibraryResult } from "./types";

type Shelf = "packs" | "textures" | "scripts";

const SHELVES: Record<Shelf, { title: string; blurb: string; placeholder: string; add: string }> = {
  packs: {
    title: "Content packs",
    blurb:
      "Your own packs, kept apart from the map editor. A pack is a folder with a mod.json, or a packed .cvrmod. Nothing here touches the game folder.",
    placeholder: "C:\\work\\my-pack",
    add: "Add a pack",
  },
  textures: {
    title: "Textures and art",
    blurb:
      "One image file each. A png shows its own width and height, read from the file header; there is no image library in this build.",
    placeholder: "C:\\work\\tile.png",
    add: "Add an image",
  },
  scripts: {
    title: "Scripts",
    blurb:
      "Your own scripts and hook mod sources: a .cs file, a folder with a mod.json, or a packed folder. They are kept here until you add them to a game folder yourself.",
    placeholder: "C:\\work\\spawn.cs",
    add: "Add a script",
  },
};

type Props = {
  shelf: Shelf;
  onNotice: (notice: { kind: "ok" | "error"; text: string } | null) => void;
};

/// <summary>One shelf, apart from the map editor: what is on it, added, opened and removed.</summary>
export function ContentPage({ shelf, onNotice }: Props) {
  const [listing, setListing] = useState<LibraryResult | null>(null);
  const [source, setSource] = useState("");
  const [open, setOpen] = useState<LibraryItemReport | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const words = SHELVES[shelf];

  useEffect(() => {
    let live = true;

    void (async () => {
      try {
        const result = await api.content(shelf);
        if (live) {
          setListing(result);
          setError(null);
        }
      } catch (problem) {
        if (live) setError(problem instanceof Error ? problem.message : String(problem));
      }
    })();

    return () => {
      live = false;
    };
  }, [shelf]);

  async function run(action: () => Promise<LibraryResult>, message: string) {
    setBusy(true);

    try {
      const next = await action();
      setListing(next);
      setOpen(null);
      setError(null);
      onNotice({ kind: "ok", text: message });
    } catch (problem) {
      const text = problem instanceof Error ? problem.message : String(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  async function add() {
    const path = source.trim();

    if (path.length === 0) return;

    await run(async () => (await api.contentAdd(shelf, path)).listing, `added ${path} to ${shelf}`);
    setSource("");
  }

  async function remove(name: string) {
    await run(async () => (await api.contentRemove(shelf, name)).listing, `removed ${name}; the copy is in .removed`);
  }

  async function inspect(name: string) {
    setBusy(true);

    try {
      setOpen(await api.contentItem(shelf, name));
      setError(null);
    } catch (problem) {
      setError(problem instanceof Error ? problem.message : String(problem));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="content-page" data-shelf={shelf}>
      <header className="content-page__head">
        <div>
          <h2>{words.title}</h2>
          <p className="content-page__blurb">{words.blurb}</p>
        </div>

        {listing && (
          <span className="chip" data-shelf-count={listing.count}>
            <strong>{listing.count}</strong> item{listing.count === 1 ? "" : "s"}
            <span>· {listing.files} file{listing.files === 1 ? "" : "s"}</span>
            <span>· {listing.bytes} bytes</span>
          </span>
        )}
      </header>

      {shelf === "packs" && (
        <aside className="note" data-pak-override="true">
          <strong>A pack can change a file the game stores as it is.</strong>
          <p>
            The text table, a config file, the project file and a plugin list are stored whole, so a pack that mounts after
            the game's own can replace one. The game's own pictures and fonts are not stored: they are cooked packages,
            like every class and table row, and a cooked file needs the game's own encoder, which this machine does not have.
          </p>
          <p>
            One example that is built: the title text “Press any button” becomes “MOD WORKS - PRESS A BUTTON”. The pack is
            84,254 bytes and holds one file, <span className="mono">CVR/Content/Localization/Game/en/Game.locres</span>.
            Build it with <span className="mono">cvr text pak</span>, then <strong>Install pack</strong> (
            <span className="mono">cvr paks install</span>, or the tool <span className="mono">pak_install</span>).
            <strong>Remove pack</strong> (<span className="mono">cvr paks remove</span>) puts the game folder back.
          </p>
          <p>
            The change is visible only after one game run. Install the pack, start the game, look at the title text, then
            remove the pack.
          </p>
        </aside>
      )}

      <div className="content-page__tools">
      <div className="content-page__add">
        <label className="content-page__add-label" htmlFor={`add-${shelf}`}>
          Add from a file or a folder
        </label>
        <input
          id={`add-${shelf}`}
          type="text"
          value={source}
          spellCheck={false}
          placeholder={words.placeholder}
          aria-label={words.add}
          onChange={(event) => setSource(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === "Enter") void add();
          }}
        />
        <button className="btn btn--sm" onClick={() => void add()} disabled={busy || source.trim().length === 0}>
          {words.add}
        </button>
      </div>

      {listing && <div className="content-page__root mono">{listing.root}</div>}
      </div>

      {error && <div className="note note--error" data-shelf-error="true">{error}</div>}

      {listing && listing.items.length === 0 && (
        <div className="shelf-empty" data-shelf-empty="true">
          <div className="shelf-empty__card">
            <span className="shelf-empty__mark">{shelf === "textures" ? "◐" : shelf === "scripts" ? "ᛝ" : "▦"}</span>
            <strong>Nothing here yet</strong>
            <p>
              Paste a path above and press <em>{words.add.toLowerCase()}</em>. A file or a folder works; nothing is copied into
              the game folder.
            </p>
          </div>
        </div>
      )}

      {listing && listing.items.length > 0 && (
        <div className="shelf shelf--cards">
          {listing.items.map((item) => (
            <div className="shelf-row" key={item.name} data-shelf-row={item.name}>
              <div className="shelf-row__head">
                <strong>{item.name}</strong>
                <span className="shelf-row__note">{item.note}</span>
              </div>
              <div className="shelf-row__meta mono">
                {item.files} file{item.files === 1 ? "" : "s"} · {item.bytes} bytes · {new Date(item.modified).toLocaleDateString()}
              </div>
              <div className="shelf-row__actions">
                <button className="btn btn--ghost btn--sm" onClick={() => void inspect(item.name)} disabled={busy}>
                  Inspect
                </button>
                <button className="btn btn--danger btn--sm" onClick={() => void remove(item.name)} disabled={busy}>
                  Remove
                </button>
              </div>
            </div>
          ))}
        </div>
      )}

      {open && (
        <div className="shelf-open" data-shelf-open={open.item.name}>
          <div className="shelf-open__head">
            <strong>{open.item.name}</strong>
            <span className="mono">{open.item.path}</span>
            <button className="btn btn--ghost btn--sm" onClick={() => setOpen(null)}>
              Close
            </button>
          </div>

          <ul className="shelf-open__files">
            {open.files.map((file) => (
              <li key={file.name}>
                <span className="mono">{file.name}</span>
                <span className="mono">{file.bytes} bytes</span>
              </li>
            ))}
          </ul>

          {open.text && (
            <pre className="shelf-open__text" data-shelf-text={open.textName}>{open.text}</pre>
          )}
        </div>
      )}
    </section>
  );
}
