import { describe, expect, it } from 'vitest';
import {
  formatDate,
  formatRelativeDays,
  pluralize,
  priorityHelp,
  priorityLabels,
  unplacedReasonLabels,
  warningLabels,
} from './format';

describe('format helpers', () => {
  it('formats dates and tolerates missing values', () => {
    expect(formatDate(undefined)).toBe('');
    expect(formatDate('2026-10-03T12:00:00Z')).toMatch(/2026/);
  });

  it('describes relative days', () => {
    const in3 = new Date(Date.now() + 3 * 86_400_000 - 60_000).toISOString();
    expect(formatRelativeDays(in3)).toBe('in 3 days');
    expect(formatRelativeDays(new Date(Date.now() - 1000).toISOString())).toBe('today');
    expect(formatRelativeDays(null)).toBe('');
  });

  it('pluralises and has a label for every domain code', () => {
    expect(pluralize(1, 'kind')).toBe('1 kind');
    expect(pluralize(3, 'piece')).toBe('3 pieces');
    for (const key of ['needFirst', 'normal', 'needLast'] as const) {
      expect(priorityLabels[key]).toBeTruthy();
      expect(priorityHelp[key]).toMatch(/door|inside|preference/);
    }
    for (const reason of [
      'exceedsInterior',
      'exceedsDoor',
      'payloadExceeded',
      'noFreeRegion',
      'noValidSupport',
      'supportedLoadExceeded',
    ]) {
      expect(unplacedReasonLabels[reason]).toBeTruthy();
    }
    for (const code of [
      'need_first_blocked',
      'need_last_blocking',
      'heavy_above',
      'low_support',
      'payload_near_limit',
      'tall_stack',
    ]) {
      expect(warningLabels[code]).toBeTruthy();
    }
  });
});
