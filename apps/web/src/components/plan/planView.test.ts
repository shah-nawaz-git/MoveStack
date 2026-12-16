import { describe, expect, it } from 'vitest';
import type { PlacedInstance } from '../../api/types';
import { buildViewModel, describePosition } from './planView';

const space = {
  widthMm: 1700,
  heightMm: 1700,
  depthMm: 3000,
  doorWidthMm: 1500,
  doorHeightMm: 1500,
  maxPayloadG: null,
};

const instance = (overrides: Partial<PlacedInstance>): PlacedInstance => ({
  instanceId: 'a',
  itemTypeId: 't1',
  label: 'Box',
  color: '#4f86c6',
  index: 1,
  widthMm: 400,
  heightMm: 300,
  depthMm: 500,
  weightG: 8000,
  mustStayUpright: false,
  fragile: false,
  canHaveItemsOnTop: true,
  maxSupportedLoadG: null,
  unloadPriority: 'normal',
  x: 0,
  y: 0,
  z: 0,
  rotation: 0,
  extentX: 400,
  extentY: 300,
  extentZ: 500,
  sequenceIndex: 0,
  supportedBy: [],
  supportRatioPercent: 100,
  carriedLoadG: 0,
  ...overrides,
});

describe('buildViewModel', () => {
  it('applies draft placements and rotations, orders by loading sequence and numbers duplicates', () => {
    const instances = [
      instance({ instanceId: 'a', index: 1 }),
      instance({ instanceId: 'b', index: 2, sequenceIndex: 1 }),
      instance({ instanceId: 'c', itemTypeId: 't2', label: 'Desk', sequenceIndex: 2 }),
    ];
    const drafts = [
      { instanceId: 'b', x: 500, y: 0, z: 0, rotation: 1 },
      { instanceId: 'a', x: 0, y: 0, z: 0, rotation: 0 },
      { instanceId: 'c', x: 0, y: 300, z: 0, rotation: 0 },
    ];
    const model = buildViewModel(space, instances, drafts, ['a', 'b', 'c']);
    expect(model.boxes.map((box) => box.id)).toEqual(['a', 'b', 'c']);
    expect(model.boxes[0]?.label).toBe('Box #1');
    expect(model.boxes[1]?.label).toBe('Box #2');
    expect(model.boxes[2]?.label).toBe('Desk');
    // rotation 1 swaps width and depth
    expect(model.boxes[1]).toMatchObject({ x: 500, ex: 500, ez: 400, ey: 300 });
  });

  it('ignores placements whose instance is unknown', () => {
    const model = buildViewModel(
      space,
      [instance({})],
      [{ instanceId: 'ghost', x: 0, y: 0, z: 0, rotation: 0 }],
      [],
    );
    expect(model.boxes).toHaveLength(0);
  });
});

describe('describePosition', () => {
  it('describes depth, side and level relative to the door', () => {
    const model = buildViewModel(
      space,
      [instance({})],
      [{ instanceId: 'a', x: 0, y: 0, z: 0, rotation: 0 }],
      ['a'],
    );
    expect(describePosition(space, model.boxes[0]!)).toBe('at the back, on the left, on the floor');
    const near = buildViewModel(
      space,
      [instance({})],
      [{ instanceId: 'a', x: 1300, y: 450, z: 2500, rotation: 0 }],
      ['a'],
    );
    expect(describePosition(space, near.boxes[0]!)).toBe(
      'near the door, on the right, stacked 45 cm up',
    );
  });
});
