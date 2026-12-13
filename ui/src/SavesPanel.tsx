import { useEffect, useMemo, useState } from "react";
import { api } from "./api";
import type { SaveFileReport, SaveProperty, SavesResult } from "./types";

/// <summary>
/// The game's own saves, read only. A save is the one file where a mistake costs a
/// run, so this panel reads it and says so: flags as a searchable list with a
/// count, item lists with their counts, and every value it did not read named.
/// </summary>
export function SavesPanel() {
  const [saves, setSaves] = useState<SavesResult | null>(null);
  const [name, setName] = useState<string | null>(null);
  const [file, setFile] = useState<SaveFileReport | null>(null);
  const [flagFilter, setFlagFilter] = useState("");
  const [itemFilter, setItemFilter] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);

    try {
      const result = await api.saves();
      setSaves(result);
      setError(null);

      if (result.files.length > 0) {
        await open(result.files[0].name);
      }
    } catch (problem) {
      setError(describe(problem));
      setSaves(null);
    } finally {
      setBusy(false);
    }
  }

  async function open(next: string) {
    setName(next);
    setFile(null);
    setBusy(true);

    try {
      const report = await api.saveFile(next);
      setFile(report);
      setError(null);
    } catch (problem) {
      setError(describe(problem));
      setFile(null);
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load();
    // One read when the panel opens; every later read is a button.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const flagSets = useMemo(() => (file?.properties ?? []).filter((property) => property.understood && property.type.startsWith("SetProperty") && property.entries.length > 0), [file]);
  const itemLists = useMemo(
    () => (file?.properties ?? []).filter((property) => property.understood && property.type.startsWith("ArrayProperty(StructProperty") && property.entries.length > 0),
    [file],
  );
  const otherLists = useMemo(() => {
    const known = new Set([...flagSets, ...itemLists].map((property) => property.name));
    return (file?.properties ?? []).filter((property) => property.understood && property.entries.length > 0 && !known.has(property.name));
  }, [file, flagSets, itemLists]);
  const counts = useMemo(() => (file?.properties ?? []).filter((property) => property.understood && property.entries.length === 0), [file]);

  const flags = useMemo(() => {
    const search = flagFilter.trim().toLowerCase();
    const rows = flagSets.flatMap((property) => property.entries.map((entry) => ({ set: property.name, value: entry.value })));
    const shown = rows.filter((row) => search.length === 0 || row.value.toLowerCase().includes(search) || row.set.toLowerCase().includes(search));

    return { shown, total: rows.length };
  }, [flagSets, flagFilter]);

  const items = useMemo(() => {
    const search = itemFilter.trim().toLowerCase();

    return itemLists.map((list) => ({
      property: list,
      shown: list.entries.filter((entry) => search.length === 0 || entry.value.toLowerCase().includes(search)),
    }));
  }, [itemLists, itemFilter]);

  const itemTotal = itemLists.reduce((total, list) => total + list.entries.length, 0);
  const itemShown = items.reduce((total, list) => total + list.shown.length, 0);
  const guides = file?.properties.find((property) => property.name === "GuideUnlocks");
  const hiddenWallsAsGuide = guides?.entries.some((entry) => entry.value === "HiddenWalls") ?? false;

  return (
    <div className="saves" data-saves={saves?.count ?? 0}>
      <aside className="saves__rail">
        <div className="tables__rail-title">Save files</div>

        {!saves && !error && <div className="note">Reading Saved/SaveGames…</div>}

        <div className="tables__sheets">
          {(saves?.files ?? []).map((entry) => (
            <button
              key={entry.name}
              className={`sheet-card${name === entry.name ? " is-active" : ""}`}
              data-save={entry.name}
              onClick={() => void open(entry.name)}
              disabled={busy}
              title={entry.path}
            >
              <strong>{entry.name}</strong>
              <span>
                {entry.message ? "cannot be read" : `${shortClass(entry.saveClass)} · ${entry.properties} propert${entry.properties === 1 ? "y" : "ies"}`}
              </span>
              <span className="mono">
                {entry.bytes.toLocaleString()} bytes{entry.message ? "" : entry.roundTrips ? " · round trip ok" : " · round trip differs"}
              </span>
            </button>
          ))}
        </div>

        {saves && saves.files.length === 0 && <div className="tables__empty">No .sav file in Saved/SaveGames.</div>}

        <div className="tables__rail-title">Folder</div>
        <div className="saves__folder mono" title={saves?.folder}>
          {saves?.folder ?? "—"}
        </div>

        <button className="btn btn--ghost btn--sm" onClick={() => void load()} disabled={busy}>
          Read again
        </button>
      </aside>

      <div className="saves__body">
        {error && (
          <div className="note note--error" data-saves-error="true">
            {error}
          </div>
        )}

        {!file && !error && <div className="note">Pick a save on the left.</div>}

        {file && (
          <>
            <div className="save-head">
              <div>
                <h3>{file.name}</h3>
                <p className="sheet-head__note mono" title={file.saveClass}>
                  {shortClass(file.saveClass)} · engine {file.engine} · packages {file.packages} · {file.customVersions} custom versions
                </p>
              </div>
              <span className="chip chip--lock" data-save-readonly="true">
                Read only
              </span>
            </div>

            <div className="note save-lock" data-save-note="true">
              {file.readOnly}
            </div>

            <div className="save-stats">
              <Stat label="Properties" value={String(file.properties.length)} />
              <Stat label="Flag entries" value={String(flags.total)} />
              <Stat label="Items" value={String(itemTotal)} />
              <Stat label="Not read" value={String(file.notRead.length)} />
            </div>

            <section className="save-section" data-save-section="flags">
              <div className="save-section__head">
                <div>
                  <h4>Flags</h4>
                  <p>Every entry of a set property, as a searchable list. The count is over all sets.</p>
                </div>
                <span className="chip">
                  <strong>{flags.shown.length}</strong> of {flags.total}
                </span>
              </div>

              <input
                className="tables__search"
                type="search"
                value={flagFilter}
                placeholder="Find a flag"
                spellCheck={false}
                onChange={(event) => setFlagFilter(event.target.value)}
                data-save-flag-search="true"
              />

              <div className="save-flags">
                {flags.shown.map((row) => (
                  <div className="save-flag" key={`${row.set}:${row.value}`} data-save-flag={row.value}>
                    <span className="save-flag__set mono">{row.set}</span>
                    <span>{row.value}</span>
                  </div>
                ))}

                {flags.shown.length === 0 && <div className="tables__empty">No flag matches that.</div>}
              </div>

              {hiddenWallsAsGuide && (
                <p className="save-hint">
                  This file holds no <span className="mono">HiddenWalls</span> property of its own: the name appears as one entry of{" "}
                  <span className="mono">GuideUnlocks</span>.
                </p>
              )}
            </section>

            {itemTotal > 0 && (
            <section className="save-section" data-save-section="items">
              <div className="save-section__head">
                <div>
                  <h4>Item lists</h4>
                  <p>One card per array of item structures. Each value is the game's own item name, then the fields it sets.</p>
                </div>
                <span className="chip">
                  <strong>{itemShown}</strong> of {itemTotal}
                </span>
              </div>

              <input
                className="tables__search"
                type="search"
                value={itemFilter}
                placeholder="Find an item"
                spellCheck={false}
                onChange={(event) => setItemFilter(event.target.value)}
                data-save-item-search="true"
              />

              <div className="save-lists">
                {items.map(({ property, shown }) => (
                  <div className="save-list" key={property.name} data-save-list={property.name}>
                    <div className="save-list__head">
                      <strong>{property.name}</strong>
                      <span className="mono">{shown.length} of {property.entries.length}</span>
                    </div>

                    <div className="save-list__items">
                      {shown.slice(0, 8).map((entry) => (
                        <div className="save-item" key={entry.key}>
                          {entry.value}
                        </div>
                      ))}

                      {shown.length > 8 && (
                        <div className="save-item save-item--more">{shown.length - 8} more; search to narrow</div>
                      )}

                      {shown.length === 0 && <div className="tables__empty">No item matches that.</div>}
                    </div>
                  </div>
                ))}
              </div>
            </section>
            )}

            {otherLists.length > 0 && (
              <section className="save-section" data-save-section="other">
                <div className="save-section__head">
                  <div>
                    <h4>Other lists</h4>
                    <p>A map this build reads, such as the rooms the save has found.</p>
                  </div>
                </div>

                {otherLists.map((property) => (
                  <ListCard key={property.name} property={property} />
                ))}
              </section>
            )}

            {counts.length > 0 && (
            <section className="save-section" data-save-section="counts">
              <div className="save-section__head">
                <div>
                  <h4>Counts and names</h4>
                  <p>The single values the save holds, such as whether this is the first run and how many times you died.</p>
                </div>
              </div>

              <div className="save-counts">
                {counts.map((property) => (
                  <div className="save-count" key={property.name} data-save-count={property.name}>
                    <span className="save-count__label">{property.name}</span>
                    <span className="save-count__value">{property.value || "empty"}</span>
                    <span className="kind kind--name mono">{property.type.replace("Property", "")}</span>
                  </div>
                ))}
              </div>
            </section>
            )}

            <section className="save-section" data-save-section="not-read">
              <div className="save-section__head">
                <div>
                  <h4>Not read</h4>
                  <p>
                    Types this build does not read. They are kept byte for byte and never guessed: the round trip covers them too.
                  </p>
                </div>
                <span className="chip">{file.notRead.length}</span>
              </div>

              {file.notRead.length === 0 && <div className="tables__empty">Every property in this save was read.</div>}

              {file.notRead.map((property) => (
                <div className="save-notread" key={property.name} data-save-notread={property.name}>
                  <span className="mono">{property.name}</span>
                  <span className="save-notread__type mono">{property.type}</span>
                  <span className="mono">{property.size.toLocaleString()} bytes</span>
                </div>
              ))}
            </section>

            <div className="note mono save-roundtrip" data-save-roundtrip={String(file.roundTrips)}>
              {file.bytes.toLocaleString()} bytes read, then written back: {file.roundTrips ? "the same bytes" : "a different file"} · written
              nowhere.
            </div>
          </>
        )}
      </div>
    </div>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div className="save-stat">
      <span className="save-stat__value">{value}</span>
      <span className="save-stat__label">{label}</span>
    </div>
  );
}

function ListCard({ property }: { property: SaveProperty }) {
  return (
    <div className="save-list">
      <div className="save-list__head">
        <strong>{property.name}</strong>
        <span className="mono">{property.entries.length}</span>
      </div>

      <div className="save-list__items">
        {property.entries.map((entry) => (
          <div className="save-item" key={entry.key}>
            <span className="mono">{entry.key}</span> {entry.value}
          </div>
        ))}
      </div>
    </div>
  );
}

function shortClass(name: string | null): string {
  if (!name) return "unknown class";
  const tail = name.slice(name.lastIndexOf("/") + 1);
  return tail.includes(".") ? tail.slice(tail.lastIndexOf(".") + 1) : tail;
}

function describe(problem: unknown): string {
  return problem instanceof Error ? problem.message : String(problem);
}
