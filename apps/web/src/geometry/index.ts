// Framework-independent geometry mirroring MoveStack.Domain.Packing. Integer millimetres,
// right-handed Y-up, origin at the back-left floor corner, door on the +Z face.
// The server re-validates every save; this module only gives immediate feedback.

import type { CargoSpaceSpec, Placement } from '../api/types';

export interface GeometryItem {
  instanceId: string;
  label: string;
  widthMm: number;
  heightMm: number;
  depthMm: number;
  weightG: number;
  mustStayUpright: boolean;
  fragile: boolean;
  canHaveItemsOnTop: boolean;
  maxSupportedLoadG?: number | null;
}

export interface Extents {
  x: number;
  y: number;
  z: number;
}

export interface Box {
  x0: number;
  y0: number;
  z0: number;
  x1: number;
  y1: number;
  z1: number;
}

export type IssueCode =
  | 'UnknownInstance'
  | 'DuplicateInstance'
  | 'InvalidRotation'
  | 'UprightViolated'
  | 'OutsideInterior'
  | 'ExceedsDoor'
  | 'Overlap'
  | 'Unsupported'
  | 'RestsOnNonStackable'
  | 'SupportedLoadExceeded'
  | 'PayloadExceeded';

export interface Issue {
  code: IssueCode;
  instanceId: string | null;
  otherInstanceId: string | null;
  message: string;
}

export interface SupportInfo {
  supportedBy: string[];
  supportRatioPercent: number;
  carriedLoadG: number;
}

export interface LayoutValidation {
  isValid: boolean;
  issues: Issue[];
  support: Map<string, SupportInfo>;
  totalWeightG: number;
  usedVolumeMm3: number;
}

export const MIN_SUPPORT_RATIO_PERCENT = 70;

/** Rotation table from docs/geometry-and-units.md: (ex, ey, ez) as a permutation of (w, h, d). */
export function applyRotation(w: number, h: number, d: number, rotation: number): Extents {
  switch (rotation) {
    case 0:
      return { x: w, y: h, z: d };
    case 1:
      return { x: d, y: h, z: w };
    case 2:
      return { x: w, y: d, z: h };
    case 3:
      return { x: h, y: d, z: w };
    case 4:
      return { x: d, y: w, z: h };
    case 5:
      return { x: h, y: w, z: d };
    default:
      throw new RangeError(`Rotation ${rotation} is outside 0..5`);
  }
}

/** Valid rotations: upright items keep 0/1; identical extents are de-duplicated (lowest index kept). */
export function validRotations(
  item: Pick<GeometryItem, 'widthMm' | 'heightMm' | 'depthMm' | 'mustStayUpright'>,
): number[] {
  const candidates = item.mustStayUpright ? [0, 1] : [0, 1, 2, 3, 4, 5];
  const seen = new Set<string>();
  const result: number[] = [];
  for (const rotation of candidates) {
    const e = applyRotation(item.widthMm, item.heightMm, item.depthMm, rotation);
    const key = `${e.x}|${e.y}|${e.z}`;
    if (!seen.has(key)) {
      seen.add(key);
      result.push(rotation);
    }
  }
  return result;
}

export function nextRotation(item: GeometryItem, current: number, direction: 1 | -1 = 1): number {
  const valid = validRotations(item);
  const index = valid.indexOf(current);
  const start = index === -1 ? 0 : index;
  return valid[(start + direction + valid.length) % valid.length] ?? current;
}

export function boxFor(placement: Placement, extents: Extents): Box {
  return {
    x0: placement.x,
    y0: placement.y,
    z0: placement.z,
    x1: placement.x + extents.x,
    y1: placement.y + extents.y,
    z1: placement.z + extents.z,
  };
}

/** Open-interval intersection: exact face contact is not an overlap. */
export function intersects(a: Box, b: Box): boolean {
  return (
    Math.max(a.x0, b.x0) < Math.min(a.x1, b.x1) &&
    Math.max(a.y0, b.y0) < Math.min(a.y1, b.y1) &&
    Math.max(a.z0, b.z0) < Math.min(a.z1, b.z1)
  );
}

export function overlapAreaXZ(a: Box, b: Box): number {
  const x = Math.max(0, Math.min(a.x1, b.x1) - Math.max(a.x0, b.x0));
  const z = Math.max(0, Math.min(a.z1, b.z1) - Math.max(a.z0, b.z0));
  return x * z;
}

export function projectionsOverlapXY(a: Box, b: Box): boolean {
  return Math.max(a.x0, b.x0) < Math.min(a.x1, b.x1) && Math.max(a.y0, b.y0) < Math.min(a.y1, b.y1);
}

interface Evaluated {
  index: number;
  placement: Placement;
  item: GeometryItem;
  extents: Extents;
  box: Box;
}

