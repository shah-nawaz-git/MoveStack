import { describe, expect, it } from 'vitest';
import {
  draftFromPreset,
  emptyItemDraft,
  nextColor,
  toItemInput,
  validateItemDraft,
} from './itemDraft';

const preset = {
  id: 'tv',
  label: 'Television 55"',
  category: 'appliances' as const,
  widthMm: 1250,
  heightMm: 750,
  depthMm: 100,
  weightG: 15000,
  mustStayUpright: true,
  fragile: true,
  canHaveItemsOnTop: false,
  maxSupportedLoadG: null,
  unloadPriority: 'normal' as const,
  color: '#3f8f91',
  note: null,
};

describe('item drafts', () => {
  it('validates limits and the 100-item budget with human messages', () => {
    const draft = emptyItemDraft(nextColor(0));
    const errors = validateItemDraft(draft, 100);
    expect(errors.label).toBe('Give the item a name.');
    expect(errors.widthMm).toBe('Required.');
    expect(errors.weightG).toBe('Required.');

    const big = { ...draftFromPreset(preset), widthMm: 10_001, quantity: 5 };
    expect(validateItemDraft(big, 3).widthMm).toBe('Between 1 cm and 10 m.');
    expect(validateItemDraft(big, 3).quantity).toBe(
      'Only 3 more items fit under the 100-item limit.',
    );
    expect(validateItemDraft({ ...draftFromPreset(preset), quantity: 0 }, 50).quantity).toBe(
      'Between 1 and 100.',
    );
    expect(validateItemDraft(draftFromPreset(preset), 50)).toEqual({});
  });

  it('converts to the API shape with canonical millimetres and grams', () => {
    const input = toItemInput({ ...draftFromPreset(preset, 2), notes: '  keep flat  ' });
    expect(input).toMatchObject({
      label: 'Television 55"',
      width: { value: 1250, unit: 'mm' },
      weight: { value: 15000, unit: 'g' },
      quantity: 2,
      mustStayUpright: true,
      fragile: true,
      canHaveItemsOnTop: false,
      maxSupportedLoad: null,
      notes: 'keep flat',
    });
  });

  it('never sends a load limit for fragile or non-stackable items', () => {
    const draft = {
      ...draftFromPreset(preset),
      fragile: false,
      canHaveItemsOnTop: false,
      maxSupportedLoadG: 5000,
    };
    expect(toItemInput(draft).maxSupportedLoad).toBeNull();
    const stackable = { ...draft, canHaveItemsOnTop: true };
    expect(toItemInput(stackable).maxSupportedLoad).toEqual({ value: 5000, unit: 'g' });
  });

  it('cycles the palette deterministically', () => {
    expect(nextColor(0)).toBe(nextColor(10));
    expect(nextColor(1)).not.toBe(nextColor(2));
  });
});
