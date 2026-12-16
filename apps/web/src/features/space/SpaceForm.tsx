import { useMemo, useState } from 'react';
import type { CargoSpaceInput, CargoSpacePreset, UnitSystem } from '../../api/types';
import { Alert, Badge, Field, FieldInput, RadioCards } from '../../components/ui';
import { formatLength, formatMass } from '../../units';
import { MeasurementInput } from '../MeasurementInput';
import styles from './SpaceForm.module.css';

export interface SpaceDraft {
  presetId: string | 'custom';
  name: string;
  widthMm: number | null;
  heightMm: number | null;
  depthMm: number | null;
  doorWidthMm: number | null;
  doorHeightMm: number | null;
  maxPayloadG: number | null;
}

export const emptySpaceDraft: SpaceDraft = {
  presetId: 'custom',
  name: '',
  widthMm: null,
  heightMm: null,
  depthMm: null,
  doorWidthMm: null,
  doorHeightMm: null,
  maxPayloadG: null,
};

export function draftFromPreset(preset: CargoSpacePreset): SpaceDraft {
  return {
    presetId: preset.id,
    name: preset.name,
    widthMm: preset.widthMm,
    heightMm: preset.heightMm,
    depthMm: preset.depthMm,
    doorWidthMm: preset.doorWidthMm,
    doorHeightMm: preset.doorHeightMm,
    maxPayloadG: preset.maxPayloadG ?? null,
  };
}

export type SpaceDraftErrors = Partial<Record<keyof SpaceDraft, string>>;

export function validateSpaceDraft(draft: SpaceDraft): SpaceDraftErrors {
  const errors: SpaceDraftErrors = {};
  if (draft.name.trim().length === 0) errors.name = 'Give the space a name.';
  if (draft.name.length > 120) errors.name = 'Names are limited to 120 characters.';
  for (const key of ['widthMm', 'heightMm', 'depthMm'] as const) {
    const value = draft[key];
    if (value === null) errors[key] = 'Required.';
    else if (value < 100 || value > 30_000) errors[key] = 'Between 10 cm and 30 m.';
  }
  if (draft.doorWidthMm !== null && draft.widthMm !== null && draft.doorWidthMm > draft.widthMm)
    errors.doorWidthMm = 'The door cannot be wider than the interior.';
  if (draft.doorHeightMm !== null && draft.heightMm !== null && draft.doorHeightMm > draft.heightMm)
    errors.doorHeightMm = 'The door cannot be taller than the interior.';
  if (draft.doorWidthMm !== null && draft.doorWidthMm < 100) errors.doorWidthMm = 'At least 10 cm.';
  if (draft.doorHeightMm !== null && draft.doorHeightMm < 100)
    errors.doorHeightMm = 'At least 10 cm.';
  if (draft.maxPayloadG !== null && (draft.maxPayloadG < 1000 || draft.maxPayloadG > 100_000_000))
    errors.maxPayloadG = 'Between 1 kg and 100 t.';
  return errors;
}

export function toCargoSpaceInput(draft: SpaceDraft): CargoSpaceInput {
  const mm = (value: number) => ({ value, unit: 'mm' as const });
  return {
    name: draft.name.trim(),
    presetId: draft.presetId === 'custom' ? null : draft.presetId,
    width: mm(draft.widthMm ?? 0),
    height: mm(draft.heightMm ?? 0),
    depth: mm(draft.depthMm ?? 0),
    maxPayload: draft.maxPayloadG === null ? null : { value: draft.maxPayloadG, unit: 'g' },
    doorWidth: draft.doorWidthMm === null ? null : mm(draft.doorWidthMm),
    doorHeight: draft.doorHeightMm === null ? null : mm(draft.doorHeightMm),
  };
}

interface SpaceFormProps {
  presets: CargoSpacePreset[];
  disclaimer: string;
  draft: SpaceDraft;
  onChange: (draft: SpaceDraft) => void;
  errors: SpaceDraftErrors;
  system: UnitSystem;
  showErrors: boolean;
}

const categoryLabels = { van: 'Vans', storage: 'Storage units', room: 'Rooms' } as const;

