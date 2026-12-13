import { useEffect, useState } from "react";
import type { ReactNode } from "react";
import { api } from "./api";
import type { GateFinding, GateResult } from "./types";

/// <summary>
/// The install gate on the connected game folder. It reads every rule, dry-runs a
/// pending write, and says plainly what blocks an install and what stays unproven.
/// </summary>
export function GatePanel() {
  const [gate, setGate] = useState<GateResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);

    try {
      setGate(await api.gate());
      setError(null);
    } catch (problem) {
      setError(describe(problem));
      setGate(null);
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    void load();
    // One run when the panel opens; every later run is a button.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const errors = gate?.findings.filter((finding) => finding.level === "error") ?? [];
  const unproven = gate?.findings.filter((finding) => finding.level === "unproven") ?? [];
  const warnings = gate?.findings.filter((finding) => finding.level === "warning") ?? [];

  return (
    <div className="gate" data-gate={gate?.canInstall ?? false}>
      <header className="gate__head">
        <div>
          <h3>Install gate</h3>
          <p className="sheet-head__note">
            Every rule across the game&apos;s tables, the save and the layout, then a dry run of the pending write. Nothing installs while
            an error stands.
          </p>
        </div>

        <div className="gate__actions">
          {gate && (
            <span className={`chip gate__verdict ${gate.canInstall ? "is-open" : "is-blocked"}`} data-gate-verdict={gate.canInstall}>
              {gate.canInstall ? "No error stands" : "Blocked"}
            </span>
          )}
          <button className="btn btn--ghost btn--sm" onClick={() => void load()} disabled={busy}>
            Run again
          </button>
        </div>
      </header>

      {error && (
        <div className="note note--error" data-gate-error="true">
          {error}
        </div>
      )}

      {!gate && !error && <div className="note">Reading the game folder and running the rules…</div>}

      {gate && (
        <>
          <div className="note" data-gate-summary="true">
            {gate.summary}
          </div>

          <div className="gate__stats">
            <Stat label="Errors" value={String(gate.errors)} tone={gate.errors > 0 ? "error" : "ok"} />
            <Stat label="Unproven" value={String(gate.unproven)} tone={gate.unproven > 0 ? "unproven" : "ok"} />
            <Stat label="Warnings" value={String(gate.warnings)} tone="ok" />
            <Stat label="Writes proved" value={`${gate.writes.filter((write) => write.proven).length}/${gate.writes.length}`} tone="ok" />
          </div>

          <div className="note gate__note">
            <strong>{gate.note}</strong>
            <div className="mono">{gate.game}</div>
            {gate.layout && <div className="mono">layout: {gate.layout}</div>}
          </div>

          <Section title="Errors" count={errors.length} empty="No rule found an error.">
            {errors.map((finding, index) => (
              <FindingRow key={`error-${index}`} finding={finding} />
            ))}
          </Section>

          <Section title="Unproven" count={unproven.length} empty="Nothing was left unproven.">
            <p className="gate__hint">These did not pass. The value behind them was not read, so the gate never counts them as clean.</p>
            {unproven.map((finding, index) => (
              <FindingRow key={`unproven-${index}`} finding={finding} />
            ))}
          </Section>

          <Section title="Pending writes" count={gate.writes.length} empty="Nothing is pending, so there was nothing to dry-run.">
            {gate.writes.map((write, index) => (
              <div className="gate-write" key={`write-${index}`} data-gate-write={write.target}>
                <span className={`gate__tag ${write.proven ? "is-proven" : "is-unproven"}`}>{write.proven ? "proven" : "unproven"}</span>
                <span className="gate-write__what">
                  <strong>{write.kind}</strong> {write.what}
                  <span className="mono gate-write__note">{write.note}</span>
                </span>
                <span className="mono gate-write__target">{write.target}</span>
              </div>
            ))}
          </Section>

          {warnings.length > 0 && (
            <Section title="Warnings" count={warnings.length} empty="">
              {warnings.map((finding, index) => (
                <FindingRow key={`warning-${index}`} finding={finding} />
              ))}
            </Section>
          )}

          <Section title="What stays unproven" count={gate.staysUnproven.length} empty="Nothing.">
            {gate.staysUnproven.map((sentence, index) => (
              <div className="gate__sentence" key={`sentence-${index}`}>
                {sentence}
              </div>
            ))}
          </Section>
        </>
      )}
    </div>
  );
}

function FindingRow({ finding }: { finding: GateFinding }) {
  const where = [finding.file, finding.row, finding.field].filter((part) => part.length > 0).join(" · ");

  return (
    <div className={`gate-finding is-${finding.level}`} data-gate-finding={finding.code}>
      <div className="gate-finding__head">
        <span className={`gate__tag is-${finding.level}`}>{finding.level}</span>
        <span className="mono gate-finding__code">{finding.code}</span>
        <span className="mono gate-finding__where">{where}</span>
      </div>
      <p>{finding.message}</p>
    </div>
  );
}

function Section({ title, count, empty, children }: { title: string; count: number; empty: string; children: ReactNode }) {
  return (
    <section className="gate__section">
      <div className="gate__section-head">
        <h4>{title}</h4>
        <span className="chip">{count}</span>
      </div>
      {count === 0 && <div className="tables__empty">{empty}</div>}
      {children}
    </section>
  );
}

function Stat({ label, value, tone }: { label: string; value: string; tone: "ok" | "error" | "unproven" }) {
  return (
    <div className={`gate__stat is-${tone}`}>
      <span className="gate__stat-value">{value}</span>
      <span className="gate__stat-label">{label}</span>
    </div>
  );
}

function describe(problem: unknown): string {
  return problem instanceof Error ? problem.message : String(problem);
}
