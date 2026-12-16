import { useEffect, useState } from 'react';
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { isTerminal, planningKeys } from './planning';
import { projectKeys } from './projects';
import type { JobStatus, OptimizationJob } from './types';

interface ProgressMessage {
  jobId: string;
  projectId: string;
  status: JobStatus;
  stage: string;
  progressPercent: number;
}

interface CompletedMessage {
  jobId: string;
  projectId: string;
  status: JobStatus;
  errorCode?: string | null;
}

export type LiveState = 'idle' | 'connecting' | 'live' | 'reconnecting' | 'polling';

/**
 * Subscribes to live progress for a job. The REST job query stays authoritative: every hub message
 * only patches the cached job and triggers a refetch on completion, and if the hub cannot connect
 * the UI keeps polling (`LiveState === 'polling'`).
 */
export function useJobProgress(jobId: string | undefined, active: boolean): LiveState {
  const queryClient = useQueryClient();
  // 'connecting' until the first hub callback reports otherwise; the effect below only ever sets
  // state from SignalR callbacks (external system), never synchronously.
  const [state, setState] = useState<LiveState>('connecting');

  useEffect(() => {
    if (!jobId || !active) return;

    let disposed = false;
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/optimization')
      .withAutomaticReconnect([0, 1000, 3000, 5000])
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on('progress', (message: ProgressMessage) => {
      if (message.jobId !== jobId) return;
      queryClient.setQueryData<OptimizationJob>(planningKeys.job(jobId), (job) =>
        job
          ? {
              ...job,
              status: message.status,
              stage: message.stage,
              progressPercent: message.progressPercent,
            }
          : job,
      );
    });
    connection.on('completed', (message: CompletedMessage) => {
      if (message.jobId !== jobId) return;
      void queryClient.invalidateQueries({ queryKey: planningKeys.job(jobId) });
      void queryClient.invalidateQueries({ queryKey: projectKeys.detail(message.projectId) });
      void queryClient.invalidateQueries({ queryKey: planningKeys.jobs(message.projectId) });
      if (isTerminal(message.status)) setState('idle');
    });
    connection.onreconnecting(() => setState('reconnecting'));
    connection.onreconnected(() => {
      setState('live');
      void connection.invoke('JoinJob', jobId);
      void queryClient.invalidateQueries({ queryKey: planningKeys.job(jobId) });
    });
    connection.onclose(() => {
      if (!disposed) setState('polling');
    });

    connection
      .start()
      .then(() => connection.invoke<boolean>('JoinJob', jobId))
      .then((joined) => {
        if (!disposed) setState(joined ? 'live' : 'polling');
      })
      .catch(() => {
        if (!disposed) setState('polling');
      });

    return () => {
      disposed = true;
      if (connection.state !== HubConnectionState.Disconnected) {
        void connection.stop();
      }
    };
  }, [jobId, active, queryClient]);

  return jobId && active ? state : 'idle';
}
