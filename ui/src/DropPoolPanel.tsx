import { useEffect, useState } from "react";
import { api } from "./api";
import type { DropPoolResult } from "./types";

type Notice = { kind: "ok" | "error"; text: string };

type Props = {
  onNotice: (notice: Notice | null) => void;
};

/// <summary>
/// The link from an enemy to the items it drops: the pool in DT_EnemyDropParameter,
/// the weight of each item, and the two rates on BP_Enemy. The ratio is a weight, so
/// the column is a share of the pool's total, never a chance. This view writes nothing.
/// </summary>
export function DropPoolPanel({ onNotice }: Props) {
  const [data, setData] = useState<DropPoolResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function load() {
    setBusy(true);

    try {
      const result = await api.dropPool();
      setData(result);
      setError(null);
      onNotice({ kind: "ok", text: `The pool holds ${result.withRatio} item(s) with a ratio, ${result.total} in all, read in ${result.milliseconds} ms.` });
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

  const items = data?.items ?? [];

  return (
    <div className="chests" data-drop-pool-panel="true">
      <div className="chests__head">
        <span className="mono">
          {data?.rows ?? 0} row(s) · {data?.withRatio ?? 0} with a ratio · total {data?.total ?? 0} · read {data?.milliseconds ?? 0} ms
        </span>
        <button className="btn btn--sm" disabled={busy} data-drop-pool-read="true" onClick={() => void load()}>
          Read again
        </button>
      </div>

      {error && (
        <div className="note note--error" data-drop-pool-error="true">
          {error}
        </div>
      )}

      {data && (
        <>
          <div className="chest-card" data-drop-pool-rates="true">
            <header className="chest-card__head">
              <h3>BP_Enemy</h3>
              <span className="chip">the chance a drop happens</span>
            </header>

            {data.ratesNote ? (
              <div className="note">{data.ratesNote}</div>
            ) : (
              <div className="collision__row">
                <span className="mono">BaseItemDropRate</span>
                <span className="mono">{data.baseItemDropRate}</span>
                <span className="mono">GoldenItemDropRate</span>
                <span className="mono">{data.goldenItemDropRate}</span>
              </div>
            )}

            <div className="note">
              These two are a chance: a number from 0 to 1. The table below is a different thing: a weight. The game rolls the chance first,
              then picks one item from the pool by its weight.
            </div>
          </div>

          <div className="collision__rows" data-drop-pool-items="true">
            {items.map((item) => (
              <div className="collision__row" key={item.item} data-drop-pool-item={item.item}>
                <span className="mono">{item.item}</span>
                <span className="mono">ratio {item.ratio}</span>
                <span className="mono">{item.share}% of {data.total}</span>
              </div>
            ))}
          </div>

          {data.withoutRatio.length > 0 && (
            <div className="note" data-drop-pool-without-ratio="true">
              {data.withoutRatio.length} row(s) hold no DropRatio, so they are not in the pool: {data.withoutRatio.join(", ")}.
            </div>
          )}

          <div className="note note--ok" data-drop-pool-sentence="true">
            <strong>In one sentence.</strong> {data.withRatio} items share a pool of {data.total} units, and the enemy&apos;s own rate decides
            whether a drop happens at all: {data.baseItemDropRate} of the time, or {data.goldenItemDropRate} for a golden drop. When it does, the
            game picks one item by its share of the pool, so Potion comes up about four times as often as PotionSuper.
          </div>

          <div className="note">
            <strong>What DropRatio weighs.</strong> It weighs one item against the others in this one pool: Potion holds 27 of the 114 units, so
            its share is 23.7%. It is not a percent, because the ten values add up past 100, and the candle drop groups of the same game hold a
            ratio of {data.candleTotal} across {data.candleGroups} rows. That the game divides by a total is in <span className="mono">BP_Enemy</span>,
            whose drop function keeps <span className="mono">TotalDropRatio</span> and <span className="mono">CurrentDropRate</span> and calls
            <span className="mono"> Divide_DoubleDouble</span> and <span className="mono">RandomFloat</span>. The comparison itself is bytecode,
            which this build does not read: so the column is a share, not a chance, and no table links one enemy to this pool. This view writes
            nothing.
          </div>

          {data.notes.length > 0 && <div className="note">{data.notes.join(" ")}</div>}
          <div className="note mono">{data.path}</div>
        </>
      )}
    </div>
  );
}

function describe(problem: unknown) {
  if (problem instanceof Error) return problem.message;

  return String(problem);
}
