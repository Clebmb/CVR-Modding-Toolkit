import { useEffect, useState } from "react";
import { api } from "./api";
import type { ItemResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// One item's card: what it is, what its use points at, where it can drop, and what
/// holds it. A name a pool or a save list uses with no row is the fault that breaks a
/// run, so it shows on that name's own card. This view reads and writes nothing.
/// </summary>
export function ItemPanel({ onNotice }: Props) {
  const [name, setName] = useState("Potion");
  const [data, setData] = useState<ItemResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function look(next: string) {
    if (!next.trim()) {
      const text = "Type an item name first, for example Potion.";
      setError(text);
      onNotice({ kind: "error", text });
      return;
    }

    setBusy(true);

    try {
      const result = await api.item(next.trim());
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

  useEffect(() => {
    void look("Potion");
    // One read when the panel opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const card = data?.card ?? null;

  return (
    <div className="chests" data-item-panel="true">
      <div className="chests__head">
        <span className="mono">
          {data?.rows ?? 0} row(s) in DT_ItemParameter · {data?.poolNames ?? 0} in a drop pool · {data?.saveNames ?? 0} in the save&apos;s lists ·{" "}
          {data?.missingRows ?? 0} with no row · {data?.milliseconds ?? 0} ms
        </span>
        <label className="chests__pick">
          <span>Item</span>
          <input
            value={name}
            data-item-name="true"
            onChange={(event) => setName(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === "Enter") void look(name);
            }}
          />
        </label>
        <button className="btn btn--sm" disabled={busy} data-item-look="true" onClick={() => void look(name)}>
          Open
        </button>
      </div>

      {error && (
        <div className="note note--error" data-item-error="true">
          {error}
        </div>
      )}

      {data && (
        <div className="note" data-item-sum="true">
          {data.sum}
        </div>
      )}

      {(data?.missing.length ?? 0) > 0 && (
        <div className="note note--error" data-item-faulted="true">
          Names a pool or a save list holds with no row: {data?.missing.join(" · ")}
        </div>
      )}

      {card && (
        <div className="item__card" data-item-card={card.name} data-item-state={card.hasRow ? "row" : "no-row"}>
          <header className="item__head">
            <h3 className="mono">{card.name}</h3>
            <span className="chip">{card.hasRow ? "a row in DT_ItemParameter" : "no row in DT_ItemParameter"}</span>
          </header>

          {card.faults.map((fault) => (
            <div className="note note--error" key={fault} data-item-fault="true">
              {fault}
            </div>
          ))}

          <div className="item__grid">
            <section className="item__part">
              <h4>What it is</h4>
              {card.base.length === 0 ? (
                <div className="note">The base table holds no row for this name.</div>
              ) : (
                card.base.map((field) => (
                  <div className="collision__row" key={field.name}>
                    <span className="mono">{field.name}</span>
                    <span className="mono">{field.value || "(empty)"}</span>
                  </div>
                ))
              )}
            </section>

            <section className="item__part">
              <h4>Its kind row</h4>
              {card.kinds.length === 0 ? (
                <div className="note">No kind table holds a row with this name.</div>
              ) : (
                card.kinds.map((kind) => (
                  <div key={kind.table}>
                    <div className="mono">{kind.table}</div>
                    {kind.fields.map((field) => (
                      <div className="collision__row" key={field.name}>
                        <span className="mono">{field.name}</span>
                        <span className="mono">{field.value || "(empty)"}</span>
                      </div>
                    ))}
                  </div>
                ))
              )}
            </section>

            <section className="item__part">
              <h4>What it points at</h4>
              {card.points.length === 0 ? (
                <div className="note">Its rows name no class.</div>
              ) : (
                card.points.map((point) => (
                  <div className="flipbook__frame" key={point.field + point.asset}>
                    <div className="collision__row">
                      <span className="mono">{point.field}</span>
                      <span className="mono">{point.class}</span>
                      <span className="mono">{point.found ? "package found" : "no package"}</span>
                    </div>
                    <div className="note mono">{point.asset}</div>
                  </div>
                ))
              )}
            </section>

            <section className="item__part">
              <h4>Where it can drop</h4>
              {card.drops.length === 0 ? (
                <div className="note">No pool names this item.</div>
              ) : (
                card.drops.map((drop) => (
                  <div className="flipbook__frame" key={drop.pool}>
                    <div className="collision__row">
                      <span className="mono">{drop.pool}</span>
                      <span className="mono">ratio {drop.ratio}</span>
                    </div>
                    <div className="note">{drop.share}% of the pool</div>
                  </div>
                ))
              )}
            </section>

            <section className="item__part">
              <h4>What holds it</h4>
              {card.lists.length === 0 ? (
                <div className="note">No save list holds this name.</div>
              ) : (
                card.lists.map((list) => (
                  <div className="collision__row" key={list.list}>
                    <span className="mono">{list.list}</span>
                    <span className="mono">{list.count} entries</span>
                  </div>
                ))
              )}
            </section>
          </div>

          {data && data.brokenPoints.length > 0 && (
            <div className="note" data-item-broken="true">
              Classes a kind row names with no package: {data.brokenPoints.map((point) => `${point.class} (${point.package})`).join(" · ")}
            </div>
          )}
        </div>
      )}

      {data && (
        <div className="note">
          A pool row is named after the item it drops, so its name is the link. A candle drop is a pickup and not an item: the candle table holds
          it and DT_ItemParameter does not, and the card says so. The save lists hold every row of their kind, so a list holding a name is the
          save&apos;s list, not proof that the player owns the item. The class a weapon or a special spawns is a soft object path; this view names
          the class and says whether its package is there.
        </div>
      )}

      {data && data.notes.length > 0 && <div className="note">{data.notes.join(" ")}</div>}
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
