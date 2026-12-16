import { useMemo, useState } from 'react';
import { Plus } from 'lucide-react';
import type { ItemPreset, ItemTypeDetail, UnitSystem } from '../../api/types';
import { ColorDot, Input } from '../../components/ui';
import { formatLength } from '../../units';
import styles from './items.module.css';

const categories: { id: ItemPreset['category'] | 'all'; label: string }[] = [
  { id: 'all', label: 'All' },
  { id: 'boxes', label: 'Boxes' },
  { id: 'furniture', label: 'Furniture' },
  { id: 'appliances', label: 'Appliances' },
  { id: 'other', label: 'Other' },
];

interface PresetPickerProps {
  presets: ItemPreset[];
  items: ItemTypeDetail[];
  system: UnitSystem;
  onPick: (preset: ItemPreset) => void;
  disabled?: boolean;
}

/** Chips add one of the preset; clicking again increments the existing item's quantity. */
export function PresetPicker({ presets, items, system, onPick, disabled }: PresetPickerProps) {
  const [category, setCategory] = useState<ItemPreset['category'] | 'all'>('all');
  const [search, setSearch] = useState('');
  const counts = useMemo(() => {
    const map = new Map<string, number>();
    for (const item of items)
      map.set(item.label.toLowerCase(), (map.get(item.label.toLowerCase()) ?? 0) + item.quantity);
    return map;
  }, [items]);
  const visible = presets.filter(
    (preset) =>
      (category === 'all' || preset.category === category) &&
      (search.trim().length === 0 ||
        preset.label.toLowerCase().includes(search.trim().toLowerCase())),
  );

  return (
    <div className="stack" style={{ gap: 'var(--space-3)' }}>
      <div className={styles.presetToolbar}>
        <div className={styles.filter} role="group" aria-label="Preset category">
          {categories.map((entry) => (
            <button
              key={entry.id}
              type="button"
              className={styles.filterButton}
              aria-pressed={category === entry.id}
              onClick={() => setCategory(entry.id)}
            >
              {entry.label}
            </button>
          ))}
        </div>
        <Input
          type="search"
          placeholder="Search presets"
          aria-label="Search presets"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          style={{ maxWidth: '16rem' }}
        />
      </div>
      <ul className={styles.chips} aria-label="Item presets">
        {visible.map((preset) => {
          const count = counts.get(preset.label.toLowerCase()) ?? 0;
          return (
            <li key={preset.id}>
              <button
                type="button"
                className={styles.chip}
                disabled={disabled}
                onClick={() => onPick(preset)}
                aria-label={`Add ${preset.label}, ${formatLength(preset.widthMm, system)} by ${formatLength(preset.heightMm, system)} by ${formatLength(preset.depthMm, system)}${count > 0 ? `, ${count} added` : ''}`}
              >
                <ColorDot color={preset.color} />
                {preset.label}
                <span className="muted mono" aria-hidden="true">
                  {formatLength(preset.widthMm, system)}
                </span>
                {count > 0 ? (
                  <span className={styles.chipCount} aria-hidden="true">
                    {count}
                  </span>
                ) : (
                  <Plus size={14} aria-hidden="true" />
                )}
              </button>
            </li>
          );
        })}
        {visible.length === 0 ? <li className="muted small">No presets match.</li> : null}
      </ul>
    </div>
  );
}
