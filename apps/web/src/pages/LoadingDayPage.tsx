import { useMemo, useState } from 'react';
import { Link, useParams } from 'react-router';
import { ArrowLeft, Check, ChevronLeft, ChevronRight, Filter, Undo2 } from 'lucide-react';
import { describeError } from '../api/http';
import { useLoadingProgress, usePlan, useSaveLoadingProgress } from '../api/planning';
import { useProject } from '../api/projects';
import type { Plan, UnitSystem } from '../api/types';
import { PlanViewer } from '../components/plan/PlanViewer';
import { buildViewModel, describePosition } from '../components/plan/planView';
import { Alert, Badge, Button, LinkButton, Skeleton, useToast } from '../components/ui';
import { priorityLabels, unplacedReasonLabels } from '../lib/format';
import { formatLength, formatMass } from '../units';
import styles from './LoadingDayPage.module.css';

interface ChecklistProps {
  plan: Plan;
  system: UnitSystem;
  loaded: Set<string>;
  onToggle: (id: string, loaded: boolean) => void;
  title: string;
  backTo: string;
  saving?: boolean;
  saveError?: string | null;
}

/** Shared by the owner's loading-day page and the read-only shared view (progress kept locally there). */
export function LoadingChecklist({
  plan,
  system,
  loaded,
  onToggle,
  title,
  backTo,
  saving,
  saveError,
}: ChecklistProps) {
  const model = useMemo(
    () => buildViewModel(plan.space, plan.placements, plan.placements, plan.loadingOrder),
    [plan],
  );
  const firstPending = model.boxes.findIndex((box) => !loaded.has(box.id));
  const [rawIndex, setIndex] = useState(
    firstPending === -1 ? Math.max(0, model.boxes.length - 1) : firstPending,
  );
  const [filter, setFilter] = useState<'all' | 'remaining' | 'warnings'>('all');
  const [history, setHistory] = useState<string[]>([]);
  const total = model.boxes.length;
  const index = Math.min(rawIndex, Math.max(0, total - 1));
  const current = model.boxes[index];
  const done = model.boxes.filter((box) => loaded.has(box.id)).length;
  const warningIds = useMemo(
    () => new Set(plan.warnings.map((warning) => warning.instanceId).filter(Boolean) as string[]),
    [plan.warnings],
  );

  const visible = model.boxes.filter((box) =>
    filter === 'remaining'
      ? !loaded.has(box.id)
      : filter === 'warnings'
        ? warningIds.has(box.id)
        : true,
  );

  const mark = (value: boolean) => {
    if (!current) return;
    onToggle(current.id, value);
    setHistory((entries) => [...entries, current.id].slice(-30));
    if (value) {
      const next = model.boxes.findIndex(
        (box, position) => position > index && !loaded.has(box.id),
      );
      if (next !== -1) setIndex(next);
    }
  };

  const undo = () => {
    const last = history[history.length - 1];
    if (!last) return;
    setHistory((entries) => entries.slice(0, -1));
    onToggle(last, !loaded.has(last));
    const position = model.boxes.findIndex((box) => box.id === last);
    if (position !== -1) setIndex(position);
  };

  return (
    <div className={styles.page}>
      <header className={styles.header}>
        <Link to={backTo} className={styles.back} aria-label="Back to the plan">
          <ArrowLeft size={20} aria-hidden="true" />
        </Link>
        <div className={styles.headerText}>
          <p className="eyebrow">Loading day</p>
          <h1 className={styles.title}>{title}</h1>
        </div>
        <div className={styles.progress} aria-live="polite">
          <span className="mono">
            {done}/{total}
          </span>
          <span className="muted small">loaded</span>
        </div>
      </header>
      {saveError ? <Alert tone="warning">{saveError}</Alert> : null}

      {current ? (
        <section className={styles.current} aria-labelledby="current-step">
          <div className="row-between">
            <h2 id="current-step" className={styles.stepTitle}>
              Step {index + 1} of {total}
            </h2>
            {loaded.has(current.id) ? (
              <Badge tone="success">Loaded</Badge>
            ) : (
              <Badge tone="accent">Next up</Badge>
            )}
          </div>
          <p className={styles.itemName}>{current.label}</p>
          <p className={styles.where}>{describePosition(plan.space, current)}</p>
          <dl className={styles.facts}>
            <dt>Size</dt>
            <dd>
              {formatLength(current.ex, system)} × {formatLength(current.ey, system)} ×{' '}
              {formatLength(current.ez, system)}
            </dd>
            <dt>Weight</dt>
            <dd>{formatMass(current.weightG, system)}</dd>
            <dt>From the left</dt>
            <dd>{formatLength(current.x, system)}</dd>
            <dt>From the back</dt>
            <dd>{formatLength(current.z, system)}</dd>
            <dt>Height off floor</dt>
            <dd>{current.y === 0 ? 'on the floor' : formatLength(current.y, system)}</dd>
          </dl>
          <div className="row">
            {current.fragile ? <Badge tone="warning">Fragile</Badge> : null}
            {current.mustStayUpright ? <Badge>Keep upright</Badge> : null}
            {current.unloadPriority !== 'normal' ? (
              <Badge tone="accent">{priorityLabels[current.unloadPriority]}</Badge>
            ) : null}
            {warningIds.has(current.id) ? <Badge tone="warning">Check placement</Badge> : null}
          </div>
          <div className={styles.actions}>
            <Button
              variant="secondary"
              size="large"
              icon={<ChevronLeft size={20} aria-hidden="true" />}
              onClick={() => setIndex((value) => Math.max(0, value - 1))}
              disabled={index === 0}
            >
              Previous
            </Button>
            {loaded.has(current.id) ? (
              <Button
                variant="secondary"
                size="large"
                icon={<Undo2 size={20} aria-hidden="true" />}
                onClick={() => mark(false)}
                loading={saving}
              >
                Not loaded
              </Button>
            ) : (
              <Button
                size="large"
                icon={<Check size={20} aria-hidden="true" />}
                onClick={() => mark(true)}
                loading={saving}
              >
                Loaded
              </Button>
            )}
            <Button
              variant="secondary"
              size="large"
              icon={<ChevronRight size={20} aria-hidden="true" />}
              onClick={() => setIndex((value) => Math.min(total - 1, value + 1))}
              disabled={index >= total - 1}
            >
              Next
            </Button>
          </div>
          {history.length > 0 ? (
            <Button
              variant="ghost"
              size="small"
              onClick={undo}
              icon={<Undo2 size={14} aria-hidden="true" />}
            >
              Undo last change
            </Button>
          ) : null}
        </section>
      ) : (
        <Alert tone="neutral">This plan has no placed items.</Alert>
      )}

      <section aria-label="Where it goes" className={styles.preview}>
        <PlanViewer
          model={model}
          system={system}
          selectedId={current?.id ?? null}
          onSelect={(id) => {
            const position = model.boxes.findIndex((box) => box.id === id);
            if (position !== -1) setIndex(position);
          }}
          step={index + 1}
          showSequenceControls={false}
        />
      </section>

      <section className={styles.list} aria-label="All steps">
        <div className="row-between">
          <h2 className={styles.stepTitle}>All steps</h2>
          <div className={styles.filters} role="group" aria-label="Filter steps">
            <Filter size={14} aria-hidden="true" />
            {(['all', 'remaining', 'warnings'] as const).map((option) => (
              <button
                key={option}
                type="button"
                aria-pressed={filter === option}
                onClick={() => setFilter(option)}
              >
                {option === 'all' ? 'All' : option === 'remaining' ? 'Remaining' : 'Warnings'}
              </button>
            ))}
          </div>
        </div>
        <ol className={styles.steps}>
          {visible.map((box) => (
            <li key={box.id}>
              <button
                type="button"
                className={styles.stepRow}
                data-done={loaded.has(box.id) || undefined}
                aria-current={box.id === current?.id ? 'step' : undefined}
                onClick={() => setIndex(model.boxes.indexOf(box))}
              >
                <span className={styles.stepNumber}>{box.sequenceIndex + 1}</span>
                <span className={styles.stepLabel}>{box.label}</span>
                <span className="muted small">{describePosition(plan.space, box)}</span>
                {loaded.has(box.id) ? <Check size={18} aria-label="loaded" /> : null}
              </button>
            </li>
          ))}
          {visible.length === 0 ? (
            <li className="muted small">Nothing matches this filter.</li>
          ) : null}
        </ol>
        {plan.unplaced.length > 0 ? (
          <Alert
            tone="warning"
            title={`${plan.unplaced.length} item${plan.unplaced.length === 1 ? ' was' : 's were'} not placed`}
          >
            <ul style={{ margin: 0, paddingLeft: '1.2em' }}>
              {plan.unplaced.map((item) => (
                <li key={item.instanceId}>
                  {item.label} — {unplacedReasonLabels[item.reason] ?? item.reason}
                </li>
              ))}
            </ul>
          </Alert>
        ) : null}
      </section>
    </div>
  );
}

