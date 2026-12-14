import { useEffect, useMemo, useState } from "react";
import { api } from "./api";
import { ChestsPanel } from "./ChestsPanel";
import { LayersPanel } from "./LayersPanel";
import { PlacementsPanel } from "./PlacementsPanel";
import { SoundPanel } from "./SoundPanel";
import { TextPanel } from "./TextPanel";
import { CollisionPanel } from "./CollisionPanel";
import { TilesPanel } from "./TilesPanel";
import { PatrolPanel } from "./PatrolPanel";
import { DropPoolPanel } from "./DropPoolPanel";
import { FlipbooksPanel } from "./FlipbooksPanel";
import { TextShowsPanel } from "./TextShowsPanel";
import { FlagsPanel } from "./FlagsPanel";
import { SavePanel } from "./SavePanel";
import { ProgressionPanel } from "./ProgressionPanel";
import { ItemPanel } from "./ItemPanel";
import { StartsPanel } from "./StartsPanel";
import { DropsPanel } from "./DropsPanel";
import { GatePanel } from "./GatePanel";
import { SavesPanel } from "./SavesPanel";
import type { GameTableField, GameTableReport, GameTableRow, TableAddResult, TableWriteResult, TablesResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// The game's own tables, as sheets. A table is a package, a row is a room or an
/// enemy, and a value is written to a copy and read back before the page says it
/// worked. Nothing here writes in the game folder.
/// </summary>
export function TablesPage({ onNotice }: Props) {
  const [view, setView] = useState<"saves" | "tables" | "gate" | "drops" | "chests" | "layers" | "tiles" | "starts" | "placements" | "sound" | "text" | "collision" | "patrol" | "dropPool" | "flipbooks" | "textShows" | "flags" | "progression" | "items" | "save">("saves");
  const [catalog, setCatalog] = useState<TablesResult | null>(null);
  const [key, setKey] = useState<string | null>(null);
  const [report, setReport] = useState<GameTableReport | null>(null);
  const [rowName, setRowName] = useState<string | null>(null);
  const [tableFilter, setTableFilter] = useState("");
  const [rowFilter, setRowFilter] = useState("");
  const [draft, setDraft] = useState<Record<string, string>>({});
  const [dryRun, setDryRun] = useState(false);
  const [last, setLast] = useState<TableWriteResult | null>(null);
  const [addOpen, setAddOpen] = useState(false);
  const [newName, setNewName] = useState("");
  const [newValues, setNewValues] = useState<Record<string, string>>({});
  const [added, setAdded] = useState<TableAddResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function loadCatalog() {
    setBusy(true);

    try {
      const result = await api.tables();
      setCatalog(result);
      setError(null);

      if (key === null) {
        const first = result.sheets[0]?.key ?? result.tables[0]?.key ?? null;
        if (first) await open(first);
      }
    } catch (problem) {
      setError(describe(problem));
      setCatalog(null);
    } finally {
      setBusy(false);
    }
  }

  async function open(next: string) {
    setKey(next);
    setReport(null);
    setRowName(null);
    setLast(null);
    setDraft({});
    setAddOpen(false);
    setAdded(null);
    setNewValues({});
    setBusy(true);

    try {
      const table = await api.table(next);
      setReport(table);
      setRowName(firstRow(table));
      setError(null);
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void loadCatalog();
    // One read when the page opens; every later read is a button.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const tables = useMemo(() => {
    const search = tableFilter.trim().toLowerCase();

    return (catalog?.tables ?? []).filter((entry) => search.length === 0 || entry.key.toLowerCase().includes(search) || entry.title.toLowerCase().includes(search));
  }, [catalog, tableFilter]);

  const rows = useMemo(() => {
    const search = rowFilter.trim().toLowerCase();

    return (report?.rows ?? [])
      .filter((row) => search.length === 0 || row.name.toLowerCase().includes(search))
      .slice()
      .sort((left, right) => left.name.localeCompare(right.name));
  }, [report, rowFilter]);

  const row = useMemo(() => report?.rows.find((item) => item.name === rowName) ?? null, [report, rowName]);

  const groups = useMemo(() => groupFields(report, row), [report, row]);

  async function addRow() {
    if (!key || !row) return;

    const name = newName.trim();

    if (name.length === 0) return;

    const values: Record<string, string> = {};

    for (const [field, value] of Object.entries(newValues)) {
      if (value !== row.fields.find((item) => item.name === field)?.value) values[field] = value;
    }

    setBusy(true);

    try {
      const result = await api.tableAdd(key, row.name, name, values, dryRun);
      setAdded(result);
      setError(null);
      onNotice({ kind: "ok", text: result.summary });

      if (!result.dryRun) {
        setAddOpen(false);
        await open(key);
        setRowName(name);
      }
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  async function save(field: GameTableField) {
    if (!key || !row) return;

    const id = `${row.name}.${field.name}`;
    const value = draft[id] ?? field.value;

    setBusy(true);

    try {
      const result = await api.tableSet(key, row.name, field.name, value, dryRun);
      setLast(result);
      setReport(result.report);
      setDraft((current) => {
        const next = { ...current };
        delete next[id];
        return next;
      });
      setError(null);
      onNotice({ kind: "ok", text: result.summary });
    } catch (problem) {
      const text = describe(problem);
      setError(text);
      onNotice({ kind: "error", text });
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="content-page tables-page" data-tables-page="true">
      <header className="content-page__head">
        <div>
          <h2>Game data</h2>
          <p className="content-page__blurb">
            {view === "saves" ? (
              <>
                Your own save files, read without Unreal: flags, item lists, counts and names. This view is read only and writes nothing.
              </>
            ) : view === "drops" ? (
              <>
                The drop tables as a grid. A row is an item or a pickup effect, a column is a value, and a set writes a copy and reads it back.
              </>
            ) : view === "collision" ? (
              <>
                The tile collision of one room: which cells carry a collision shape, the tile sets behind them, and the thickness that
                scales them. The thickness is written in a copy of the foreground package and read back.
              </>
            ) : view === "flags" ? (
              <>
                One row per event flag: what the save says, and the room event assets that name it. A flag in the save with no asset, and an
                asset whose flag the save never set, are marked. The logic table is read too, and says why it pairs with no flag. Nothing is
                written here.
              </>
            ) : view === "save" ? (
              <>{null}</>
            ) : view === "items" ? (
              <>
                One item&apos;s card: what it is, what its use points at, where it can drop, and what holds it. A name a pool or a save list
                uses with no row shows on the card as the fault that breaks a run. This view writes nothing.
              </>
            ) : view === "progression" ? (
              <>
                What unlocks what: one card per unlock in the save&apos;s own order, and under each card the requirement gates it opens. A gate that
                needs two unlocks shows beside both. Each gate says what the save holds, not that a door opens. This view writes nothing.
              </>
            ) : view === "textShows" ? (
              <>
                Where one text shows: type a key and the view lists the widget packages that name it, with the string table beside it. The
                rich-text tables are shown too, and they hold a style rather than a sentence. This view writes nothing.
              </>
            ) : view === "flipbooks" ? (
              <>
                The frames of one flipbook: each frame names a sprite and how long it runs. The pixels behind a sprite are compressed with
                Oodle, so this view shows the frames and says so; it draws no picture and writes nothing.
              </>
            ) : view === "dropPool" ? (
              <>
                What an enemy drops: the pool of items, what each one weighs, and the two rates that decide whether a drop happens at all.
                The ratio is a weight, so the column shows a share of the pool, not a chance. This view writes nothing.
              </>
            ) : view === "patrol" ? (
              <>
                The patrol tasks of the game&apos;s behaviour trees: which tree holds one, where the task hangs, and the numbers its own
                blueprint holds. This view is read only, because the numbers live in a blueprint.
              </>
            ) : view === "text" ? (
              <>
                The three string tables and the locres file: every key with the text it holds, in file order. One key is set in a copy and read back. Both kinds sit in one picker, so you need not know which file holds a line.
              </>
            ) : view === "sound" ? (
              <>
                Which track each room plays. The track is the room&apos;s MusicId, set with the same table engine, in a copy that is read back.
              </>
            ) : view === "placements" ? (
              <>
                Enemy placeholders of one room and the palette of enemy names. A placement copies a placeholder, sets the enemy it spawns,
                and writes a copy of the room package that is read back.
              </>
            ) : view === "starts" ? (
              <>
                The player starts of one room and the door links the logic table names for it. A start is copied in a copy of the room
                package and read back; door links are shown, not made.
              </>
            ) : view === "layers" ? (
              <>
                The layers of one room: each BP_RoomLayer actor, its tile map and the place of its tile-map part. A move writes a copy
                of the room package and reads it back.
              </>
            ) : view === "chests" ? (
              <>
                The chests of one room: the flag a chest sets when it opens, which way it faces, and the chance it is a mimic. A value is written
                to a copy of the room package and read back.
              </>
            ) : view === "gate" ? (
              <>
                The install gate: the game&apos;s own names checked against the tables that define them, the layout rules, and a dry run of
                the pending write. Nothing installs while an error stands.
              </>
            ) : (
              <>
                Every table under <span className="mono">Content/DataTable</span>. Rooms, enemies, items, weapons and containers have a sheet. Pick a row,
                change a value, and the toolkit writes a copy and reads it back.
              </>
            )}
          </p>
        </div>

        <div className="shelf-row__actions">
          <div className="game-views" role="tablist" aria-label="Game data views">
            <button
              className={`game-view${view === "saves" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "saves"}
              onClick={() => setView("saves")}
              data-game-view="saves"
            >
              Saves
            </button>
            <button
              className={`game-view${view === "gate" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "gate"}
              onClick={() => setView("gate")}
              data-game-view="gate"
            >
              Gate
            </button>
            <button
              className={`game-view${view === "tables" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "tables"}
              onClick={() => setView("tables")}
              data-game-view="tables"
            >
              Tables
            </button>
            <button
              className={`game-view${view === "chests" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "chests"}
              onClick={() => setView("chests")}
              data-game-view="chests"
            >
              Chests
            </button>
            <button
              className={`game-view${view === "sound" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "sound"}
              onClick={() => setView("sound")}
              data-game-view="sound"
            >
              Sound
            </button>
            <button
              className={`game-view${view === "collision" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "collision"}
              onClick={() => setView("collision")}
              data-game-view="collision"
            >
              Collision
            </button>
            <button
              className={`game-view${view === "flags" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "flags"}
              onClick={() => setView("flags")}
              data-game-view="flags"
            >
              Flags
            </button>
            <button
              className={`game-view${view === "save" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "save"}
              onClick={() => setView("save")}
              data-game-view="save"
            >
              Save
            </button>
            <button
              className={`game-view${view === "items" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "items"}
              onClick={() => setView("items")}
              data-game-view="items"
            >
              Items
            </button>
            <button
              className={`game-view${view === "progression" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "progression"}
              onClick={() => setView("progression")}
              data-game-view="progression"
            >
              Unlocks
            </button>
            <button
              className={`game-view${view === "textShows" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "textShows"}
              onClick={() => setView("textShows")}
              data-game-view="textShows"
            >
              Where
            </button>
            <button
              className={`game-view${view === "flipbooks" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "flipbooks"}
              onClick={() => setView("flipbooks")}
              data-game-view="flipbooks"
            >
              Frames
            </button>
            <button
              className={`game-view${view === "dropPool" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "dropPool"}
              onClick={() => setView("dropPool")}
              data-game-view="dropPool"
            >
              Pool
            </button>
            <button
              className={`game-view${view === "patrol" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "patrol"}
              onClick={() => setView("patrol")}
              data-game-view="patrol"
            >
              Patrol
            </button>
            <button
              className={`game-view${view === "text" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "text"}
              onClick={() => setView("text")}
              data-game-view="text"
            >
              Text
            </button>
            <button
              className={`game-view${view === "placements" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "placements"}
              onClick={() => setView("placements")}
              data-game-view="placements"
            >
              Place
            </button>
            <button
              className={`game-view${view === "starts" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "starts"}
              onClick={() => setView("starts")}
              data-game-view="starts"
            >
              Starts
            </button>
            <button
              className={`game-view${view === "layers" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "layers"}
              onClick={() => setView("layers")}
              data-game-view="layers"
            >
              Layers
            </button>
            <button
              className={`game-view${view === "tiles" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "tiles"}
              onClick={() => setView("tiles")}
              data-game-view="tiles"
            >
              Tile grid
            </button>
            <button
              className={`game-view${view === "drops" ? " is-active" : ""}`}
              role="tab"
              aria-selected={view === "drops"}
              onClick={() => setView("drops")}
              data-game-view="drops"
            >
              Drops
            </button>
          </div>

          {(view === "tables" || view === "drops" || view === "chests" || view === "layers" || view === "tiles" || view === "starts" || view === "placements" || view === "sound" || view === "text" || view === "collision") && (
            <>
              <label className="switch" title="Run every check and write nothing">
                <input type="checkbox" checked={dryRun} onChange={(event) => setDryRun(event.target.checked)} data-table-dry="true" />
                <span>Check only</span>
              </label>
              <button className="btn btn--ghost btn--sm" onClick={() => void loadCatalog()} disabled={busy}>
                Read again
              </button>
            </>
          )}
        </div>
      </header>

      {view === "saves" && <SavesPanel />}

      {view === "gate" && <GatePanel />}

      {view === "drops" && <DropsPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "chests" && <ChestsPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "layers" && <LayersPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "tiles" && <TilesPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "starts" && <StartsPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "placements" && <PlacementsPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "sound" && <SoundPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "text" && <TextPanel onNotice={onNotice} dryRun={dryRun} />}

      {view === "collision" && <CollisionPanel onNotice={onNotice} dryRun={dryRun} />}
      {view === "patrol" && <PatrolPanel onNotice={onNotice} />}
      {view === "dropPool" && <DropPoolPanel onNotice={onNotice} />}
      {view === "flipbooks" && <FlipbooksPanel onNotice={onNotice} />}
      {view === "textShows" && <TextShowsPanel onNotice={onNotice} />}
      {view === "flags" && <FlagsPanel onNotice={onNotice} />}
      {view === "save" && <SavePanel onNotice={onNotice} />}
      {view === "progression" && <ProgressionPanel onNotice={onNotice} />}
      {view === "items" && <ItemPanel onNotice={onNotice} />}

      {view === "tables" && (
        <>
      {error && (
        <div className="note note--error" data-tables-error="true">
          {error}
        </div>
      )}

      {!catalog && !error && <div className="note">Reading the tables…</div>}

      {catalog && (
        <div className="tables" data-tables={catalog.count}>
          <aside className="tables__rail">
            <div className="tables__rail-title">Sheets</div>

            <div className="tables__sheets">
              {catalog.sheets.map((sheet) => (
                <button
                  key={sheet.key}
                  className={`sheet-card${key === sheet.key ? " is-active" : ""}`}
                  data-sheet={sheet.title}
                  onClick={() => void open(sheet.key)}
                  disabled={busy}
                >
                  <strong>{sheet.title}</strong>
                  <span>{sheet.blurb.split(".")[0]}.</span>
                </button>
              ))}
            </div>

            <div className="tables__rail-title">All tables</div>

            <input
              className="tables__search"
              type="search"
              value={tableFilter}
              placeholder="Find a table"
              spellCheck={false}
              onChange={(event) => setTableFilter(event.target.value)}
            />

            <div className="tables__list">
              {tables.map((entry) => (
                <button
                  key={entry.key}
                  className={`table-link${key === entry.key ? " is-active" : ""}`}
                  data-table-link={entry.key}
                  onClick={() => void open(entry.key)}
                  disabled={busy}
                  title={entry.file}
                >
                  <span>{catalog.sheets.find((sheet) => sheet.key === entry.key)?.title ?? entry.title}</span>
                  <span className="mono">{entry.isSheet ? "sheet" : `${Math.round(entry.bytes / 1024)} kB`}</span>
                </button>
              ))}

              {tables.length === 0 && <div className="tables__empty">No table matches that.</div>}
            </div>
          </aside>

          <div className="tables__rows">
            <div className="tables__rows-head">
              <strong>{report?.sheet?.title ?? report?.title ?? "—"}</strong>
              <span className="mono">{report ? `${report.rows.length} rows` : ""}</span>
            </div>

            <input
              className="tables__search"
              type="search"
              value={rowFilter}
              placeholder={report?.sheet?.title === "Rooms" ? "Find a room" : "Find a row"}
              spellCheck={false}
              onChange={(event) => setRowFilter(event.target.value)}
            />

            <div className="tables__rowlist">
              {rows.map((item) => (
                <button
                  key={item.name}
                  className={`row-link${item.name === rowName ? " is-active" : ""}`}
                  data-table-row={item.name}
                  onClick={() => {
                    setRowName(item.name);
                    setDraft({});
                    setLast(null);
                  }}
                >
                  <span>{item.name}</span>
                  <span className="mono">{item.fields.length}</span>
                </button>
              ))}

              {rows.length === 0 && <div className="tables__empty">{report ? "No row matches that." : "Pick a table."}</div>}
            </div>

            {report && (
              <div className="tables__meta mono" title={report.path}>
                <span>
                  {report.rowStruct} · {Math.round(report.bytes / 1024)} kB
                </span>
                <span>{report.editable} writable value(s)</span>
              </div>
            )}
          </div>

          <div className="tables__sheet">
            {!report && <div className="note">Pick a table on the left.</div>}

            {report && row && (
              <>
                <div className="sheet-head">
                  <div>
                    <h3>{row.name}</h3>
                    <p className="sheet-head__note">{report.sheet?.blurb ?? "Every value this row holds."}</p>
                  </div>
                  <span className="chip">
                    <strong>{row.fields.length}</strong> value{row.fields.length === 1 ? "" : "s"}
                  </span>
                </div>

                <div className="sheet-groups">
                {groups.map((group) => (
                  <div className="sheet-group" key={group.title} data-sheet-group={group.title}>
                    <div className="sheet-group__title">{group.title}</div>

                    <div className="sheet-fields">
                      {group.fields.map((field) => {
                        const id = `${row.name}.${field.name}`;
                        const value = draft[id] ?? field.value;
                        const changed = value !== field.value;

                        return (
                          <div className={`sheet-field${field.editable ? "" : " is-read"}`} key={field.name} data-table-field={field.name}>
                            <div className="sheet-field__head">
                              <span className="sheet-field__label">{field.label}</span>
                              <span className="sheet-field__name mono">{field.name}</span>
                              <span className={`kind kind--${field.kind}`}>{field.kind}</span>
                            </div>

                            <div className="sheet-field__value">
                              {field.editable ? (
                                <>
                                  <input
                                    className={changed ? "is-changed" : ""}
                                    value={value}
                                    spellCheck={false}
                                    onChange={(event) => setDraft({ ...draft, [id]: event.target.value })}
                                    onKeyDown={(event) => {
                                      if (event.key === "Enter" && changed) void save(field);
                                    }}
                                  />
                                  <button
                                    className={`btn btn--sm${changed ? "" : " btn--ghost"}`}
                                    onClick={() => void save(field)}
                                    disabled={busy}
                                    data-set-field={field.name}
                                  >
                                    {dryRun ? "Check" : "Set"}
                                  </button>
                                </>
                              ) : (
                                <span className="sheet-field__read mono">{field.value || "not set in this row"}</span>
                              )}
                            </div>
                          </div>
                        );
                      })}
                    </div>
                  </div>
                ))}
                </div>

                {last && (
                  <div className="note note--ok" data-table-written={last.field}>
                    <div>
                      <strong>{last.summary}</strong>
                    </div>
                    <div className="mono">
                      {last.rowsBefore} rows · {last.bytesBefore} → {last.bytesAfter} bytes · every other value unchanged{" "}
                      {String(last.otherValuesUnchanged)}
                    </div>
                    <div className="mono">copy {last.output}</div>
                  </div>
                )}

                <div className="sheet-group" data-row-add="true">
                  <div className="sheet-group__title">Copy this row into a new row</div>

                  {!addOpen && (
                    <button
                      className="btn btn--sm"
                      data-row-add-open="true"
                      onClick={() => {
                        setAddOpen(true);
                        setNewName(`${row.name}_new`);
                        setNewValues({});
                        setAdded(null);
                      }}
                    >
                      New row from {row.name}
                    </button>
                  )}

                  {addOpen && (
                    <>
                      <div className="sheet-field">
                        <div className="sheet-field__head">
                          <span className="sheet-field__label">New row name</span>
                          <span className="sheet-field__name mono">row name</span>
                          <span className="kind kind--name">name</span>
                        </div>
                        <div className="sheet-field__value">
                          <input value={newName} spellCheck={false} onChange={(event) => setNewName(event.target.value)} data-row-add-name="true" />
                        </div>
                      </div>

                      <div className="sheet-fields">
                        {row.fields
                          .filter((field) => field.editable)
                          .slice(0, 12)
                          .map((field) => {
                            const value = newValues[field.name] ?? field.value;
                            const changed = value !== field.value;

                            return (
                              <div className={`sheet-field${changed ? "" : " is-read"}`} key={field.name} data-row-add-field={field.name}>
                                <div className="sheet-field__head">
                                  <span className="sheet-field__label">{field.label}</span>
                                  <span className="sheet-field__name mono">{field.name}</span>
                                  <span className={`kind kind--${field.kind}`}>{field.kind}</span>
                                </div>
                                <div className="sheet-field__value">
                                  <input
                                    className={changed ? "is-changed" : ""}
                                    value={value}
                                    spellCheck={false}
                                    onChange={(event) => setNewValues({ ...newValues, [field.name]: event.target.value })}
                                  />
                                  <span className="mono">{changed ? "changed" : "as it is"}</span>
                                </div>
                              </div>
                            );
                          })}
                      </div>

                      <div className="sheet-field__value">
                        <button
                          className="btn btn--sm"
                          disabled={busy || newName.trim().length === 0}
                          data-row-add-go="true"
                          onClick={() => void addRow()}
                        >
                          {dryRun ? "Check the new row" : "Add the row"}
                        </button>
                        <button className="btn btn--ghost btn--sm" onClick={() => setAddOpen(false)} disabled={busy}>
                          Cancel
                        </button>
                      </div>

                      <div className="note">
                        The new row starts as a copy of <span className="mono">{row.name}</span>, so it keeps that row's class and every value you do not
                        change. A name the table already holds is refused. The game loads cooked packages only, so this row needs a cook before the game can
                        read it.
                      </div>
                    </>
                  )}

                  {added && (
                    <div className="note note--ok" data-row-added={added.row}>
                      <strong>{added.summary}</strong>
                      <div className="mono">
                        rows {added.rowsBefore} → {added.rowsAfter} · bytes {added.bytesBefore} → {added.bytesAfter} · other rows unchanged{" "}
                        {String(added.otherRowsUnchanged)}
                        {added.dryRun ? " · a dry run, nothing kept" : ` · copy ${added.output}`}
                      </div>
                    </div>
                  )}
                </div>

                <div className="note">
                  A row holds only the values it sets, so a room can show fewer values than the sheet lists. The game's own table is never
                  opened for writing: a set writes a copy in the toolkit's edits folder, and there is no install button for a table yet.
                </div>
              </>
            )}

            {report && !row && <div className="note">Pick a row in the middle column.</div>}
          </div>
        </div>
      )}
        </>
      )}
    </section>
  );
}

/// <summary>The row's values in sheet groups, then anything the sheet does not name.</summary>
function groupFields(report: GameTableReport | null, row: GameTableRow | null): { title: string; fields: GameTableField[] }[] {
  if (!row) return [];

  const known = new Set<string>();
  const groups: { title: string; fields: GameTableField[] }[] = [];

  for (const group of report?.sheet?.groups ?? []) {
    const fields = group.fields
      .map((name) => row.fields.find((field) => field.name === name))
      .filter((field): field is GameTableField => field !== undefined);

    fields.forEach((field) => known.add(field.name));

    if (fields.length > 0) groups.push({ title: group.title, fields });
  }

  const other = row.fields.filter((field) => !known.has(field.name));

  if (other.length > 0) groups.push({ title: report?.sheet ? "Other values" : "All values", fields: other });

  return groups;
}

function firstRow(table: GameTableReport): string | null {
  return table.rows.slice().sort((left, right) => left.name.localeCompare(right.name))[0]?.name ?? null;
}

function describe(problem: unknown): string {
  return problem instanceof Error ? problem.message : String(problem);
}