export function validateLayout(
  space: CargoSpaceSpec,
  items: readonly GeometryItem[],
  placements: readonly Placement[],
): LayoutValidation {
  const byId = new Map(items.map((item) => [item.instanceId, item]));
  const issues: Issue[] = [];
  const evaluated: Evaluated[] = [];

  placements.forEach((placement, index) => {
    const item = byId.get(placement.instanceId);
    if (!item) {
      issues.push(
        issue(
          'UnknownInstance',
          placement.instanceId,
          null,
          `Unknown item instance ${placement.instanceId}.`,
        ),
      );
      return;
    }
    const rotation = placement.rotation >= 0 && placement.rotation <= 5 ? placement.rotation : 0;
    const extents = applyRotation(item.widthMm, item.heightMm, item.depthMm, rotation);
    evaluated.push({ index, placement, item, extents, box: boxFor(placement, extents) });
  });

  const seen = new Set<string>();
  for (const placement of placements) {
    if (seen.has(placement.instanceId)) {
      issues.push(
        issue(
          'DuplicateInstance',
          placement.instanceId,
          null,
          `Item instance ${placement.instanceId} is placed more than once.`,
        ),
      );
    }
    seen.add(placement.instanceId);
  }

  for (const e of evaluated) {
    if (e.placement.rotation < 0 || e.placement.rotation > 5) {
      issues.push(
        issue(
          'InvalidRotation',
          e.placement.instanceId,
          null,
          `${e.item.label} has invalid rotation ${e.placement.rotation}.`,
        ),
      );
    }
  }
  for (const e of evaluated) {
    if (e.item.mustStayUpright && e.placement.rotation !== 0 && e.placement.rotation !== 1) {
      issues.push(
        issue(
          'UprightViolated',
          e.placement.instanceId,
          null,
          `${e.item.label} must stay upright.`,
        ),
      );
    }
  }
  for (const e of evaluated) {
    const outside = outsideIssue(space, e);
    if (outside) issues.push(outside);
  }
  for (const e of evaluated) {
    if (e.extents.x > space.doorWidthMm || e.extents.y > space.doorHeightMm) {
      issues.push(
        issue(
          'ExceedsDoor',
          e.placement.instanceId,
          null,
          `${e.item.label} does not fit through the door.`,
        ),
      );
    }
  }
  for (let i = 0; i < evaluated.length; i++) {
    for (let j = i + 1; j < evaluated.length; j++) {
      const a = evaluated[i]!;
      const b = evaluated[j]!;
      if (intersects(a.box, b.box)) {
        issues.push(
          issue(
            'Overlap',
            a.placement.instanceId,
            b.placement.instanceId,
            `${a.item.label} overlaps ${b.item.label}.`,
          ),
        );
      }
    }
  }

  // Support and load are computed once per instance (the first occurrence), like the server.
  const firstPerId = new Map<string, Evaluated>();
  for (const e of evaluated)
    if (!firstPerId.has(e.placement.instanceId)) firstPerId.set(e.placement.instanceId, e);
  const unique = [...firstPerId.values()];

  const support = buildSupport(unique, issues);
  applyCarriedLoads(unique, support, issues);

  const totalWeightG = evaluated.reduce((sum, e) => sum + e.item.weightG, 0);
  const usedVolumeMm3 = evaluated.reduce(
    (sum, e) => sum + e.extents.x * e.extents.y * e.extents.z,
    0,
  );
  if (space.maxPayloadG != null && totalWeightG > space.maxPayloadG) {
    issues.push(
      issue(
        'PayloadExceeded',
        null,
        null,
        `The placed items exceed the payload by ${totalWeightG - space.maxPayloadG} g.`,
      ),
    );
  }

  return { isValid: issues.length === 0, issues, support, totalWeightG, usedVolumeMm3 };
}

/** First issue (in validator order) that mentions the instance, or null. */
export function firstIssueFor(validation: LayoutValidation, instanceId: string): Issue | null {
  return (
    validation.issues.find(
      (i) => i.instanceId === instanceId || i.otherInstanceId === instanceId,
    ) ?? null
  );
}

function issue(
  code: IssueCode,
  instanceId: string | null,
  otherInstanceId: string | null,
  message: string,
): Issue {
  return { code, instanceId, otherInstanceId, message };
}

