import { beforeEach, describe, expect, it } from 'vitest';
import type { Plan } from '../api/types';
import {
  selectFirstIssue,
  selectInvalidIds,
  selectIsDirty,
  UNDO_LIMIT,
  useEditorStore,
} from './store';

function makePlan(): Plan {
  const base = {
    itemTypeId: 't',
    color: '#4f86c6',
    weightG: 1000,
    mustStayUpright: false,
    fragile: false,
    canHaveItemsOnTop: true,
    maxSupportedLoadG: null,
    unloadPriority: 'normal' as const,
    supportedBy: [],
    supportRatioPercent: 100,
    carriedLoadG: 0,
  };
  return {
    id: 'plan-1',
    projectId: 'p',
    jobId: 'j',
    candidateIndex: 0,
    label: 'Plan A',
    strategyName: 'volume-desc/floor-first',
    summary: 'Fits every item.',
    totalInstances: 2,
    placedCount: 2,
    unplacedCount: 0,
    usedVolumeMm3: 2_000_000,
    placedWeightG: 2000,
    score: {
      placedRatio: 1,
      volumeUtilization: 0.1,
      payloadUtilization: 0,
      balance: 1,
      stability: 1,
      accessibility: 1,
      compactness: 1,
      total: 0.9,
    },
    warnings: [],
    unplaced: [],
    placements: [
      {
        ...base,
        instanceId: 'a',
        label: 'Box',
        index: 1,
        widthMm: 100,
        heightMm: 100,
        depthMm: 100,
        x: 0,
        y: 0,
        z: 0,
        rotation: 0,
        extentX: 100,
        extentY: 100,
        extentZ: 100,
        sequenceIndex: 0,
      },
      {
        ...base,
        instanceId: 'b',
        label: 'Box',
        index: 2,
        widthMm: 100,
        heightMm: 100,
        depthMm: 100,
        x: 200,
        y: 0,
        z: 0,
        rotation: 0,
        extentX: 100,
        extentY: 100,
        extentZ: 100,
        sequenceIndex: 1,
      },
    ],
    loadingOrder: ['a', 'b'],
    space: {
      widthMm: 1000,
      heightMm: 1000,
      depthMm: 1000,
      doorWidthMm: 1000,
      doorHeightMm: 1000,
      maxPayloadG: null,
    },
    isManuallyEdited: false,
    version: 1,
    createdAt: '2026-10-03T00:00:00Z',
    updatedAt: '2026-10-03T00:00:00Z',
  };
}

describe('editor store', () => {
  beforeEach(() => {
    useEditorStore.getState().load(makePlan());
  });

  it('moves with grid snapping, validates and tracks dirty state', () => {
    const store = useEditorStore.getState();
    expect(selectIsDirty(store)).toBe(false);
    store.move('b', { x: -103 });
    const after = useEditorStore.getState();
    expect(after.placements.find((p) => p.instanceId === 'b')?.x).toBe(100);
    expect(after.validation?.isValid).toBe(true);
    expect(selectIsDirty(after)).toBe(true);
  });

  it('flags overlaps immediately with the first useful reason', () => {
    useEditorStore.getState().move('b', { x: -150 });
    const state = useEditorStore.getState();
    expect(state.validation?.isValid).toBe(false);
    expect(selectFirstIssue(state, 'b')?.code).toBe('Overlap');
    expect(selectInvalidIds(state)).toEqual(new Set(['a', 'b']));
  });

  it('clamps inside the interior instead of sticking out', () => {
    useEditorStore.getState().move('b', { x: 5000 });
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.x).toBe(900);
  });

  it('supports undo and redo for at least 50 operations and reset', () => {
    const store = useEditorStore.getState();
    for (let step = 0; step < UNDO_LIMIT + 5; step++) store.move('b', { z: 10 });
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.z).toBe(
      (UNDO_LIMIT + 5) * 10,
    );
    for (let step = 0; step < UNDO_LIMIT; step++) useEditorStore.getState().undo();
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.z).toBe(50);
    useEditorStore.getState().undo();
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.z).toBe(50);
    useEditorStore.getState().redo();
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.z).toBe(60);
    useEditorStore.getState().reset();
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.z).toBe(0);
    expect(selectIsDirty(useEditorStore.getState())).toBe(false);
  });

  it('rotates only through valid orientations and drops onto a surface when asked', () => {
    const plan = makePlan();
    plan.placements[0]!.mustStayUpright = true;
    plan.placements[0]!.heightMm = 200;
    plan.placements[0]!.depthMm = 300;
    useEditorStore.getState().load(plan);
    useEditorStore.getState().rotate('a');
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'a')?.rotation).toBe(
      1,
    );
    useEditorStore.getState().rotate('a');
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'a')?.rotation).toBe(
      0,
    );
    useEditorStore.getState().setPosition('b', { x: 0, y: 900, z: 0 }, { snapDown: true });
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.y).toBe(200);
  });

  it('groups a drag gesture into one undo step', () => {
    const store = useEditorStore.getState();
    store.beginGesture();
    store.setPosition('b', { x: 300, y: 0, z: 0 }, { commit: false });
    store.setPosition('b', { x: 400, y: 0, z: 0 }, { commit: false });
    store.setPosition('b', { x: 500, y: 0, z: 0 });
    expect(useEditorStore.getState().past).toHaveLength(1);
    useEditorStore.getState().undo();
    expect(useEditorStore.getState().placements.find((p) => p.instanceId === 'b')?.x).toBe(200);
  });
});
