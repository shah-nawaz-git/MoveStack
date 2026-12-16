import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { request, route } from './http';
import type {
  CargoSpaceInput,
  CreateProjectRequest,
  ExpansionPreview,
  ItemInput,
  Paged,
  PresetCatalog,
  ProjectDetail,
  ProjectSummary,
  UnitSystem,
} from './types';

export const projectKeys = {
  list: (page: number) => ['projects', page] as const,
  detail: (id: string) => ['project', id] as const,
  expansion: (id: string) => ['expansion', id] as const,
};

export function useProjects(page = 1) {
  return useQuery({
    queryKey: projectKeys.list(page),
    queryFn: () =>
      request<Paged<ProjectSummary>>(route('/api/projects'), { query: { page, pageSize: 12 } }),
  });
}

export function useProject(id: string | undefined) {
  return useQuery({
    queryKey: projectKeys.detail(id ?? ''),
    queryFn: () => request<ProjectDetail>(route('/api/projects/{id}', { id: id! })),
    enabled: Boolean(id),
  });
}

export function useExpansion(id: string | undefined) {
  return useQuery({
    queryKey: projectKeys.expansion(id ?? ''),
    queryFn: () => request<ExpansionPreview>(route('/api/projects/{id}/expansion', { id: id! })),
    enabled: Boolean(id),
  });
}

export function usePresets() {
  return useQuery({
    queryKey: ['presets'],
    queryFn: () => request<PresetCatalog>(route('/api/presets')),
    staleTime: 60 * 60 * 1000,
  });
}

/** Writes the returned detail into the cache so the UI never shows a stale version number. */
function useProjectWrite<TVariables>(
  mutationFn: (variables: TVariables) => Promise<ProjectDetail>,
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSuccess: (detail) => {
      queryClient.setQueryData(projectKeys.detail(detail.id), detail);
      void queryClient.invalidateQueries({ queryKey: projectKeys.expansion(detail.id) });
      void queryClient.invalidateQueries({ queryKey: ['projects'] });
    },
  });
}

export function useCreateProject() {
  return useProjectWrite((body: CreateProjectRequest) =>
    request<ProjectDetail>(route('/api/projects'), { method: 'POST', body }),
  );
}

export interface UpdateProjectVariables {
  id: string;
  expectedVersion: number;
  name?: string;
  note?: string | null;
  preferredUnits?: UnitSystem;
}

export function useUpdateProject() {
  return useProjectWrite(({ id, ...body }: UpdateProjectVariables) =>
    request<ProjectDetail>(route('/api/projects/{id}', { id }), { method: 'PATCH', body }),
  );
}

export function useUpdateCargoSpace() {
  return useProjectWrite(
    ({ id, ...body }: { id: string; expectedVersion: number } & CargoSpaceInput) =>
      request<ProjectDetail>(route('/api/projects/{id}/cargo-space', { id }), {
        method: 'PUT',
        body,
      }),
  );
}

export function useDeleteProject() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) =>
      request<void>(route('/api/projects/{id}', { id }), { method: 'DELETE' }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['projects'] }),
  });
}

export function useDuplicateProject() {
  return useProjectWrite((id: string) =>
    request<ProjectDetail>(route('/api/projects/{id}/duplicate', { id }), { method: 'POST' }),
  );
}

export function useAddItem() {
  return useProjectWrite(({ id, ...body }: { id: string; expectedVersion: number } & ItemInput) =>
    request<ProjectDetail>(route('/api/projects/{id}/items', { id }), {
      method: 'POST',
      body,
    }),
  );
}

export function useAddItemsBulk() {
  return useProjectWrite(
    ({ id, ...body }: { id: string; expectedVersion: number; items: ItemInput[] }) =>
      request<ProjectDetail>(route('/api/projects/{id}/items/bulk', { id }), {
        method: 'POST',
        body,
      }),
  );
}

export function useUpdateItem() {
  return useProjectWrite(
    ({
      id,
      itemId,
      ...body
    }: { id: string; itemId: string; expectedVersion: number } & ItemInput) =>
      request<ProjectDetail>(route('/api/projects/{id}/items/{itemId}', { id, itemId }), {
        method: 'PUT',
        body,
      }),
  );
}

export function useDeleteItem() {
  return useProjectWrite(
    ({ id, itemId, expectedVersion }: { id: string; itemId: string; expectedVersion: number }) =>
      request<ProjectDetail>(route('/api/projects/{id}/items/{itemId}', { id, itemId }), {
        method: 'DELETE',
        query: { expectedVersion },
      }),
  );
}

export function useImportProject() {
  return useProjectWrite(({ document, name }: { document: unknown; name?: string }) =>
    request<ProjectDetail>(route('/api/projects/import'), {
      method: 'POST',
      body: { document, name },
    }),
  );
}

export function useLoadDemo() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () =>
      request<{ project: ProjectDetail; job: { id: string } }>(route('/api/projects/demo'), {
        method: 'POST',
      }),
    onSuccess: ({ project }) => {
      queryClient.setQueryData(projectKeys.detail(project.id), project);
      void queryClient.invalidateQueries({ queryKey: ['projects'] });
      void queryClient.invalidateQueries({ queryKey: ['session'] });
    },
  });
}
