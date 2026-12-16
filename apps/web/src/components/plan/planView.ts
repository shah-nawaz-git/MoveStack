import type { CargoSpaceSpec, PlacedInstance, Placement } from '../../api/types';
import { applyRotation } from '../../geometry';

/** Everything a renderer (3D, 2D, text) needs for one item, independent of the API shape. */
export interface ViewBox {
  id: string;
  label: string;
  color: string;
  x: number;
  y: number;
  z: number;
  ex: number;
  ey: number;
  ez: number;
  sequenceIndex: number;
  fragile: boolean;
  mustStayUpright: boolean;
  unloadPriority: PlacedInstance['unloadPriority'];
  weightG: number;
}

export interface PlanViewModel {
  space: CargoSpaceSpec;
  boxes: ViewBox[];
}

/** Merges the plan's instance metadata with (possibly edited) draft placements. */
export function buildViewModel(
  space: CargoSpaceSpec,
  instances: readonly PlacedInstance[],
  placements: readonly Placement[],
  order: readonly string[],
): PlanViewModel {
  const byId = new Map(instances.map((instance) => [instance.instanceId, instance]));
  const orderIndex = new Map(order.map((id, index) => [id, index]));
  const counts = new Map<string, number>();
  for (const instance of instances)
    counts.set(instance.itemTypeId, (counts.get(instance.itemTypeId) ?? 0) + 1);
  const boxes: ViewBox[] = [];
  for (const placement of placements) {
    const instance = byId.get(placement.instanceId);
    if (!instance) continue;
    const extents = applyRotation(
      instance.widthMm,
      instance.heightMm,
      instance.depthMm,
      placement.rotation >= 0 && placement.rotation <= 5 ? placement.rotation : 0,
    );
    boxes.push({
      id: instance.instanceId,
      label:
        (counts.get(instance.itemTypeId) ?? 1) > 1
          ? `${instance.label} #${instance.index}`
          : instance.label,
      color: instance.color,
      x: placement.x,
      y: placement.y,
      z: placement.z,
      ex: extents.x,
      ey: extents.y,
      ez: extents.z,
      sequenceIndex: orderIndex.get(instance.instanceId) ?? instance.sequenceIndex,
      fragile: instance.fragile,
      mustStayUpright: instance.mustStayUpright,
      unloadPriority: instance.unloadPriority,
      weightG: instance.weightG,
    });
  }
  boxes.sort((a, b) => a.sequenceIndex - b.sequenceIndex);
  return { space, boxes };
}

/** Human description of where a box sits, relative to the door (+Z) and the left wall (x = 0). */
export function describePosition(space: CargoSpaceSpec, box: ViewBox): string {
  const depthRatio = (box.z + box.ez / 2) / space.depthMm;
  const widthRatio = (box.x + box.ex / 2) / space.widthMm;
  const depth =
    depthRatio < 0.34 ? 'at the back' : depthRatio < 0.67 ? 'in the middle' : 'near the door';
  const side =
    widthRatio < 0.34 ? 'on the left' : widthRatio < 0.67 ? 'in the centre' : 'on the right';
  const level = box.y === 0 ? 'on the floor' : `stacked ${Math.round(box.y / 10)} cm up`;
  return `${depth}, ${side}, ${level}`;
}