export default function LoadingDayPage() {
  const { id } = useParams<{ id: string }>();
  const project = useProject(id);
  const planId = project.data?.selectedPlanId ?? undefined;
  const plan = usePlan(planId);
  const progress = useLoadingProgress(planId);
  const save = useSaveLoadingProgress();
  const toast = useToast();
  const [saveError, setSaveError] = useState<string | null>(null);
  const loaded = useMemo(() => new Set(progress.data?.loadedInstanceIds ?? []), [progress.data]);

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
  if (!planId || !plan.data) {
    return (
      <div className="page-narrow stack">
        <h1>No plan selected</h1>
        <p className="lede">Generate plans and select one before loading day.</p>
        <LinkButton to={`/projects/${id}?tab=plans`}>Open the plans</LinkButton>
      </div>
    );
  }

  const toggle = (instanceId: string, value: boolean) => {
    const next = new Set(loaded);
    if (value) next.add(instanceId);
    else next.delete(instanceId);
    save.mutate(
      { planId, loadedInstanceIds: [...next] },
      {
        onSuccess: () => setSaveError(null),
        onError: (error) => {
          setSaveError(
            `Progress could not be saved (${describeError(error)}). It will be retried when you tap again.`,
          );
          toast('Progress not saved.', 'error');
        },
      },
    );
  };

  return (
    <LoadingChecklist
      plan={plan.data}
      system={project.data.preferredUnits}
      loaded={loaded}
      onToggle={toggle}
      title={project.data.name}
      backTo={`/projects/${id}?tab=editor`}
      saving={save.isPending}
      saveError={saveError}
    />
  );
}
