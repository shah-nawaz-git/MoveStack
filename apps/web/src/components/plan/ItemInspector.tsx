import {
  ArrowDown,
  ArrowLeft,
  ArrowRight,
  ArrowUp,
  ChevronDown,
  ChevronUp,
  RotateCw,
} from 'lucide-react';
import type { PlacedInstance, UnitSystem } from '../../api/types';
import type { Issue } from '../../geometry';
import { priorityLabels } from '../../lib/format';
import { formatLength, formatMass } from '../../units';
import { Alert, Badge, IconButton, Kbd } from '../ui';
import type { ViewBox } from './planView';
import styles from './plan.module.css';

interface ItemInspectorProps {
  box: ViewBox | null;
  instance: PlacedInstance | null;
  issue: Issue | null;
  system: UnitSystem;
  editable: boolean;
  labelById: (id: string) => string;
  onNudge?: (axis: 'x' | 'y' | 'z', direction: 1 | -1, large: boolean) => void;
  onRotate?: () => void;
}

/** Selected-item details plus keyboard-friendly nudge/rotate controls for the editor. */
export function ItemInspector({
  box,
  instance,
  issue,
  system,
  editable,
  labelById,
  onNudge,
  onRotate,
}: ItemInspectorProps) {
  if (!box || !instance) {
    return (
      <aside className={styles.inspector} aria-label="Selected item">
        <h3>Nothing selected</h3>
        <p className="muted small">
          Click an item in the plan or in the text list to see its details
          {editable ? ' and move it' : ''}.
        </p>
        {editable ? (
          <p className="muted small">
            Keyboard: arrow keys move 1 cm, <Kbd>Shift</Kbd>+arrows 10 cm, <Kbd>PgUp</Kbd>/
            <Kbd>PgDn</Kbd> raise and lower, <Kbd>R</Kbd> rotates, <Kbd>Ctrl</Kbd>+<Kbd>Z</Kbd>{' '}
            undoes.
          </p>
        ) : null}
      </aside>
    );
  }
  return (
    <aside className={styles.inspector} aria-label={`Selected item: ${box.label}`}>
      <div className="row-between">
        <h3>{box.label}</h3>
        <Badge tone="accent">Step {box.sequenceIndex + 1}</Badge>
      </div>
      <div className="row">
        {instance.mustStayUpright ? <Badge>Upright</Badge> : null}
        {instance.fragile ? <Badge tone="warning">Fragile</Badge> : null}
        {!instance.canHaveItemsOnTop && !instance.fragile ? <Badge>Nothing on top</Badge> : null}
        {instance.unloadPriority !== 'normal' ? (
          <Badge tone="accent">{priorityLabels[instance.unloadPriority]}</Badge>
        ) : null}
      </div>
      {issue ? (
        <Alert tone="danger" role="alert">
          {issue.message}
        </Alert>
      ) : (
        <Alert tone="success" role="status">
          Placement is valid.
        </Alert>
      )}
      <dl className={styles.inspectorGrid}>
        <dt>Size (as placed)</dt>
        <dd>
          {formatLength(box.ex, system)} × {formatLength(box.ey, system)} ×{' '}
          {formatLength(box.ez, system)}
        </dd>
        <dt>Weight</dt>
        <dd>{formatMass(instance.weightG, system)}</dd>
        <dt>Position</dt>
        <dd>
          {formatLength(box.x, system)} from left · {formatLength(box.z, system)} from back ·{' '}
          {formatLength(box.y, system)} up
        </dd>
        <dt>Rotation</dt>
        <dd>orientation {instance.rotation}</dd>
        <dt>Resting on</dt>
        <dd>
          {box.y === 0
            ? 'the floor'
            : instance.supportedBy.length
              ? `${instance.supportedBy.map(labelById).join(', ')} (${instance.supportRatioPercent}% supported)`
              : 'nothing yet'}
        </dd>
        <dt>Carrying</dt>
        <dd>
          {instance.carriedLoadG > 0 ? formatMass(instance.carriedLoadG, system) : 'nothing'}
          {instance.maxSupportedLoadG
            ? ` of ${formatMass(instance.maxSupportedLoadG, system)} allowed`
            : ''}
        </dd>
      </dl>
      {editable && onNudge && onRotate ? (
        <div className="stack" style={{ gap: 'var(--space-2)' }}>
          <span className="small muted">Move (1 cm; hold Shift for 10 cm)</span>
          <div className={styles.nudgePad} role="group" aria-label="Move item">
            <span />
            <IconButton
              label="Move towards the back"
              variant="secondary"
              onClick={(event) => onNudge('z', -1, event.shiftKey)}
            >
              <ArrowUp size={16} aria-hidden="true" />
            </IconButton>
            <IconButton
              label="Raise"
              variant="secondary"
              onClick={(event) => onNudge('y', 1, event.shiftKey)}
            >
              <ChevronUp size={16} aria-hidden="true" />
            </IconButton>
            <IconButton
              label="Move left"
              variant="secondary"
              onClick={(event) => onNudge('x', -1, event.shiftKey)}
            >
              <ArrowLeft size={16} aria-hidden="true" />
            </IconButton>
            <IconButton
              label="Move towards the door"
              variant="secondary"
              onClick={(event) => onNudge('z', 1, event.shiftKey)}
            >
              <ArrowDown size={16} aria-hidden="true" />
            </IconButton>
            <IconButton
              label="Lower"
              variant="secondary"
              onClick={(event) => onNudge('y', -1, event.shiftKey)}
            >
              <ChevronDown size={16} aria-hidden="true" />
            </IconButton>
            <span />
            <IconButton
              label="Move right"
              variant="secondary"
              onClick={(event) => onNudge('x', 1, event.shiftKey)}
            >
              <ArrowRight size={16} aria-hidden="true" />
            </IconButton>
            <IconButton label="Rotate 90 degrees" variant="secondary" onClick={onRotate}>
              <RotateCw size={16} aria-hidden="true" />
            </IconButton>
          </div>
        </div>
      ) : null}
    </aside>
  );
}
