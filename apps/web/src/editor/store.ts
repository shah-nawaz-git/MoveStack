import { create } from 'zustand';
import type { PlacedInstance, Placement, Plan } from '../api/types';
import {
  applyRotation,
  boxFor,
  clampPlacement,
  dropToSurface,
  firstIssueFor,
  nextRotation,
  validateLayout,
  type GeometryItem,
  type Issue,
  type LayoutValidation,
} from '../geometry';

export const UNDO_LIMIT = 50;
export const GRID_MM = 10;

export interface EditorState {
  planId: string | null;
  planVersion: number;
  generated: Placement[];
  items: GeometryItem[];
  byId: Map<string, PlacedInstance>;
  placements: Placement[];
  past: Placement[][];
  future: Placement[][];
  selectedId: string | null;
  validation: LayoutValidation | null;
  load: (plan: Plan) => void;
  select: (id: string | null) => void;
  move: (
    id: string,
    delta: { x?: number; y?: number; z?: number },
    options?: { snapDown?: boolean },
  ) => void;
  setPosition: (
    id: string,
    position: { x: number; y: number; z: number },
    options?: { snapDown?: boolean; commit?: boolean },
  ) => void;
  rotate: (id: string, direction?: 1 | -1) => void;
  beginGesture: () => void;
  undo: () => void;
  redo: () => void;
  reset: () => void;
  markSaved: (plan: Plan) => void;
}

const same = (a: Placement[], b: Placement[]) =>
  a.length === b.length &&
  a.every((p, i) => {
    const q = b[i];
    return (
      q &&
      p.instanceId === q.instanceId &&
      p.x === q.x &&
      p.y === q.y &&
      p.z === q.z &&
      p.rotation === q.rotation
    );
  });

export function toPlacements(plan: Plan): Placement[] {
  return plan.placements.map(({ instanceId, x, y, z, rotation }) => ({
    instanceId,
    x,
    y,
    z,
    rotation,
  }));
}

/**
 * Local editing state for one plan: draft placements, selection, undo/redo ring of 50 entries and
 * the client-side validation of the draft. The server re-validates on save; this store exists for
 * immediate feedback and never trusts itself as the final word.
 */
