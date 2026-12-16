import { useEffect, useMemo, useRef, useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router';
import { Check, ClipboardList, Download, Pencil, Printer, Sparkles, X } from 'lucide-react';
import { describeError, isApiError } from '../api/http';
import {
  exportUrl,
  planningKeys,
  useCancelOptimization,
  useJob,
  useJobs,
  usePlan,
  useSelectPlan,
  useStartOptimization,
} from '../api/planning';
import { useQueryClient } from '@tanstack/react-query';
import { projectKeys, useProject, useUpdateProject } from '../api/projects';
import { useJobProgress } from '../api/signalr';
import type { PlanSummary, ProjectDetail, UnitSystem } from '../api/types';
import { CandidateCard } from '../components/plan/PlanDetails';
import { PlanThumbnail } from '../components/plan/PlanThumbnail';
import { buildViewModel } from '../components/plan/planView';
import {
  Alert,
  Badge,
  Button,
  EmptyState,
  IconButton,
  Input,
  LinkButton,
  Skeleton,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
  useToast,
} from '../components/ui';
import { ItemEditor } from '../features/items/ItemEditor';
import { JobProgress } from '../features/plans/JobProgress';
import { PlanEditor } from '../features/plans/PlanEditor';
import { SharePanel } from '../features/plans/SharePanel';
import { formatDate } from '../lib/format';
import styles from './ProjectWorkspacePage.module.css';

function ProjectTitle({ project }: { project: ProjectDetail }) {
  const update = useUpdateProject();
  const toast = useToast();
  const [editing, setEditing] = useState(false);
  const [name, setName] = useState(project.name);
  const [lastName, setLastName] = useState(project.name);
  const inputRef = useRef<HTMLInputElement>(null);
  if (lastName !== project.name) {
    setLastName(project.name);
    setName(project.name);
  }
  useEffect(() => {
    if (editing) inputRef.current?.focus();
  }, [editing]);
  const commit = () => {
    const trimmed = name.trim();
    setEditing(false);
    if (trimmed.length === 0 || trimmed === project.name) {
      setName(project.name);
      return;
    }
    update.mutate(
      { id: project.id, expectedVersion: project.version, name: trimmed },
      { onError: (error) => toast(describeError(error), 'error') },
    );
  };
  if (editing) {
    return (
      <form
        className="row"
        onSubmit={(event) => {
          event.preventDefault();
          commit();
        }}
      >
        <Input
          ref={inputRef}
          aria-label="Project name"
          value={name}
          onChange={(event) => setName(event.target.value)}
          maxLength={120}
          onBlur={commit}
          style={{ maxWidth: '24rem', fontSize: 'var(--font-size-xl)' }}
        />
        <IconButton label="Save name" type="submit" size="small">
          <Check size={16} aria-hidden="true" />
        </IconButton>
        <IconButton
          label="Cancel renaming"
          size="small"
          onClick={() => {
            setName(project.name);
            setEditing(false);
          }}
        >
          <X size={16} aria-hidden="true" />
        </IconButton>
      </form>
    );
  }
  return (
    <div className="row">
      <h1 className={styles.title}>{project.name}</h1>
      <IconButton label="Rename project" size="small" onClick={() => setEditing(true)}>
        <Pencil size={16} aria-hidden="true" />
      </IconButton>
    </div>
  );
}

function UnitToggle({ project }: { project: ProjectDetail }) {
  const update = useUpdateProject();
  const toast = useToast();
  const set = (units: UnitSystem) => {
    if (units === project.preferredUnits) return;
    update.mutate(
      { id: project.id, expectedVersion: project.version, preferredUnits: units },
      { onError: (error) => toast(describeError(error), 'error') },
    );
  };
  return (
    <div className={styles.unitToggle} role="group" aria-label="Display units">
      <button
        type="button"
        aria-pressed={project.preferredUnits === 'metric'}
        onClick={() => set('metric')}
      >
        Metric
      </button>
      <button
        type="button"
        aria-pressed={project.preferredUnits === 'imperial'}
        onClick={() => set('imperial')}
      >
        Imperial
      </button>
    </div>
  );
}

function PlansTab({
  project,
  jobIdFromUrl,
  onOpenPlan,
}: {
  project: ProjectDetail;
  jobIdFromUrl: string | null;
  onOpenPlan: (planId: string) => void;
}) {
  const start = useStartOptimization();
  const cancel = useCancelOptimization();
  const select = useSelectPlan();
  const toast = useToast();
  const jobs = useJobs(project.id);
  const activeJobId = jobIdFromUrl ?? project.latestJob?.id ?? undefined;
  const job = useJob(activeJobId);
  const jobActive = job.data?.status === 'queued' || job.data?.status === 'running';
  const live = useJobProgress(activeJobId, Boolean(jobActive));
  const queryClient = useQueryClient();
  const jobStatus = job.data?.status;
  // When polling (not SignalR) observes the terminal state, the project (selected plan,
  // version) and job list must be refreshed too.
  useEffect(() => {
    if (jobStatus && jobStatus !== 'queued' && jobStatus !== 'running') {
      void queryClient.invalidateQueries({ queryKey: projectKeys.detail(project.id) });
      void queryClient.invalidateQueries({ queryKey: planningKeys.jobs(project.id) });
    }
  }, [jobStatus, project.id, queryClient]);
  const system = project.preferredUnits;
  const spaceVolume =
    project.cargoSpace.widthMm * project.cargoSpace.heightMm * project.cargoSpace.depthMm;
  const candidateSource = useMemo(() => {
    if (job.data?.status === 'succeeded') return job.data;
    return jobs.data?.find((entry) => entry.status === 'succeeded') ?? null;
  }, [job.data, jobs.data]);

  const generate = (force: boolean) =>
    start.mutate(
      { projectId: project.id, force },
      {
        onSuccess: (created) => {
          if (!force && created.status === 'succeeded')
            toast('These items already have an up-to-date plan.');
        },
        onError: (error) => toast(describeError(error), 'error'),
      },
    );

  const stale = Boolean(
    candidateSource &&
    project.latestJob &&
    candidateSource.id !== project.latestJob.id &&
    !jobActive,
  );
  const itemsChanged = Boolean(
    candidateSource &&
    new Date(project.updatedAt) >
      new Date(candidateSource.completedAt ?? candidateSource.createdAt) &&
    !project.selectedPlanId,
  );

  return (
    <div className="stack" style={{ gap: 'var(--space-6)' }}>
      <div className="row-between">
        <div>
          <h2>Plans</h2>
          <p className="muted small">
            Each candidate is a complete, checked layout. Pick the one that suits how you load.
          </p>
        </div>
        {candidateSource || job.data ? (
          <div className="row">
            <Button
              icon={<Sparkles size={16} aria-hidden="true" />}
              onClick={() => generate(true)}
              loading={start.isPending}
              disabled={jobActive || project.itemTypes.length === 0}
            >
              Generate again
            </Button>
          </div>
        ) : null}
      </div>

      {project.itemTypes.length === 0 ? (
        <EmptyState title="Add items first">
          Plans are generated from the items in the Items tab.
        </EmptyState>
      ) : null}

      {job.data ? (
        <JobProgress
          job={job.data}
          live={live}
          cancelling={cancel.isPending}
          onCancel={() =>
            cancel.mutate(job.data!.id, {
              onError: (error) => toast(describeError(error), 'error'),
            })
          }
          onRetry={() => generate(true)}
        />
      ) : job.isError && isApiError(job.error) && job.error.status !== 404 ? (
        <Alert tone="danger">{describeError(job.error)}</Alert>
      ) : null}

      {candidateSource && !jobActive ? (
        <>
          {stale || itemsChanged ? (
            <Alert tone="warning">
              The items changed after these plans were generated. Generate again to refresh them;
              existing plans stay available.
            </Alert>
          ) : null}
          <div className={styles.candidateGrid}>
            {candidateSource.candidates.map((candidate) => (
              <Candidate
                key={candidate.id}
                candidate={candidate}
                project={project}
                spaceVolume={spaceVolume}
                system={system}
                selected={project.selectedPlanId === candidate.id}
                busy={select.isPending}
                onSelect={() =>
                  select.mutate(
                    {
                      projectId: project.id,
                      expectedVersion: project.version,
                      planId: candidate.id,
                    },
                    {
                      onSuccess: () =>
                        toast(`${candidate.label} is now the selected plan.`, 'success'),
                      onError: (error) => toast(describeError(error), 'error'),
                    },
                  )
                }
                onOpen={() => onOpenPlan(candidate.id)}
              />
            ))}
          </div>
          <p className="faint small">
            Seed {candidateSource.seed}, algorithm {candidateSource.algorithmVersion} · generated{' '}
            {formatDate(candidateSource.completedAt, { dateStyle: 'medium', timeStyle: 'short' })}.
            Same items, same seed → same plans.
          </p>
        </>
      ) : !job.data && !jobs.isPending && project.itemTypes.length > 0 ? (
        <EmptyState
          title="No plans yet"
          action={
            <Button onClick={() => generate(false)} loading={start.isPending}>
              Generate plans
            </Button>
          }
        >
          Generating tries twelve packing strategies and keeps up to five distinct layouts.
        </EmptyState>
      ) : null}
    </div>
  );
}

function Candidate({
  candidate,
  project,
  spaceVolume,
  system,
  selected,
  busy,
  onSelect,
  onOpen,
}: {
  candidate: PlanSummary;
  project: ProjectDetail;
  spaceVolume: number;
  system: UnitSystem;
  selected: boolean;
  busy: boolean;
  onSelect: () => void;
  onOpen: () => void;
}) {
  const plan = usePlan(candidate.id);
  const model = plan.data
    ? buildViewModel(
        plan.data.space,
        plan.data.placements,
        plan.data.placements,
        plan.data.loadingOrder,
      )
    : null;
  return (
    <CandidateCard
      candidate={candidate}
      selected={selected}
      system={system}
      hasPayload={Boolean(project.cargoSpace.maxPayloadG)}
      spaceVolumeMm3={spaceVolume}
      onSelect={onSelect}
      onOpen={onOpen}
      busy={busy}
    >
      {model ? <PlanThumbnail model={model} title={candidate.label} /> : <Skeleton height={120} />}
    </CandidateCard>
  );
}

function EditorTab({ project, planId }: { project: ProjectDetail; planId: string | null }) {
  const plan = usePlan(planId ?? undefined);
  if (!planId) {
    return (
      <EmptyState title="No plan selected">
        Generate plans and choose one to open the 3D workspace.
      </EmptyState>
    );
  }
  if (plan.isPending) return <Skeleton height={420} />;
  if (plan.isError) return <Alert tone="danger">{describeError(plan.error)}</Alert>;
  return (
    <div className="stack" style={{ gap: 'var(--space-4)' }}>
      <div className="row-between">
        <div className="row">
          <h2>{plan.data.label}</h2>
          {project.selectedPlanId === plan.data.id ? (
            <Badge tone="accent">Selected</Badge>
          ) : (
            <Badge>Not selected</Badge>
          )}
        </div>
        <div className="row">
          <LinkButton
            to={`/projects/${project.id}/load`}
            variant="secondary"
            size="small"
            icon={<ClipboardList size={14} aria-hidden="true" />}
          >
            Loading day
          </LinkButton>
          <LinkButton
            to={`/projects/${project.id}/print`}
            variant="secondary"
            size="small"
            icon={<Printer size={14} aria-hidden="true" />}
          >
            Print
          </LinkButton>
        </div>
      </div>
      <PlanEditor plan={plan.data} system={project.preferredUnits} editable />
    </div>
  );
}

export default function ProjectWorkspacePage() {
  const { id } = useParams<{ id: string }>();
  const [params, setParams] = useSearchParams();
  const project = useProject(id);
  const tab = params.get('tab') ?? 'items';
  const planParam = params.get('plan');

  const setTab = (next: string, plan?: string) => {
    const search = new URLSearchParams(params);
    search.set('tab', next);
    search.delete('job');
    if (plan) search.set('plan', plan);
    setParams(search, { replace: true });
  };

  if (project.isPending) {
    return (
      <div className="page stack" aria-busy="true">
        <Skeleton height={40} width="40%" />
        <Skeleton height={320} />
      </div>
    );
  }
  if (project.isError) {
    const status = isApiError(project.error) ? project.error.status : 0;
    return (
      <div className="page-narrow stack">
        <h1>
          {status === 404
            ? 'Project not found'
            : status === 401
              ? 'Sign in to open this project'
              : 'Project unavailable'}
        </h1>
        <p className="lede">
          {status === 404
            ? 'It may have been deleted, or it belongs to a different browser session or account.'
            : status === 401
              ? 'Your guest session has ended or you are signed out. Guest projects are kept for 30 days after the last visit.'
              : describeError(project.error)}
        </p>
        <div className="row">
          <LinkButton to="/projects">My projects</LinkButton>
          <Link to="/account">Account</Link>
        </div>
      </div>
    );
  }

  const data = project.data;
  const editorPlanId = planParam ?? data.selectedPlanId ?? null;

  return (
    <div className="page">
      <div className={styles.header}>
        <div className="stack" style={{ gap: 'var(--space-2)' }}>
          <p className="eyebrow">
            <Link to="/projects">Projects</Link> / {data.cargoSpace.name}
          </p>
          <ProjectTitle project={data} />
          {data.guestExpiresAt ? (
            <p className="muted small">
              Saved as guest — kept until {formatDate(data.guestExpiresAt)}. Sign in to keep it
              longer.
            </p>
          ) : null}
        </div>
        <div className="row">
          <UnitToggle project={data} />
          <a
            className={styles.iconLink}
            href={exportUrl(data.id)}
            download
            aria-label="Download JSON backup"
            title="Download JSON backup"
          >
            <Download size={16} aria-hidden="true" />
          </a>
        </div>
      </div>

      <Tabs value={tab} onValueChange={(value) => setTab(value)}>
        <TabsList ariaLabel="Workspace sections">
          <TabsTrigger value="items">
            Items ({data.itemTypes.reduce((sum, item) => sum + item.quantity, 0)})
          </TabsTrigger>
          <TabsTrigger value="plans">Plans</TabsTrigger>
          <TabsTrigger value="editor" disabled={!editorPlanId}>
            3D workspace
          </TabsTrigger>
          <TabsTrigger value="share" disabled={!data.selectedPlanId}>
            Share
          </TabsTrigger>
        </TabsList>
        <div className={styles.tabBody}>
          <TabsContent value="items">
            <ItemEditor project={data} system={data.preferredUnits} />
          </TabsContent>
          <TabsContent value="plans">
            <PlansTab
              project={data}
              jobIdFromUrl={params.get('job')}
              onOpenPlan={(planId) => setTab('editor', planId)}
            />
          </TabsContent>
          <TabsContent value="editor">
            {tab === 'editor' ? <EditorTab project={data} planId={editorPlanId} /> : null}
          </TabsContent>
          <TabsContent value="share">
            <div className="grid-2">
              <SharePanel projectId={data.id} planId={data.selectedPlanId ?? null} />
              <section className="stack" style={{ gap: 'var(--space-3)' }}>
                <h3>Export</h3>
                <p className="muted small">
                  Download a JSON backup you can import later, or print the loading plan and save it
                  as a PDF from your browser.
                </p>
                <div className="row">
                  <LinkButton
                    to={`/projects/${data.id}/print`}
                    variant="secondary"
                    icon={<Printer size={16} aria-hidden="true" />}
                  >
                    Print / PDF
                  </LinkButton>
                  <a className={`${styles.buttonLink}`} href={exportUrl(data.id)} download>
                    <Download size={16} aria-hidden="true" /> JSON backup
                  </a>
                </div>
              </section>
            </div>
          </TabsContent>
        </div>
      </Tabs>
    </div>
  );
}
