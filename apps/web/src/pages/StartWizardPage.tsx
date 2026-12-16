import { useEffect, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { ArrowLeft, ArrowRight, Sparkles } from 'lucide-react';
import { describeError } from '../api/http';
import { useStartOptimization } from '../api/planning';
import {
  useCreateProject,
  useExpansion,
  usePresets,
  useProject,
  useUpdateCargoSpace,
} from '../api/projects';
import type { UnitSystem } from '../api/types';
import { usePreferences } from '../app/preferences';
import { Alert, Button, Card, RadioCards, Skeleton, useToast } from '../components/ui';
import { ItemEditor } from '../features/items/ItemEditor';
import {
  emptySpaceDraft,
  SpaceForm,
  toCargoSpaceInput,
  validateSpaceDraft,
  type SpaceDraft,
} from '../features/space/SpaceForm';
import { formatMass, formatPercent, formatVolume } from '../units';
import styles from './StartWizardPage.module.css';

const steps = [
  { id: 1, title: 'Your space', blurb: 'Pick a van, storage unit or room — or measure your own.' },
  {
    id: 2,
    title: 'Add items',
    blurb: 'Boxes, furniture, appliances. Presets are editable examples.',
  },
  {
    id: 3,
    title: 'Handling rules',
    blurb: 'Upright, fragile, stackable, and what you need first.',
  },
  { id: 4, title: 'Generate', blurb: 'We try several packing strategies and rank the results.' },
] as const;

function StepIndicator({ current }: { current: number }) {
  return (
    <ol className={styles.steps} aria-label="Progress">
      {steps.map((step) => (
        <li
          key={step.id}
          className={styles.step}
          aria-current={step.id === current ? 'step' : undefined}
          data-done={step.id < current || undefined}
        >
          <span className={styles.stepNumber} aria-hidden="true">
            {step.id}
          </span>
          <span className={styles.stepTitle}>{step.title}</span>
        </li>
      ))}
    </ol>
  );
}

export default function StartWizardPage() {
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const toast = useToast();
  const step = Math.min(4, Math.max(1, Number(params.get('step') ?? 1) || 1));
  const projectId = params.get('project') ?? undefined;
  const project = useProject(projectId);
  const presets = usePresets();
  const createProject = useCreateProject();
  const updateCargo = useUpdateCargoSpace();
  const startOptimization = useStartOptimization();
  const expansion = useExpansion(step === 4 ? projectId : undefined);
  const preferredUnits = usePreferences((state) => state.units);
  const [system, setSystem] = useState<UnitSystem>(preferredUnits);
  const [space, setSpace] = useState<SpaceDraft>(emptySpaceDraft);
  const [showErrors, setShowErrors] = useState(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const hydrated = useRef(false);

  // Resume from the URL: pull the saved space into the draft once the project loads.
  useEffect(() => {
    if (project.data && !hydrated.current) {
      hydrated.current = true;
      const cargo = project.data.cargoSpace;
      setSystem(project.data.preferredUnits);
      setSpace({
        presetId: cargo.presetId ?? 'custom',
        name: cargo.name,
        widthMm: cargo.widthMm,
        heightMm: cargo.heightMm,
        depthMm: cargo.depthMm,
        doorWidthMm: cargo.doorWidthMm,
        doorHeightMm: cargo.doorHeightMm,
        maxPayloadG: cargo.maxPayloadG ?? null,
      });
    }
  }, [project.data]);

  useEffect(() => {
    headingRef.current?.focus();
  }, [step]);

  const go = (nextStep: number, id = projectId) => {
    const next = new URLSearchParams();
    next.set('step', String(nextStep));
    if (id) next.set('project', id);
    setParams(next);
  };

  const errors = validateSpaceDraft(space);

  const submitSpace = async () => {
    setShowErrors(true);
    if (Object.keys(errors).length > 0) return;
    try {
      if (project.data) {
        await updateCargo.mutateAsync({
          id: project.data.id,
          expectedVersion: project.data.version,
          ...toCargoSpaceInput(space),
        });
        go(2);
      } else {
        const created = await createProject.mutateAsync({
          name: `${space.name.trim()} move`,
          note: null,
          preferredUnits: system,
          cargoSpace: toCargoSpaceInput(space),
        });
        go(2, created.id);
      }
    } catch (error) {
      toast(describeError(error), 'error');
    }
  };

  const generate = async () => {
    if (!projectId) return;
    try {
      const job = await startOptimization.mutateAsync({ projectId });
      void navigate(`/projects/${projectId}?tab=plans&job=${job.id}`);
    } catch (error) {
      toast(describeError(error), 'error');
    }
  };

  const current = steps[step - 1] ?? steps[0];
  const canContinue = step === 1 || Boolean(project.data && project.data.itemTypes.length > 0);

  return (
    <div className="page">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">Step {step} of 4</p>
          <h1 ref={headingRef} tabIndex={-1} className={styles.heading}>
            {current.title}
          </h1>
          <p className="lede">{current.blurb}</p>
        </div>
        <StepIndicator current={step} />
      </div>

      {step === 1 ? (
        <div className="stack" style={{ gap: 'var(--space-6)' }}>
          <Card>
            <h3>Units</h3>
            <RadioCards
              ariaLabel="Unit system"
              value={system}
              onValueChange={(value) => setSystem(value as UnitSystem)}
              items={[
                { value: 'metric', label: 'Metric', description: 'cm, m, kg' },
                { value: 'imperial', label: 'Imperial', description: 'in, ft+in, lb' },
              ]}
            />
            <p className="muted small">
              Only the display changes — measurements are always stored exactly.
            </p>
          </Card>
          {presets.data ? (
            <SpaceForm
              presets={presets.data.cargoSpaces}
              disclaimer={presets.data.disclaimer}
              draft={space}
              onChange={setSpace}
              errors={errors}
              system={system}
              showErrors={showErrors}
            />
          ) : presets.isError ? (
            <Alert tone="danger">
              Presets are unavailable right now. {describeError(presets.error)}
            </Alert>
          ) : (
            <Skeleton height={240} />
          )}
        </div>
      ) : null}

      {(step === 2 || step === 3) &&
        (project.data ? (
          <div className="stack" style={{ gap: 'var(--space-4)' }}>
            {step === 3 ? (
              <Alert tone="neutral" title="Review handling rules">
                Use the pencil on each item to mark it upright-only, fragile, non-stackable, set a
                load limit, or say when you need it. “Need first” items are placed by the door;
                “Need last” items go deep inside.
              </Alert>
            ) : null}
            <ItemEditor project={project.data} system={system} showRules={step === 3} />
          </div>
        ) : project.isError ? (
          <Alert tone="danger">
            This project could not be loaded. {describeError(project.error)}
          </Alert>
        ) : (
          <Skeleton height={320} />
        ))}

      {step === 4 && project.data ? (
        <div className="grid-2">
          <Card>
            <h3>What we will pack</h3>
            <dl className={styles.summary}>
              <dt>Space</dt>
              <dd>{project.data.cargoSpace.name}</dd>
              <dt>Items</dt>
              <dd>
                {project.data.itemTypes.length} kinds · {expansion.data?.totalInstances ?? '…'}{' '}
                pieces
              </dd>
              <dt>Volume</dt>
              <dd>
                {expansion.data
                  ? `${formatVolume(expansion.data.totalVolumeMm3, system)} (${formatPercent(expansion.data.volumeRatio)} of the space)`
                  : '…'}
              </dd>
              <dt>Weight</dt>
              <dd>
                {expansion.data ? formatMass(expansion.data.totalWeightG, system) : '…'}
                {expansion.data?.payloadRatio != null
                  ? ` (${formatPercent(expansion.data.payloadRatio)} of payload)`
                  : ''}
              </dd>
            </dl>
            {expansion.data && expansion.data.oversized.length > 0 ? (
              <Alert tone="warning">
                {expansion.data.oversized.length} item
                {expansion.data.oversized.length === 1 ? '' : 's'} cannot fit at all and will be
                reported as unplaced.
              </Alert>
            ) : null}
          </Card>
          <Card>
            <h3>How planning works</h3>
            <p className="muted small">
              MoveStack tries twelve deterministic packing strategies (different orderings and
              placement rules), checks every placement against the walls, the door, stacking rules
              and the payload, then ranks the layouts by how many items fit, balance, stability and
              whether “Need first” items stay reachable. It is a practical heuristic, not a
              guarantee of the best possible load.
            </p>
            <div className="row">
              <Button
                size="large"
                icon={<Sparkles size={18} aria-hidden="true" />}
                onClick={() => void generate()}
                loading={startOptimization.isPending}
                disabled={project.data.itemTypes.length === 0}
              >
                Generate plans
              </Button>
            </div>
          </Card>
        </div>
      ) : null}

      <div className={styles.footer}>
        {step > 1 ? (
          <Button
            variant="ghost"
            icon={<ArrowLeft size={16} aria-hidden="true" />}
            onClick={() => go(step - 1)}
          >
            Back
          </Button>
        ) : (
          <span />
        )}
        {step < 4 ? (
          <Button
            onClick={() => (step === 1 ? void submitSpace() : go(step + 1))}
            disabled={!canContinue}
            loading={createProject.isPending || updateCargo.isPending}
            icon={<ArrowRight size={16} aria-hidden="true" />}
          >
            {step === 1
              ? project.data
                ? 'Save and continue'
                : 'Create project and continue'
              : 'Continue'}
          </Button>
        ) : null}
      </div>
    </div>
  );
}