export const useEditorStore = create<EditorState>()((set, get) => {
  const validate = (placements: Placement[], items: GeometryItem[], plan: Plan | null) =>
    plan ? validateLayout(plan.space, items, placements) : null;

  let currentPlan: Plan | null = null;
  let gestureBase: Placement[] | null = null;

  const commit = (placements: Placement[]) => {
    const { placements: previous, past } = get();
    if (same(previous, placements)) return;
    set({
      placements,
      past: [...past.slice(-(UNDO_LIMIT - 1)), previous],
      future: [],
      validation: validate(placements, get().items, currentPlan),
    });
  };

  return {
    planId: null,
    planVersion: 0,
    generated: [],
    items: [],
    byId: new Map(),
    placements: [],
    past: [],
    future: [],
    selectedId: null,
    validation: null,

    load: (plan) => {
      currentPlan = plan;
      gestureBase = null;
      const items: GeometryItem[] = plan.placements.map((p) => ({
        instanceId: p.instanceId,
        label: `${p.label}${p.index > 1 || plan.placements.filter((o) => o.itemTypeId === p.itemTypeId).length > 1 ? ` #${p.index}` : ''}`,
        widthMm: p.widthMm,
        heightMm: p.heightMm,
        depthMm: p.depthMm,
        weightG: p.weightG,
        mustStayUpright: p.mustStayUpright,
        fragile: p.fragile,
        canHaveItemsOnTop: p.canHaveItemsOnTop,
        maxSupportedLoadG: p.maxSupportedLoadG ?? null,
      }));
      const placements = toPlacements(plan);
      set({
        planId: plan.id,
        planVersion: plan.version,
        generated: placements,
        items,
        byId: new Map(plan.placements.map((p) => [p.instanceId, p])),
        placements,
        past: [],
        future: [],
        selectedId: get().planId === plan.id ? get().selectedId : null,
        validation: validateLayout(plan.space, items, placements),
      });
    },

    select: (id) => set({ selectedId: id }),

    beginGesture: () => {
      gestureBase = get().placements;
    },

    setPosition: (id, position, options = {}) => {
      const state = get();
      const base = gestureBase ?? state.placements;
      const item = state.items.find((i) => i.instanceId === id);
      const current = base.find((p) => p.instanceId === id);
      if (!item || !current || !currentPlan) return;
      const extents = applyRotation(item.widthMm, item.heightMm, item.depthMm, current.rotation);
      let next = clampPlacement(currentPlan.space, { ...current, ...position }, extents, GRID_MM);
      if (options.snapDown) {
        const others = base
          .filter((p) => p.instanceId !== id)
          .map((p) => {
            const other = state.items.find((i) => i.instanceId === p.instanceId)!;
            return boxFor(
              p,
              applyRotation(other.widthMm, other.heightMm, other.depthMm, p.rotation),
            );
          });
        next = dropToSurface(next, extents, others);
      }
      const placements = base.map((p) => (p.instanceId === id ? next : p));
      if (options.commit === false) {
        set({ placements, validation: validate(placements, state.items, currentPlan) });
        return;
      }
      if (gestureBase) {
        const previous = gestureBase;
        gestureBase = null;
        if (same(previous, placements)) {
          set({ placements, validation: validate(placements, state.items, currentPlan) });
          return;
        }
        set({
          placements,
          past: [...state.past.slice(-(UNDO_LIMIT - 1)), previous],
          future: [],
          validation: validate(placements, state.items, currentPlan),
        });
        return;
      }
      commit(placements);
    },

    move: (id, delta, options) => {
      const current = get().placements.find((p) => p.instanceId === id);
      if (!current) return;
      get().setPosition(
        id,
        {
          x: current.x + (delta.x ?? 0),
          y: current.y + (delta.y ?? 0),
          z: current.z + (delta.z ?? 0),
        },
        options ?? {},
      );
    },

    rotate: (id, direction = 1) => {
      const state = get();
      const item = state.items.find((i) => i.instanceId === id);
      const current = state.placements.find((p) => p.instanceId === id);
      if (!item || !current || !currentPlan) return;
      const rotation = nextRotation(item, current.rotation, direction);
      const extents = applyRotation(item.widthMm, item.heightMm, item.depthMm, rotation);
      const next = clampPlacement(currentPlan.space, { ...current, rotation }, extents, GRID_MM);
      commit(state.placements.map((p) => (p.instanceId === id ? next : p)));
    },

    undo: () => {
      const { past, placements, future, items } = get();
      const previous = past[past.length - 1];
      if (!previous) return;
      set({
        placements: previous,
        past: past.slice(0, -1),
        future: [placements, ...future].slice(0, UNDO_LIMIT),
        validation: validate(previous, items, currentPlan),
      });
    },

    redo: () => {
      const { past, placements, future, items } = get();
      const next = future[0];
      if (!next) return;
      set({
        placements: next,
        past: [...past.slice(-(UNDO_LIMIT - 1)), placements],
        future: future.slice(1),
        validation: validate(next, items, currentPlan),
      });
    },

    reset: () => commit(get().generated),

    /** After a successful save or reset: adopt the server's placements and metadata, clear history. */
    markSaved: (plan) => {
      currentPlan = plan;
      const placements = toPlacements(plan);
      set({
        planVersion: plan.version,
        placements,
        generated: plan.isManuallyEdited ? get().generated : placements,
        byId: new Map(plan.placements.map((p) => [p.instanceId, p])),
        past: [],
        future: [],
        validation: validateLayout(plan.space, get().items, placements),
      });
    },
  };
});

export function selectIsDirty(state: EditorState): boolean {
  return !same(
    state.placements,
    state.byId.size
      ? [...state.byId.values()].map(({ instanceId, x, y, z, rotation }) => ({
          instanceId,
          x,
          y,
          z,
          rotation,
        }))
      : state.placements,
  );
}

export function selectFirstIssue(state: EditorState, id: string | null): Issue | null {
  if (!id || !state.validation) return null;
  return firstIssueFor(state.validation, id);
}

export function selectInvalidIds(state: EditorState): Set<string> {
  const ids = new Set<string>();
  for (const issue of state.validation?.issues ?? []) {
    if (issue.instanceId) ids.add(issue.instanceId);
    if (issue.otherInstanceId) ids.add(issue.otherInstanceId);
  }
  return ids;
}
