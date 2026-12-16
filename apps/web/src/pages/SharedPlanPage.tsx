import { useEffect, useMemo, useState } from 'react';
import { Link, useParams } from 'react-router';
import { Boxes, ClipboardList } from 'lucide-react';
import { isApiError } from '../api/http';
import { useSharedPlan } from '../api/planning';
import { PlanViewer } from '../components/plan/PlanViewer';
import { WarningList } from '../components/plan/PlanDetails';
import { buildViewModel } from '../components/plan/planView';
import { Alert, Badge, Button, Skeleton } from '../components/ui';
import { formatDate } from '../lib/format';
import { formatLength, formatMass, formatPercent } from '../units';
import { LoadingChecklist } from './LoadingDayPage';

function useNoIndex() {
  useEffect(() => {
    const meta = document.createElement('meta');
    meta.name = 'robots';
    meta.content = 'noindex, nofollow';
    document.head.appendChild(meta);
    return () => meta.remove();
  }, []);
}

/** Read-only shared view. Loading progress for viewers is kept in this browser only (no secrets stored). */
export default function SharedPlanPage() {
  const { token } = useParams<{ token: string }>();
  const shared = useSharedPlan(token);
  const [mode, setMode] = useState<'plan' | 'checklist'>('plan');
  const [selected, setSelected] = useState<string | null>(null);
  const storageKey = `movestack.shared-progress.${shared.data?.plan.id ?? 'none'}`;
  // Viewer progress lives in this browser only; it is read once per plan and overridden by local changes.
  const stored = useMemo(() => {
    if (!shared.data) return new Set<string>();
    try {
      const raw = window.localStorage.getItem(storageKey);
      return new Set(raw ? (JSON.parse(raw) as string[]) : []);
    } catch {
      return new Set<string>();
    }
  }, [shared.data, storageKey]);
  const [override, setOverride] = useState<{ key: string; loaded: Set<string> } | null>(null);
  const loaded = override?.key === storageKey ? override.loaded : stored;
  useNoIndex();

  const model = useMemo(
    () =>
      shared.data
        ? buildViewModel(
            shared.data.plan.space,
            shared.data.plan.placements,
            shared.data.plan.placements,
            shared.data.plan.loadingOrder,
          )
        : null,
    [shared.data],
  );

  if (shared.isPending) {
    return (
      <div className="page" aria-busy="true">
        <Skeleton height={400} />
      </div>
    );
  }

  if (shared.isError || !shared.data || !model) {
    const limited = isApiError(shared.error) && shared.error.status === 429;
    return (
      <div className="page-narrow stack">
        <p className="eyebrow">Shared plan</p>
        <h1>{limited ? 'Too many attempts' : 'This link is not available'}</h1>
        <p className="lede">
          {limited
            ? 'Please wait a minute before opening shared links again.'
            : 'The link may have expired, been revoked by its owner, or never existed. Ask the person who shared it for a new one.'}
        </p>
        <Link to="/">What is MoveStack?</Link>
      </div>
    );
  }

  const { plan, projectName, preferredUnits, cargoSpaceName, expiresAt } = shared.data;

  if (mode === 'checklist') {
    return (
      <LoadingChecklist
        plan={plan}
        system={preferredUnits}
        loaded={loaded}
        onToggle={(id, value) => {
          const next = new Set(loaded);
          if (value) next.add(id);
          else next.delete(id);
          setOverride({ key: storageKey, loaded: next });
          window.localStorage.setItem(storageKey, JSON.stringify([...next]));
        }}
        title={projectName}
        backTo={`/s/${token ?? ''}`}
      />
    );
  }

  return (
    <div className="page stack" style={{ gap: 'var(--space-6)' }}>
      <header className="row-between">
        <div className="stack" style={{ gap: 'var(--space-1)' }}>
          <p className="eyebrow">
            <Boxes size={14} aria-hidden="true" /> Shared read-only plan
          </p>
          <h1>{projectName}</h1>
          <p className="muted small">
            {cargoSpaceName} · {formatLength(plan.space.widthMm, preferredUnits)} ×{' '}
            {formatLength(plan.space.heightMm, preferredUnits)} ×{' '}
            {formatLength(plan.space.depthMm, preferredUnits)} · link expires{' '}
            {formatDate(expiresAt)}
          </p>
        </div>
        <div className="row">
          <Badge tone="accent">{plan.label}</Badge>
          <Button
            variant="secondary"
            icon={<ClipboardList size={16} aria-hidden="true" />}
            onClick={() => setMode('checklist')}
          >
            Loading checklist
          </Button>
        </div>
      </header>

      <Alert tone="neutral">
        {plan.summary} {plan.placedCount}/{plan.totalInstances} items placed ·{' '}
        {formatPercent(plan.score.volumeUtilization)} of the space ·{' '}
        {formatMass(plan.placedWeightG, preferredUnits)}.
      </Alert>

      <PlanViewer
        model={model}
        system={preferredUnits}
        selectedId={selected}
        onSelect={setSelected}
      />

      <section className="grid-2">
        <div className="stack" style={{ gap: 'var(--space-2)' }}>
          <h2>Notes</h2>
          <WarningList warnings={plan.warnings} unplaced={plan.unplaced} />
        </div>
        <div className="stack" style={{ gap: 'var(--space-2)' }}>
          <h2>About MoveStack</h2>
          <p className="muted small">
            A planning aid for loading vans and storage units. Items are modelled as boxes and the
            plan is a heuristic suggestion, not a certified load.{' '}
            <Link to="/">Plan your own move</Link>.
          </p>
        </div>
      </section>
    </div>
  );
}
