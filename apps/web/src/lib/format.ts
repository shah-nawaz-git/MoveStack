import type { UnloadPriority } from '../api/types';

export function formatDate(
  value: string | null | undefined,
  options: Intl.DateTimeFormatOptions = { dateStyle: 'medium' },
): string {
  if (!value) return '';
  return new Intl.DateTimeFormat(undefined, options).format(new Date(value));
}

export function formatRelativeDays(value: string | null | undefined): string {
  if (!value) return '';
  const days = Math.ceil((new Date(value).getTime() - Date.now()) / 86_400_000);
  if (days <= 0) return 'today';
  if (days === 1) return 'in 1 day';
  return `in ${days} days`;
}

export const priorityLabels: Record<UnloadPriority, string> = {
  needFirst: 'Need first',
  normal: 'Normal',
  needLast: 'Need last',
};

export const priorityHelp: Record<UnloadPriority, string> = {
  needFirst: 'Unloaded first, so it is placed nearest the door and loaded last.',
  normal: 'No preference about where it ends up.',
  needLast: 'Unloaded last, so it goes deep inside and is loaded first.',
};

export const unplacedReasonLabels: Record<string, string> = {
  exceedsInterior: 'Too big for the space',
  exceedsDoor: 'Does not fit through the door',
  payloadExceeded: 'Over the payload limit',
  noFreeRegion: 'No free room left',
  noValidSupport: 'Nothing solid to rest on',
  supportedLoadExceeded: 'Would overload what is below',
};

export const warningLabels: Record<string, string> = {
  need_first_blocked: "'Need first' item is behind others",
  need_last_blocking: "'Need last' item is in front of others",
  heavy_above: 'Heavier item on a lighter one',
  low_support: 'Lightly supported item',
  payload_near_limit: 'Close to the payload limit',
  tall_stack: 'Stacked high',
};

export function pluralize(count: number, singular: string, plural = `${singular}s`): string {
  return `${count} ${count === 1 ? singular : plural}`;
}
