import type { PlanSummary, ScoreBreakdown, UnitSystem } from '../../api/types';
import { unplacedReasonLabels, warningLabels } from '../../lib/format';
import { formatMass, formatPercent, formatVolume } from '../../units';
import { Badge, Card } from '../ui';
import styles from './plan.module.css';

const scoreRows: { key: keyof ScoreBreakdown; label: string; weight: string }[] = [
  { key: 'placedRatio', label: 'Items placed', weight: '40%' },
  { key: 'volumeUtilization', label: 'Volume used', weight: '15%' },
  { key: 'payloadUtilization', label: 'Payload used', weight: '5%' },
  { key: 'balance', label: 'Weight balance', weight: '10%' },
  { key: 'stability', label: 'Stacking support', weight: '10%' },
  { key: 'accessibility', label: 'Need-first reachable', weight: '15%' },
  { key: 'compactness', label: 'Compactness', weight: '5%' },
];

export function ScoreBreakdownView({
  score,
  hasPayload,
}: {
  score: ScoreBreakdown;
  hasPayload: boolean;
}) {
  return (
    <div className="stack" style={{ gap: 'var(--space-2)' }} aria-label="Score breakdown">
      {scoreRows
        .filter((row) => hasPayload || row.key !== 'payloadUtilization')
        .map((row) => (
          <div key={row.key} className={styles.scoreRow}>
            <span title={`Weight ${row.weight}`}>{row.label}</span>
            <div
              className={styles.scoreTrack}
              role="meter"
              aria-label={row.label}
              aria-valuenow={Math.round(score[row.key] * 100)}
              aria-valuemin={0}
              aria-valuemax={100}
            >
              <div
                className={styles.scoreFill}
                style={{ width: `${Math.round(score[row.key] * 100)}%` }}
              />
            </div>
            <span className="mono small">{formatPercent(score[row.key])}</span>
          </div>
        ))}
      <div className={styles.scoreRow}>
        <strong>Overall</strong>
        <span />
        <strong className="mono">{score.total.toFixed(2)}</strong>
      </div>
    </div>
  );
}

export function WarningList({
  warnings,
  unplaced,
}: {
  warnings: PlanSummary['warnings'];
  unplaced: PlanSummary['unplaced'];
}) {
  if (warnings.length === 0 && unplaced.length === 0)
    return <p className="muted small">No warnings.</p>;
  const grouped = new Map<string, number>();
  for (const warning of warnings) grouped.set(warning.code, (grouped.get(warning.code) ?? 0) + 1);
  return (
    <ul className={styles.warningList}>
      {unplaced.map((item) => (
        <li key={item.instanceId}>
          <Badge tone="danger">Not placed</Badge> {item.label}: {item.message}
          <span className="muted"> ({unplacedReasonLabels[item.reason] ?? item.reason})</span>
        </li>
      ))}
      {[...grouped.entries()].map(([code, count]) => (
        <li key={code}>
          <Badge tone="warning">Warning</Badge> {warningLabels[code] ?? code}
          {count > 1 ? ` (×${count})` : ''}
        </li>
      ))}
    </ul>
  );
}

export function CandidateCard({
  candidate,
  selected,
  system,
  hasPayload,
  spaceVolumeMm3,
  onSelect,
  onOpen,
  busy,
  children,
}: {
  candidate: PlanSummary;
  selected: boolean;
  system: UnitSystem;
  hasPayload: boolean;
  spaceVolumeMm3: number;
  onSelect: () => void;
  onOpen: () => void;
  busy?: boolean;
  children?: React.ReactNode;
}) {
  return (
    <Card as="article" className={styles.candidate} interactive selected={selected}>
      <div className="row-between">
        <h3>{candidate.label}</h3>
        {selected ? (
          <Badge tone="accent">Selected</Badge>
        ) : candidate.isManuallyEdited ? (
          <Badge>Edited</Badge>
        ) : null}
      </div>
      {children}
      <p>{candidate.summary}</p>
      <p className="muted small mono">
        {candidate.placedCount}/{candidate.totalInstances} items ·{' '}
        {formatVolume(candidate.usedVolumeMm3, system)} (
        {formatPercent(spaceVolumeMm3 ? candidate.usedVolumeMm3 / spaceVolumeMm3 : 0)}) ·{' '}
        {formatMass(candidate.placedWeightG, system)}
      </p>
      <details>
        <summary className="small">
          Score {candidate.score.total.toFixed(2)} — how it was rated
        </summary>
        <div style={{ paddingTop: 'var(--space-3)' }} className="stack">
          <ScoreBreakdownView score={candidate.score} hasPayload={hasPayload} />
          <WarningList warnings={candidate.warnings} unplaced={candidate.unplaced} />
          <p className="faint small">Strategy {candidate.strategyName}</p>
        </div>
      </details>
      <div className="row">
        <button
          type="button"
          className={styles.toggle}
          aria-pressed={selected}
          onClick={onSelect}
          disabled={busy || selected}
        >
          {selected ? 'Selected plan' : 'Use this plan'}
        </button>
        <button type="button" className={styles.toggle} onClick={onOpen}>
          Open in 3D
        </button>
      </div>
    </Card>
  );
}
