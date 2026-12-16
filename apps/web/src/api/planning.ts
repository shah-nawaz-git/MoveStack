import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { request, route } from './http';
import { projectKeys } from './projects';
import type {
  CreatedShareLink,
  LoadingProgress,
  OptimizationJob,
  Placement,
  Plan,
  PlanValidation,
  ProjectDetail,
  SharedPlan,
  ShareLink,
} from './types';

export const planningKeys = {
  job: (id: string) => ['job', id] as const,
  jobs: (projectId: string) => ['jobs', projectId] as const,
  plan: (id: string) => ['plan', id] as const,
  progress: (planId: string) => ['progress', planId] as const,
  shares: (projectId: string) => ['shares', projectId] as const,
  shared: (token: string) => ['shared', token] as const,
};

const terminal = new Set(['succeeded', 'failed', 'cancelled']);
export const isTerminal = (status: string | undefined) => Boolean(status && terminal.has(status));

/** Polls while the job is active; SignalR (see `useJobProgress`) only shortens the wait. */
export function useJob(id: string | undefined, pollingIntervalMs = 1500) {
  return useQuery({
    queryKey: planningKeys.job(id ?? ''),
    queryFn: () => request<OptimizationJob>(route('/api/optimizations/{id}', { id: id! })),
    enabled: Boolean(id),
    refetchInterval: (query) => (isTerminal(query.state.data?.status) ? false : pollingIntervalMs),
  });
}

export function useJobs(projectId: string | undefined) {
  return useQuery({
    queryKey: planningKeys.jobs(projectId ?? ''),
    queryFn: () =>
      request<{ items: OptimizationJob[] }>(
        route('/api/projects/{id}/optimizations', { id: projectId! }),
      ),
    enabled: Boolean(projectId),
    select: (data) => data.items,
  });
}

export function useStartOptimization() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      projectId,
      seed,
      force,
    }: {
      projectId: string;
      seed?: number;
      force?: boolean;
    }) =>
      request<OptimizationJob>(route('/api/projects/{id}/optimizations', { id: projectId }), {
        method: 'POST',
        body: { seed: seed ?? null, force: force ?? false },
      }),
    onSuccess: (job) => {
      queryClient.setQueryData(planningKeys.job(job.id), job);
      void queryClient.invalidateQueries({ queryKey: planningKeys.jobs(job.projectId) });
      void queryClient.invalidateQueries({ queryKey: projectKeys.detail(job.projectId) });
    },
  });
}

export function useCancelOptimization() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) =>
      request<OptimizationJob>(route('/api/optimizations/{id}/cancel', { id }), {
        method: 'POST',
      }),
    onSuccess: (job) => queryClient.setQueryData(planningKeys.job(job.id), job),
  });
}

export function usePlan(id: string | undefined) {
  return useQuery({
    queryKey: planningKeys.plan(id ?? ''),
    queryFn: () => request<Plan>(route('/api/plans/{id}', { id: id! })),
    enabled: Boolean(id),
  });
}

function usePlanWrite<TVariables>(mutationFn: (variables: TVariables) => Promise<Plan>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSuccess: (plan) => {
      queryClient.setQueryData(planningKeys.plan(plan.id), plan);
      if (plan.jobId)
        void queryClient.invalidateQueries({ queryKey: planningKeys.job(plan.jobId) });
    },
  });
}

export function useSavePlacements() {
  return usePlanWrite(
    ({
      planId,
      expectedVersion,
      placements,
    }: {
      planId: string;
      expectedVersion: number;
      placements: Placement[];
    }) =>
      request<Plan>(route('/api/plans/{id}/placements', { id: planId }), {
        method: 'PUT',
        body: { expectedVersion, placements },
      }),
  );
}

export function useResetPlan() {
  return usePlanWrite(({ planId, expectedVersion }: { planId: string; expectedVersion: number }) =>
    request<Plan>(route('/api/plans/{id}/reset', { id: planId }), {
      method: 'POST',
      body: { expectedVersion },
    }),
  );
}

export function validatePlacements(planId: string, placements: Placement[], signal?: AbortSignal) {
  const options: Parameters<typeof request>[1] = { method: 'POST', body: { placements } };
  if (signal) options.signal = signal;
  return request<PlanValidation>(route('/api/plans/{id}/validate', { id: planId }), options);
}

export function useSelectPlan() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      projectId,
      expectedVersion,
      planId,
    }: {
      projectId: string;
      expectedVersion: number;
      planId: string;
    }) =>
      request<ProjectDetail>(route('/api/projects/{id}/selected-plan', { id: projectId }), {
        method: 'PUT',
        body: { expectedVersion, planId },
      }),
    onSuccess: (detail) => queryClient.setQueryData(projectKeys.detail(detail.id), detail),
  });
}

export function useLoadingProgress(planId: string | undefined) {
  return useQuery({
    queryKey: planningKeys.progress(planId ?? ''),
    queryFn: () => request<LoadingProgress>(route('/api/plans/{id}/progress', { id: planId! })),
    enabled: Boolean(planId),
  });
}

export function useSaveLoadingProgress() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ planId, loadedInstanceIds }: { planId: string; loadedInstanceIds: string[] }) =>
      request<LoadingProgress>(route('/api/plans/{id}/progress', { id: planId }), {
        method: 'PUT',
        body: { loadedInstanceIds },
      }),
    onSuccess: (progress) =>
      queryClient.setQueryData(planningKeys.progress(progress.planId), progress),
  });
}

export function useShares(projectId: string | undefined) {
  return useQuery({
    queryKey: planningKeys.shares(projectId ?? ''),
    queryFn: () =>
      request<{ items: ShareLink[] }>(route('/api/projects/{id}/shares', { id: projectId! })),
    enabled: Boolean(projectId),
    select: (data) => data.items,
  });
}

export function useCreateShare() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      projectId,
      planId,
      expiresInDays,
    }: {
      projectId: string;
      planId?: string;
      expiresInDays: number;
    }) =>
      request<CreatedShareLink>(route('/api/projects/{id}/shares', { id: projectId }), {
        method: 'POST',
        body: { planId: planId ?? null, expiresInDays },
      }),
    onSuccess: (_, variables) =>
      void queryClient.invalidateQueries({ queryKey: planningKeys.shares(variables.projectId) }),
  });
}

export function useRevokeShare() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ projectId, shareId }: { projectId: string; shareId: string }) =>
      request<void>(route('/api/projects/{id}/shares/{shareId}', { id: projectId, shareId }), {
        method: 'DELETE',
      }),
    onSuccess: (_, variables) =>
      void queryClient.invalidateQueries({ queryKey: planningKeys.shares(variables.projectId) }),
  });
}

export function useSharedPlan(token: string | undefined) {
  return useQuery({
    queryKey: planningKeys.shared(token ?? ''),
    queryFn: () => request<SharedPlan>(route('/api/share/{token}', { token: token! })),
    enabled: Boolean(token),
    retry: false,
  });
}

export function exportUrl(projectId: string) {
  return route('/api/projects/{id}/export', { id: projectId });
}
