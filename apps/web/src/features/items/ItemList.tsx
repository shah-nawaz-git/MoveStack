import { useState } from 'react';
import { Minus, Pencil, Plus, Trash2 } from 'lucide-react';
import type { ItemTypeDetail, UnitSystem } from '../../api/types';
import { Badge, ColorDot, EmptyState, IconButton } from '../../components/ui';
import { priorityLabels } from '../../lib/format';
import { formatLength, formatMass } from '../../units';
import styles from './items.module.css';

interface ItemListProps {
  items: ItemTypeDetail[];
  system: UnitSystem;
  oversized: Map<string, 'interior' | 'door'>;
  remainingInstances: number;
  onQuantity: (item: ItemTypeDetail, quantity: number) => void;
  onEdit: (item: ItemTypeDetail) => void;
  onDelete: (item: ItemTypeDetail) => void;
  busy?: boolean;
}

export function ItemList({
  items,
  system,
  oversized,
  remainingInstances,
  onQuantity,
  onEdit,
  onDelete,
  busy,
}: ItemListProps) {
  if (items.length === 0) {
    return (
      <EmptyState title="No items yet">
        Pick a preset above or describe your own item. You can change anything later.
      </EmptyState>
    );
  }
  return (
    <ul className={styles.list} aria-label="Items in this project">
      {items.map((item) => (
        <ItemRow
          key={item.id}
          item={item}
          system={system}
          oversized={oversized.get(item.id)}
          canIncrement={remainingInstances > 0}
          onQuantity={(quantity) => onQuantity(item, quantity)}
          onEdit={() => onEdit(item)}
          onDelete={() => onDelete(item)}
          busy={busy}
        />
      ))}
    </ul>
  );
}

function ItemRow({
  item,
  system,
  oversized,
  canIncrement,
  onQuantity,
  onEdit,
  onDelete,
  busy,
}: {
  item: ItemTypeDetail;
  system: UnitSystem;
  oversized: 'interior' | 'door' | undefined;
  canIncrement: boolean;
  onQuantity: (quantity: number) => void;
  onEdit: () => void;
  onDelete: () => void;
  busy?: boolean | undefined;
}) {
  const [draft, setDraft] = useState<string | null>(null);
  const commit = () => {
    if (draft === null) return;
    const value = Number(draft);
    setDraft(null);
    if (Number.isInteger(value) && value >= 1 && value <= 100 && value !== item.quantity)
      onQuantity(value);
  };
  return (
    <li className={styles.item}>
      <ColorDot color={item.color} />
      <div className={styles.itemMain}>
        <div className={styles.itemTitle}>
          <span>{item.label}</span>
          {item.mustStayUpright ? <Badge>Upright</Badge> : null}
          {item.fragile ? <Badge tone="warning">Fragile</Badge> : null}
          {!item.canHaveItemsOnTop && !item.fragile ? <Badge>Nothing on top</Badge> : null}
          {item.unloadPriority !== 'normal' ? (
            <Badge tone="accent">{priorityLabels[item.unloadPriority]}</Badge>
          ) : null}
          {oversized ? (
            <Badge tone="danger">
              {oversized === 'interior' ? 'Too big for the space' : 'Will not fit the door'}
            </Badge>
          ) : null}
        </div>
        <div className={styles.itemMeta}>
          <span className="mono">
            {formatLength(item.widthMm, system)} × {formatLength(item.heightMm, system)} ×{' '}
            {formatLength(item.depthMm, system)}
          </span>
          <span className="mono">{formatMass(item.weightG, system)} each</span>
          {item.maxSupportedLoadG ? (
            <span>carries up to {formatMass(item.maxSupportedLoadG, system)}</span>
          ) : null}
          {item.notes ? <span title={item.notes}>Note</span> : null}
        </div>
      </div>
      <div className={styles.itemActions}>
        <div className={styles.quantity} aria-label={`Quantity of ${item.label}`}>
          <button
            type="button"
            aria-label={`Remove one ${item.label}`}
            disabled={busy || item.quantity <= 1}
            onClick={() => onQuantity(item.quantity - 1)}
          >
            <Minus size={14} aria-hidden="true" />
          </button>
          <input
            aria-label={`${item.label} quantity`}
            inputMode="numeric"
            value={draft ?? item.quantity}
            onChange={(event) => setDraft(event.target.value)}
            onBlur={commit}
            onKeyDown={(event) => {
              if (event.key === 'Enter') commit();
            }}
          />
          <button
            type="button"
            aria-label={`Add one ${item.label}`}
            disabled={busy || !canIncrement || item.quantity >= 100}
            onClick={() => onQuantity(item.quantity + 1)}
          >
            <Plus size={14} aria-hidden="true" />
          </button>
        </div>
        <IconButton label={`Edit ${item.label}`} onClick={onEdit} disabled={busy}>
          <Pencil size={16} aria-hidden="true" />
        </IconButton>
        <IconButton label={`Delete ${item.label}`} onClick={onDelete} disabled={busy}>
          <Trash2 size={16} aria-hidden="true" />
        </IconButton>
      </div>
    </li>
  );
}
