import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { clearCsrfToken, refreshCsrfToken } from './client';
import { request, route } from './http';
import type { Session } from './types';

export function useSession() {
  return useQuery({
    queryKey: ['session'],
    queryFn: () => request<Session>(route('/api/session')),
    staleTime: 60_000,
  });
}

interface Credentials {
  email: string;
  password: string;
}

/** Any change of identity invalidates the antiforgery token (it is bound to the principal). */
async function identityChanged(queryClient: ReturnType<typeof useQueryClient>) {
  clearCsrfToken();
  await refreshCsrfToken();
  await queryClient.invalidateQueries();
}

export function useStartGuest() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () =>
      request<{ expiresAt: string }>(route('/api/session/guest'), { method: 'POST' }),
    onSuccess: () => identityChanged(queryClient),
  });
}

export function useLogin() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body: Credentials) =>
      request<void>(route('/api/account/login'), { method: 'POST', body }),
    onSuccess: () => identityChanged(queryClient),
  });
}

export function useRegister() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body: Credentials) =>
      request<void>(route('/api/account/register'), { method: 'POST', body }),
    onSuccess: () => identityChanged(queryClient),
  });
}

export function useLogout() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => request<void>(route('/api/account/logout'), { method: 'POST' }),
    onSuccess: () => identityChanged(queryClient),
  });
}

export function useChangePassword() {
  return useMutation({
    mutationFn: (body: { currentPassword: string; newPassword: string }) =>
      request<void>(route('/api/account/password'), { method: 'POST', body }),
  });
}

export function useClaimGuestProjects() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () =>
      request<{ claimed: number }>(route('/api/account/claim-guest-projects'), { method: 'POST' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['projects'] }),
  });
}

export function useDeleteAccount() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => request<void>(route('/api/account'), { method: 'DELETE' }),
    onSuccess: () => identityChanged(queryClient),
  });
}
