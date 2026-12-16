import { describe, expect, it } from 'vitest';
import sharedCases from '../../../../tests/fixtures/geometry-cases.json';
import type { CargoSpaceSpec, Placement } from '../api/types';
import {
  applyRotation,
  clampPlacement,
  dropToSurface,
  firstIssueFor,
  intersects,
  nextRotation,
  validateLayout,
  validRotations,
  type GeometryItem,
} from './index';

interface FixtureItem {
  id: string;
  label: string;
  widthMm: number;
  heightMm: number;
  depthMm: number;
  weightG?: number;
  mustStayUpright?: boolean;
  fragile?: boolean;
  canHaveItemsOnTop?: boolean;
  maxSupportedLoadG?: number | null;
}

interface FixtureCase {
  name: string;
  generator?: string;
  space: CargoSpaceSpec;
  items: FixtureItem[];
  placements: Placement[];
  expectedIssueCodes: string[];
}

// The same fixture drives the C# domain tests; both validators must agree on every case.
const cases = sharedCases as unknown as FixtureCase[];

function materialize(fixture: FixtureCase): { items: GeometryItem[]; placements: Placement[] } {
  if (fixture.generator === 'grid100') {
    const items: GeometryItem[] = [];
    const placements: Placement[] = [];
    for (let index = 0; index < 100; index++) {
      const id = `g${String(index).padStart(3, '0')}`;
      items.push(item({ id, label: id, widthMm: 100, heightMm: 100, depthMm: 100 }));
      placements.push({
        instanceId: id,
        x: (index % 10) * 100,
        y: 0,
        z: Math.floor(index / 10) * 100,
        rotation: 0,
      });
    }
    return { items, placements };
  }
  return { items: fixture.items.map(item), placements: fixture.placements };
}

function item(fixture: FixtureItem): GeometryItem {
  return {
    instanceId: fixture.id,
    label: fixture.label,
    widthMm: fixture.widthMm,
    heightMm: fixture.heightMm,
    depthMm: fixture.depthMm,
    weightG: fixture.weightG ?? 1,
    mustStayUpright: fixture.mustStayUpright ?? false,
    fragile: fixture.fragile ?? false,
    canHaveItemsOnTop: fixture.canHaveItemsOnTop ?? true,
    maxSupportedLoadG: fixture.maxSupportedLoadG ?? null,
  };
}

describe('shared geometry fixtures', () => {
  it.each(cases.map((fixture) => [fixture.name, fixture] as const))('%s', (_, fixture) => {
    const { items, placements } = materialize(fixture);
    const validation = validateLayout(fixture.space, items, placements);
    expect(validation.issues.map((issue) => issue.code).sort()).toEqual(
      [...fixture.expectedIssueCodes].sort(),
    );
    expect(validation.isValid).toBe(fixture.expectedIssueCodes.length === 0);
  });
});

describe('rotations', () => {
  it('matches the canonical table', () => {
    expect([0, 1, 2, 3, 4, 5].map((r) => applyRotation(100, 200, 300, r))).toEqual([
      { x: 100, y: 200, z: 300 },
      { x: 300, y: 200, z: 100 },
      { x: 100, y: 300, z: 200 },
      { x: 200, y: 300, z: 100 },
      { x: 300, y: 100, z: 200 },
      { x: 200, y: 100, z: 300 },
    ]);
    expect(() => applyRotation(1, 2, 3, 6)).toThrow(RangeError);
  });

  it('filters upright items and de-duplicates equal extents', () => {
    const tv = item({
      id: 'tv',
      label: 'TV',
      widthMm: 1200,
      heightMm: 700,
      depthMm: 100,
      mustStayUpright: true,
    });
    expect(validRotations(tv)).toEqual([0, 1]);
    expect(
      validRotations(item({ id: 'c', label: 'Cube', widthMm: 5, heightMm: 5, depthMm: 5 })),
    ).toEqual([0]);
    expect(
      validRotations(item({ id: 's', label: 'Sq', widthMm: 100, heightMm: 100, depthMm: 200 })),
    ).toEqual([0, 1, 2]);
    expect(nextRotation(tv, 0)).toBe(1);
    expect(nextRotation(tv, 1)).toBe(0);
    expect(nextRotation(tv, 1, -1)).toBe(0);
  });
});

describe('editing helpers', () => {
  const space: CargoSpaceSpec = {
    widthMm: 1000,
    heightMm: 1000,
    depthMm: 1000,
    doorWidthMm: 1000,
    doorHeightMm: 1000,
  };

  it('snaps to the grid and clamps inside the interior', () => {
    const extents = { x: 300, y: 300, z: 300 };
    expect(
      clampPlacement(space, { instanceId: 'a', x: 123, y: 0, z: -40, rotation: 0 }, extents),
    ).toEqual({
      instanceId: 'a',
      x: 120,
      y: 0,
      z: 0,
      rotation: 0,
    });
    expect(
      clampPlacement(space, { instanceId: 'a', x: 950, y: 2000, z: 10, rotation: 0 }, extents).x,
    ).toBe(700);
    expect(
      clampPlacement(space, { instanceId: 'a', x: 950, y: 2000, z: 10, rotation: 0 }, extents).y,
    ).toBe(700);
  });

  it('drops onto the highest supporting face beneath the footprint', () => {
    const extents = { x: 100, y: 100, z: 100 };
    const others = [
      { x0: 0, y0: 0, z0: 0, x1: 200, y1: 150, z1: 200 },
      { x0: 500, y0: 0, z0: 500, x1: 600, y1: 400, z1: 600 },
    ];
    expect(
      dropToSurface({ instanceId: 'a', x: 50, y: 900, z: 50, rotation: 0 }, extents, others).y,
    ).toBe(150);
    expect(
      dropToSurface({ instanceId: 'a', x: 300, y: 900, z: 300, rotation: 0 }, extents, others).y,
    ).toBe(0);
  });

  it('reports the first useful reason for an instance', () => {
    const tv = item({
      id: 'tv',
      label: 'TV',
      widthMm: 100,
      heightMm: 100,
      depthMm: 100,
      mustStayUpright: true,
    });
    const box = item({ id: 'b', label: 'Box', widthMm: 10, heightMm: 10, depthMm: 10 });
    const validation = validateLayout(
      space,
      [tv, box],
      [
        { instanceId: 'tv', x: 1, y: 0, z: 0, rotation: 2 },
        { instanceId: 'b', x: 300, y: 0, z: 300, rotation: 0 },
      ],
    );
    expect(firstIssueFor(validation, 'tv')?.message).toBe('TV must stay upright.');
    expect(firstIssueFor(validation, 'b')).toBeNull();
    expect(
      intersects(
        { x0: 0, y0: 0, z0: 0, x1: 10, y1: 10, z1: 10 },
        { x0: 10, y0: 0, z0: 0, x1: 20, y1: 10, z1: 10 },
      ),
    ).toBe(false);
  });
});
