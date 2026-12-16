import type { ExpansionPreview, ProjectDetail, UnitSystem } from '../../api/types';
import { Alert, Meter, Skeleton } from '../../components/ui';
import { formatLength, formatMass, formatVolume } from '../../units';
import styles from './items.module.css';

export function CapacityPanel({
  project,
  expansion,
  system,
}: {
  project: ProjectDetail;
  expansion: ExpansionPreview | undefined;
  system: UnitSystem;
}) {
  const space = project.cargoSpace;
  return (
    <aside className={styles.capacity} aria-label="Capacity">
      <div>
        <p className="eyebrow">Space</p>
        <strong>{space.name}</strong>
        <div className="muted small mono">
          {formatLength(space.widthMm, system)} × {formatLength(space.heightMm, system)} ×{' '}
          {formatLength(space.depthMm, system)}
        </div>
        <div className="muted small">
          Door {formatLength(space.doorWidthMm, system)} ×{' '}
          {formatLength(space.doorHeightMm, system)}
          {space.maxPayloadG ? ` · payload ${formatMass(space.maxPayloadG, system)}` : ''}
        </div>
      </div>
      {expansion ? (
        <>
          <Meter
            label="Volume"
            value={expansion.volumeRatio}
            detail={`${formatVolume(expansion.totalVolumeMm3, system)} of ${formatVolume(expansion.spaceVolumeMm3, system)}`}
          />
          {expansion.payloadRatio != null && space.maxPayloadG ? (
            <Meter
              label="Payload"
              value={expansion.payloadRatio}
              detail={`${formatMass(expansion.totalWeightG, system)} of ${formatMass(space.maxPayloadG, system)}`}
            />
          ) : (
            <div className={styles.stat}>
              <span>Total weight</span>
              <span className="mono">{formatMass(expansion.totalWeightG, system)}</span>
            </div>
          )}
          <div className={styles.stat}>
            <span>Items to load</span>
            <span className="mono">{expansion.totalInstances} / 100</span>
          </div>
          {expansion.volumeRatio > 0.75 ? (
            <Alert tone="warning">
              Boxes rarely pack tighter than about 75% of the volume. Expect some items to be left
              out, or choose a bigger space.
            </Alert>
          ) : null}
          {expansion.oversized.length > 0 ? (
            <Alert tone="danger" title="Will not fit">
              <ul className={styles.oversized}>
                {expansion.oversized.map((entry) => (
                  <li key={entry.itemTypeId}>
                    {entry.label} —{' '}
                    {entry.reason === 'interior'
                      ? 'larger than the interior in every orientation'
                      : 'cannot pass through the door'}
                  </li>
                ))}
              </ul>
            </Alert>
          ) : null}
        </>
      ) : (
        <Skeleton height={48} />
      )}
      <p className="faint small">
        Items are treated as rectangular boxes. Irregular things like bicycles and plants are
        planned by their bounding box.
      </p>
    </aside>
  );
}