function outsideIssue(space: CargoSpaceSpec, e: Evaluated): Issue | null {
  const { box, item, placement } = e;
  const outside = (boundary: string, amount: number) =>
    issue(
      'OutsideInterior',
      placement.instanceId,
      null,
      `${item.label} sticks out of the ${boundary} by ${amount} mm.`,
    );
  if (box.x0 < 0) return outside('left wall', -box.x0);
  if (box.y0 < 0) return outside('floor', -box.y0);
  if (box.z0 < 0) return outside('back wall', -box.z0);
  if (box.x1 > space.widthMm) return outside('right wall', box.x1 - space.widthMm);
  if (box.y1 > space.heightMm) return outside('ceiling', box.y1 - space.heightMm);
  if (box.z1 > space.depthMm) return outside('door face', box.z1 - space.depthMm);
  return null;
}

function buildSupport(placements: Evaluated[], issues: Issue[]): Map<string, SupportInfo> {
  const support = new Map<string, SupportInfo>();
  for (const e of [...placements].sort((a, b) => a.index - b.index)) {
    if (e.box.y0 <= 0) {
      support.set(e.placement.instanceId, {
        supportedBy: [],
        supportRatioPercent: 100,
        carriedLoadG: 0,
      });
      continue;
    }
    const candidates = placements
      .filter((c) => c.box.y1 === e.box.y0 && overlapAreaXZ(c.box, e.box) > 0)
      .sort((a, b) => a.index - b.index);
    const nonStackable = candidates.find((c) => !c.item.canHaveItemsOnTop || c.item.fragile);
    if (nonStackable) {
      issues.push(
        issue(
          'RestsOnNonStackable',
          e.placement.instanceId,
          nonStackable.placement.instanceId,
          `${e.item.label} rests on non-stackable ${nonStackable.item.label}.`,
        ),
      );
    }
    const valid = candidates.filter((c) => c.item.canHaveItemsOnTop && !c.item.fragile);
    const area = valid.reduce((sum, c) => sum + overlapAreaXZ(c.box, e.box), 0);
    const footprint = e.extents.x * e.extents.z;
    const ratio = footprint <= 0 ? 0 : Math.floor((100 * area) / footprint);
    if (ratio < MIN_SUPPORT_RATIO_PERCENT) {
      issues.push(
        issue(
          'Unsupported',
          e.placement.instanceId,
          null,
          ratio === 0
            ? `${e.item.label} is floating.`
            : `${e.item.label} is only ${ratio}% supported.`,
        ),
      );
    }
    support.set(e.placement.instanceId, {
      supportedBy: valid.map((c) => c.placement.instanceId).sort(),
      supportRatioPercent: ratio,
      carriedLoadG: 0,
    });
  }
  return support;
}

function applyCarriedLoads(
  placements: Evaluated[],
  support: Map<string, SupportInfo>,
  issues: Issue[],
): void {
  const carried = new Map(placements.map((e) => [e.placement.instanceId, 0]));
  for (const e of [...placements].sort((a, b) => b.box.y0 - a.box.y0)) {
    const id = e.placement.instanceId;
    for (const supporter of support.get(id)?.supportedBy ?? []) {
      carried.set(
        supporter,
        (carried.get(supporter) ?? 0) + e.item.weightG + (carried.get(id) ?? 0),
      );
    }
  }
  for (const e of [...placements].sort((a, b) => a.index - b.index)) {
    const id = e.placement.instanceId;
    const load = carried.get(id) ?? 0;
    const info = support.get(id);
    if (info) info.carriedLoadG = load;
    if (e.item.maxSupportedLoadG != null && load > e.item.maxSupportedLoadG) {
      issues.push(
        issue(
          'SupportedLoadExceeded',
          id,
          null,
          `${e.item.label} carries ${load - e.item.maxSupportedLoadG} g more than its supported-load limit.`,
        ),
      );
    }
  }
}

/** Snaps a coordinate to the grid and clamps so the box stays inside the interior. */
export function clampPlacement(
  space: CargoSpaceSpec,
  placement: Placement,
  extents: Extents,
  grid = 10,
): Placement {
  const snap = (value: number) => Math.round(value / grid) * grid;
  return {
    ...placement,
    x: Math.min(Math.max(0, snap(placement.x)), Math.max(0, space.widthMm - extents.x)),
    y: Math.min(Math.max(0, snap(placement.y)), Math.max(0, space.heightMm - extents.y)),
    z: Math.min(Math.max(0, snap(placement.z)), Math.max(0, space.depthMm - extents.z)),
  };
}

/**
 * Drops a placement onto the highest supporting surface below it (floor or a top face that the
 * XZ footprint touches), the way the optimizer stacks items. Does not check support ratio.
 */
export function dropToSurface(
  placement: Placement,
  extents: Extents,
  others: readonly Box[],
): Placement {
  const probe = boxFor({ ...placement, y: 0 }, extents);
  let y = 0;
  for (const other of others) {
    if (overlapAreaXZ(other, probe) > 0 && other.y1 <= placement.y + extents.y && other.y1 > y) {
      y = other.y1;
    }
  }
  return { ...placement, y };
}
