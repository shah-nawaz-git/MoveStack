import type { UnitSystem } from '../../api/types';
import { formatLength, formatMass } from '../../units';
import { describePosition, type PlanViewModel } from './planView';
import styles from './plan.module.css';

interface PlanTextualProps {
  model: PlanViewModel;
  system: UnitSystem;
  currentStep?: number | undefined;
  onSelect?: ((id: string) => void) | undefined;
  selectedId?: string | null | undefined;
}

/**
 * Ordered textual description of the loading sequence — the screen-reader and print
 * representation of the exact persisted plan.
 */
export function PlanTextual({
  model,
  system,
  currentStep,
  onSelect,
  selectedId,
}: PlanTextualProps) {
  const { space, boxes } = model;
  return (
    <section className={styles.textual} aria-label="Loading sequence as text">
      <p className="muted small">
        Space {formatLength(space.widthMm, system)} wide × {formatLength(space.heightMm, system)}{' '}
        high × {formatLength(space.depthMm, system)} deep. The door is on the front face; positions
        are measured from the back-left floor corner.
      </p>
      <ol className={styles.textualList}>
        {boxes.map((box, index) => {
          const current = currentStep !== undefined && index === currentStep;
          return (
            <li
              key={box.id}
              aria-current={current ? 'step' : undefined}
              data-selected={box.id === selectedId || undefined}
            >
              {onSelect ? (
                <button
                  type="button"
                  className={styles.textualButton}
                  onClick={() => onSelect(box.id)}
                  aria-pressed={box.id === selectedId}
                >
                  <strong>{box.label}</strong>
                </button>
              ) : (
                <strong>{box.label}</strong>
              )}{' '}
              — {describePosition(space, box)}; {formatLength(box.x, system)} from the left,{' '}
              {formatLength(box.z, system)} from the back, {formatLength(box.y, system)} up.
              Footprint {formatLength(box.ex, system)} × {formatLength(box.ez, system)},{' '}
              {formatLength(box.ey, system)} tall, {formatMass(box.weightG, system)}.
              {box.fragile ? ' Fragile.' : ''}
              {box.mustStayUpright ? ' Keep upright.' : ''}
              {box.unloadPriority === 'needFirst' ? ' Needed first at the destination.' : ''}
              {box.unloadPriority === 'needLast' ? ' Needed last at the destination.' : ''}
            </li>
          );
        })}
      </ol>
    </section>
  );
}
