import { useEffect, useMemo } from 'react';
import { Link, useParams } from 'react-router';
import { Download, Printer } from 'lucide-react';
import { describeError } from '../api/http';
import { usePlan } from '../api/planning';
import { useProject } from '../api/projects';
import { PlanScene2D } from '../components/plan/PlanScene2D';
import { PlanTextual } from '../components/plan/PlanTextual';
import { buildViewModel, describePosition } from '../components/plan/planView';
import { Alert, Button, Skeleton } from '../components/ui';
import { priorityLabels, unplacedReasonLabels } from '../lib/format';
import { formatLength, formatMass } from '../units';
import styles from './PrintPage.module.css';

function csvEscape(value: string | number): string {
  const text = String(value);
  return /[",\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

/** Print-optimised plan (save as PDF from the browser) plus a CSV checklist download. */
export default function PrintPage() {
  const { id } = useParams<{ id: string }>();
  const project = useProject(id);
  const planId = project.data?.selectedPlanId ?? undefined;
  const plan = usePlan(planId);
  const system = project.data?.preferredUnits ?? 'metric';
  const model = useMemo(
    () =>
      plan.data
        ? buildViewModel(
            plan.data.space,
            plan.data.placements,
            plan.data.placements,
            plan.data.loadingOrder,
          )
        : null,
    [plan.data],
  );

  useEffect(() => {
    document.title = project.data ? `${project.data.name} — loading plan` : 'Loading plan';
  }, [project.data]);

  if (project.isPending || (planId && plan.isPending))
    return (
      <div className="page">
        <Skeleton height={400} />
      </div>
    );
  if (project.isError)
    return (
      <div className="page-narrow">
        <Alert tone="danger">{describeError(project.error)}</Alert>
      </div>
    );
  if (!plan.data || !model) {
    return (
      <div className="page-narrow stack">
        <h1>No plan selected</h1>
        <Link to={`/projects/${id}?tab=plans`}>Choose a plan first</Link>
      </div>
    );
  }

  const downloadCsv = () => {
    const header = [
      'step',
      'item',
      'where',
      'from_left',
      'from_back',
      'height',
      'size',
      'weight',
      'flags',
    ];
    const rows = model.boxes.map((box) => [
      box.sequenceIndex + 1,
      box.label,
      describePosition(plan.data.space, box),
      formatLength(box.x, system),
      formatLength(box.z, system),
      formatLength(box.y, system),
      `${formatLength(box.ex, system)} x ${formatLength(box.ey, system)} x ${formatLength(box.ez, system)}`,
      formatMass(box.weightG, system),
      [
        box.fragile && 'fragile',
        box.mustStayUpright && 'upright',
        box.unloadPriority !== 'normal' && priorityLabels[box.unloadPriority],
      ]
        .filter(Boolean)
        .join('; '),
    ]);
    const csv = [header, ...rows].map((row) => row.map(csvEscape).join(',')).join('\r\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8' });
    const link = document.createElement('a');
    link.href = URL.createObjectURL(blob);
    link.download = `movestack-${project.data.name.replace(/[^a-z0-9]+/gi, '-').toLowerCase()}-checklist.csv`;
    link.click();
    URL.revokeObjectURL(link.href);
  };

  return (
    <div className={styles.sheet}>
      <div className={`row-between no-print ${styles.toolbar}`}>
        <Link to={`/projects/${id}?tab=editor`}>← Back to the workspace</Link>
        <div className="row">
          <Button
            variant="secondary"
            icon={<Download size={16} aria-hidden="true" />}
            onClick={downloadCsv}
          >
            CSV checklist
          </Button>
          <Button icon={<Printer size={16} aria-hidden="true" />} onClick={() => window.print()}>
            Print / Save as PDF
          </Button>
        </div>
      </div>

      <header className={styles.header}>
        <div>
          <p className="eyebrow">MoveStack loading plan</p>
          <h1>{project.data.name}</h1>
          <p className={styles.sub}>
            {project.data.cargoSpace.name} · interior{' '}
            {formatLength(plan.data.space.widthMm, system)} ×{' '}
            {formatLength(plan.data.space.heightMm, system)} ×{' '}
            {formatLength(plan.data.space.depthMm, system)} · door{' '}
            {formatLength(plan.data.space.doorWidthMm, system)} ×{' '}
            {formatLength(plan.data.space.doorHeightMm, system)}
          </p>
        </div>
        <div className={styles.meta}>
          <span>{plan.data.label}</span>
          <span>
            {plan.data.placedCount}/{plan.data.totalInstances} items ·{' '}
            {formatMass(plan.data.placedWeightG, system)}
          </span>
        </div>
      </header>

      <p className={styles.summary}>{plan.data.summary}</p>

      <PlanScene2D
        model={model}
        visibleIds={null}
        selectedId={null}
        invalidIds={new Set()}
        showLabels
        onSelect={() => undefined}
        interactive={false}
      />

      <table className={styles.table}>
        <caption className="visually-hidden">Loading checklist</caption>
        <thead>
          <tr>
            <th>#</th>
            <th>Item</th>
            <th>Where</th>
            <th>From left</th>
            <th>From back</th>
            <th>Height</th>
            <th>Weight</th>
            <th>Notes</th>
            <th aria-label="Done" />
          </tr>
        </thead>
        <tbody>
          {model.boxes.map((box) => (
            <tr key={box.id}>
              <td className="mono">{box.sequenceIndex + 1}</td>
              <td>{box.label}</td>
              <td>{describePosition(plan.data.space, box)}</td>
              <td className="mono">{formatLength(box.x, system)}</td>
              <td className="mono">{formatLength(box.z, system)}</td>
              <td className="mono">{box.y === 0 ? 'floor' : formatLength(box.y, system)}</td>
              <td className="mono">{formatMass(box.weightG, system)}</td>
              <td>
                {[
                  box.fragile && 'Fragile',
                  box.mustStayUpright && 'Upright',
                  box.unloadPriority !== 'normal' && priorityLabels[box.unloadPriority],
                ]
                  .filter(Boolean)
                  .join(', ')}
              </td>
              <td className={styles.checkbox} aria-hidden="true">
                ☐
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      {plan.data.unplaced.length > 0 ? (
        <section>
          <h2>Not placed</h2>
          <ul>
            {plan.data.unplaced.map((item) => (
              <li key={item.instanceId}>
                {item.label} — {unplacedReasonLabels[item.reason] ?? item.reason}
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      <details className="no-print">
        <summary>Full text description</summary>
        <PlanTextual model={model} system={system} />
      </details>
      <p className={styles.footnote}>
        Items are planned as rectangular boxes with a 70% minimum support rule and no modelling of
        straps, friction or deformation. Verify real measurements before loading.
      </p>
    </div>
  );
}
