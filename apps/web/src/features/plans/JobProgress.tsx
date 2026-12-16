import { Ban, RefreshCw } from 'lucide-react';
import type { OptimizationJob } from '../../api/types';
import type { LiveState } from '../../api/signalr';
import { Alert, Badge, Button, Meter } from '../../components/ui';

const stageLabels: Record<string, string> = {
  queued: 'Waiting for the planner',
  validating: 'Checking your items and space',
  trying_layouts: 'Trying packing strategies',
  scoring: 'Scoring and ranking layouts',
  saving: 'Saving plans',
  completed: 'Done',
};

const errorLabels: Record<string, string> = {
  invalid_input: 'The project could not be planned as entered.',
  no_feasible_layout: 'None of the items could be placed in this space.',
  cancelled: 'Planning was cancelled.',
  time_budget_exceeded: 'Planning ran out of time before finishing a single layout.',
  interrupted: 'The server restarted while planning; please try again.',
  internal_error: 'Something went wrong on the server while planning.',
};

export function JobProgress({
  job,
  live,
  onCancel,
  onRetry,
  cancelling,
}: {
  job: OptimizationJob;
  live: LiveState;
  onCancel: () => void;
  onRetry: () => void;
  cancelling?: boolean;
}) {
  const active = job.status === 'queued' || job.status === 'running';
  if (active) {
    return (
      <section
        className="stack"
        aria-live="polite"
        aria-busy="true"
        style={{ gap: 'var(--space-3)' }}
      >
        <div className="row-between">
          <h3>Generating plans</h3>
          <Badge tone={live === 'live' ? 'success' : 'neutral'}>
            {live === 'live'
              ? 'Live updates'
              : live === 'reconnecting'
                ? 'Reconnecting…'
                : 'Checking progress'}
          </Badge>
        </div>
        <Meter
          label={stageLabels[job.stage] ?? job.stage}
          value={job.progressPercent / 100}
          detail={`${job.progressPercent}%`}
        />
        <p className="muted small">
          Twelve deterministic strategies are tried within a 10-second budget. This page keeps its
          place if you refresh.
        </p>
        <div className="row">
          <Button
            variant="secondary"
            icon={<Ban size={16} aria-hidden="true" />}
            onClick={onCancel}
            loading={cancelling}
            disabled={job.cancellationRequested}
          >
            {job.cancellationRequested ? 'Cancelling…' : 'Cancel'}
          </Button>
        </div>
      </section>
    );
  }
  if (job.status === 'succeeded') return null;
  return (
    <Alert
      tone={job.status === 'cancelled' ? 'neutral' : 'danger'}
      title={errorLabels[job.errorCode ?? ''] ?? 'Planning did not finish.'}
      role="alert"
    >
      <div className="stack" style={{ gap: 'var(--space-2)' }}>
        {job.errorDetail ? <span>{job.errorDetail}</span> : null}
        {job.errorCode === 'no_feasible_layout' && job.candidates[0] ? (
          <ul style={{ margin: 0, paddingLeft: '1.2em' }}>
            {job.candidates[0].unplaced.slice(0, 6).map((item) => (
              <li key={item.instanceId}>{item.message}</li>
            ))}
          </ul>
        ) : null}
        <div className="row">
          <Button size="small" icon={<RefreshCw size={14} aria-hidden="true" />} onClick={onRetry}>
            Try again
          </Button>
        </div>
      </div>
    </Alert>
  );
}