export function SpaceForm({
  presets,
  disclaimer,
  draft,
  onChange,
  errors,
  system,
  showErrors,
}: SpaceFormProps) {
  const [customOpen, setCustomOpen] = useState(draft.presetId === 'custom');
  const grouped = useMemo(() => {
    const groups = new Map<CargoSpacePreset['category'], CargoSpacePreset[]>();
    for (const preset of presets)
      groups.set(preset.category, [...(groups.get(preset.category) ?? []), preset]);
    return [...groups.entries()];
  }, [presets]);

  const update = (patch: Partial<SpaceDraft>) => onChange({ ...draft, ...patch });
  const error = (key: keyof SpaceDraft) => (showErrors ? errors[key] : undefined);

  return (
    <div className="stack" style={{ gap: 'var(--space-6)' }}>
      <Alert tone="neutral">{disclaimer}</Alert>
      {grouped.map(([category, items]) => (
        <section key={category} className="stack" style={{ gap: 'var(--space-2)' }}>
          <h3 className={styles.groupTitle}>{categoryLabels[category]}</h3>
          <RadioCards
            ariaLabel={categoryLabels[category]}
            value={draft.presetId}
            onValueChange={(value) => {
              const preset = presets.find((candidate) => candidate.id === value);
              if (preset) {
                setCustomOpen(false);
                onChange(draftFromPreset(preset));
              }
            }}
            items={items.map((preset) => ({
              value: preset.id,
              label: preset.name,
              description: (
                <span className={styles.dims}>
                  <span className="mono">
                    {formatLength(preset.widthMm, system)} × {formatLength(preset.heightMm, system)}{' '}
                    × {formatLength(preset.depthMm, system)}
                  </span>
                  {preset.maxPayloadG ? (
                    <Badge>{formatMass(preset.maxPayloadG, system)} payload</Badge>
                  ) : null}
                </span>
              ),
            }))}
          />
        </section>
      ))}

      <section className="stack" style={{ gap: 'var(--space-3)' }}>
        <h3 className={styles.groupTitle}>Measured it yourself?</h3>
        <RadioCards
          ariaLabel="Custom dimensions"
          value={draft.presetId === 'custom' ? 'custom' : ''}
          onValueChange={() => {
            setCustomOpen(true);
            onChange({ ...draft, presetId: 'custom', name: draft.name || 'My space' });
          }}
          items={[
            {
              value: 'custom',
              label: 'Custom dimensions',
              description: 'Enter the interior and door measurements',
            },
          ]}
        />
      </section>

      {(customOpen || draft.presetId !== 'custom') && (
        <section className={styles.fields} aria-label="Space dimensions">
          <Field label="Name" required error={error('name')} className={styles.full}>
            <FieldInput
              value={draft.name}
              onChange={(event) => update({ name: event.target.value })}
              maxLength={120}
            />
          </Field>
          <Field
            label="Interior width"
            required
            error={error('widthMm')}
            hint="Wall to wall, at the narrowest point."
          >
            <MeasurementInput
              kind="length"
              value={draft.widthMm}
              onChange={(value) => update({ widthMm: value })}
              system={system}
              unitLabel="Width unit"
            />
          </Field>
          <Field
            label="Interior height"
            required
            error={error('heightMm')}
            hint="Floor to ceiling."
          >
            <MeasurementInput
              kind="length"
              value={draft.heightMm}
              onChange={(value) => update({ heightMm: value })}
              system={system}
              unitLabel="Height unit"
            />
          </Field>
          <Field
            label="Interior depth"
            required
            error={error('depthMm')}
            hint="From the back wall to the door."
          >
            <MeasurementInput
              kind="length"
              value={draft.depthMm}
              onChange={(value) => update({ depthMm: value })}
              system={system}
              unitLabel="Depth unit"
            />
          </Field>
          <Field
            label="Maximum payload"
            error={error('maxPayloadG')}
            hint="Optional. Leave empty for a storage unit or room."
          >
            <MeasurementInput
              kind="mass"
              value={draft.maxPayloadG}
              onChange={(value) => update({ maxPayloadG: value })}
              system={system}
              unitLabel="Payload unit"
            />
          </Field>
          <Field
            label="Door width"
            error={error('doorWidthMm')}
            hint="Optional; defaults to the interior width."
          >
            <MeasurementInput
              kind="length"
              value={draft.doorWidthMm}
              onChange={(value) => update({ doorWidthMm: value })}
              system={system}
              unitLabel="Door width unit"
            />
          </Field>
          <Field
            label="Door height"
            error={error('doorHeightMm')}
            hint="Optional; defaults to the interior height."
          >
            <MeasurementInput
              kind="length"
              value={draft.doorHeightMm}
              onChange={(value) => update({ doorHeightMm: value })}
              system={system}
              unitLabel="Door height unit"
            />
          </Field>
        </section>
      )}
    </div>
  );
}
