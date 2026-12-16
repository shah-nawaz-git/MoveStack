import type { ItemInput, ItemPreset, ItemTypeDetail, UnloadPriority } from '../../api/types';

export interface ItemDraft {
  label: string;
  color: string;
  widthMm: number | null;
  heightMm: number | null;
  depthMm: number | null;
  weightG: number | null;
  quantity: number;
  mustStayUpright: boolean;
  fragile: boolean;
  canHaveItemsOnTop: boolean;
  maxSupportedLoadG: number | null;
  unloadPriority: UnloadPriority;
  notes: string;
}

export const itemPalette = [
  '#4f86c6',
  '#658b6f',
  '#a0714f',
  '#7b6ca8',
  '#3f8f91',
  '#a65f5f',
  '#537a9e',
  '#80694d',
  '#657b57',
  '#82658b',
];

export function nextColor(used: number): string {
  return itemPalette[used % itemPalette.length] ?? '#4f86c6';
}

export const emptyItemDraft = (color: string): ItemDraft => ({
  label: '',
  color,
  widthMm: null,
  heightMm: null,
  depthMm: null,
  weightG: null,
  quantity: 1,
  mustStayUpright: false,
  fragile: false,
  canHaveItemsOnTop: true,
  maxSupportedLoadG: null,
  unloadPriority: 'normal',
  notes: '',
});

export function draftFromPreset(preset: ItemPreset, quantity = 1): ItemDraft {
  return {
    label: preset.label,
    color: preset.color,
    widthMm: preset.widthMm,
    heightMm: preset.heightMm,
    depthMm: preset.depthMm,
    weightG: preset.weightG,
    quantity,
    mustStayUpright: preset.mustStayUpright,
    fragile: preset.fragile,
    canHaveItemsOnTop: preset.canHaveItemsOnTop,
    maxSupportedLoadG: preset.maxSupportedLoadG ?? null,
    unloadPriority: preset.unloadPriority,
    notes: preset.note ?? '',
  };
}

export function draftFromItem(item: ItemTypeDetail): ItemDraft {
  return {
    label: item.label,
    color: item.color,
    widthMm: item.widthMm,
    heightMm: item.heightMm,
    depthMm: item.depthMm,
    weightG: item.weightG,
    quantity: item.quantity,
    mustStayUpright: item.mustStayUpright,
    fragile: item.fragile,
    canHaveItemsOnTop: item.canHaveItemsOnTop,
    maxSupportedLoadG: item.maxSupportedLoadG ?? null,
    unloadPriority: item.unloadPriority,
    notes: item.notes ?? '',
  };
}

export type ItemDraftErrors = Partial<Record<keyof ItemDraft, string>>;

export function validateItemDraft(draft: ItemDraft, remainingInstances: number): ItemDraftErrors {
  const errors: ItemDraftErrors = {};
  if (draft.label.trim().length === 0) errors.label = 'Give the item a name.';
  if (draft.label.length > 80) errors.label = 'Names are limited to 80 characters.';
  for (const key of ['widthMm', 'heightMm', 'depthMm'] as const) {
    const value = draft[key];
    if (value === null) errors[key] = 'Required.';
    else if (value < 10 || value > 10_000) errors[key] = 'Between 1 cm and 10 m.';
  }
  if (draft.weightG === null) errors.weightG = 'Required.';
  else if (draft.weightG < 1 || draft.weightG > 2_000_000) errors.weightG = 'Between 1 g and 2 t.';
  if (!Number.isInteger(draft.quantity) || draft.quantity < 1 || draft.quantity > 100)
    errors.quantity = 'Between 1 and 100.';
  else if (draft.quantity > remainingInstances)
    errors.quantity = `Only ${remainingInstances} more item${remainingInstances === 1 ? '' : 's'} fit under the 100-item limit.`;
  if (
    draft.maxSupportedLoadG !== null &&
    (draft.maxSupportedLoadG < 1 || draft.maxSupportedLoadG > 2_000_000)
  )
    errors.maxSupportedLoadG = 'Between 1 g and 2 t.';
  if (draft.notes.length > 500) errors.notes = 'Notes are limited to 500 characters.';
  return errors;
}

export function toItemInput(draft: ItemDraft): ItemInput {
  const mm = (value: number) => ({ value, unit: 'mm' as const });
  return {
    label: draft.label.trim(),
    color: draft.color,
    width: mm(draft.widthMm ?? 0),
    height: mm(draft.heightMm ?? 0),
    depth: mm(draft.depthMm ?? 0),
    weight: { value: draft.weightG ?? 0, unit: 'g' },
    quantity: draft.quantity,
    mustStayUpright: draft.mustStayUpright,
    fragile: draft.fragile,
    canHaveItemsOnTop: draft.canHaveItemsOnTop && !draft.fragile,
    maxSupportedLoad:
      draft.canHaveItemsOnTop && draft.maxSupportedLoadG !== null
        ? { value: draft.maxSupportedLoadG, unit: 'g' }
        : null,
    unloadPriority: draft.unloadPriority,
    notes: draft.notes.trim().length === 0 ? null : draft.notes.trim(),
  };
}
