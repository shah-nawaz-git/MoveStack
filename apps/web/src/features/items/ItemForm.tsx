import { useRef, useState, type FormEvent } from 'react';
import type { UnitSystem, UnloadPriority } from '../../api/types';
import { Button, Field, FieldInput, FieldSelect, FieldTextarea, Switch } from '../../components/ui';
import { priorityHelp, priorityLabels } from '../../lib/format';
import { MeasurementInput } from '../MeasurementInput';
import { itemPalette, validateItemDraft, type ItemDraft, type ItemDraftErrors } from './itemDraft';
import styles from './items.module.css';

interface ItemFormProps {
  draft: ItemDraft;
  onChange: (draft: ItemDraft) => void;
  onSubmit: (draft: ItemDraft) => Promise<void> | void;
  onCancel?: () => void;
  submitLabel: string;
  system: UnitSystem;
  remainingInstances: number;
  busy?: boolean | undefined;
  serverErrors?: Record<string, string[]> | undefined;
  showRules?: boolean | undefined;
}

/**
 * Fast keyboard entry: Tab through name → W → H → D → weight → quantity, Enter submits from any
 * field, and focus returns to the name so a second item can be typed immediately.
 */
export function ItemForm({
  draft,
  onChange,
  onSubmit,
  onCancel,
  submitLabel,
  system,
  remainingInstances,
  busy,
  serverErrors = {},
  showRules = true,
}: ItemFormProps) {
  const [showErrors, setShowErrors] = useState(false);
  const labelRef = useRef<HTMLInputElement>(null);
  const errors: ItemDraftErrors = { ...validateItemDraft(draft, remainingInstances) };
  for (const [key, messages] of Object.entries(serverErrors)) {
    const field = key as keyof ItemDraftErrors;
    if (messages[0]) errors[field] = messages[0];
  }
  const error = (key: keyof ItemDraft) => (showErrors ? errors[key] : undefined);
  const update = (patch: Partial<ItemDraft>) => onChange({ ...draft, ...patch });

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setShowErrors(true);
    if (Object.keys(validateItemDraft(draft, remainingInstances)).length > 0) return;
    await onSubmit(draft);
    setShowErrors(false);
    labelRef.current?.focus();
  };

  return (
    <form className={styles.form} onSubmit={(event) => void submit(event)} noValidate>
      <div className={styles.formGrid}>
        <Field label="Item name" required error={error('label')} className={styles.spanTwo}>
          <FieldInput
            ref={labelRef}
            value={draft.label}
            onChange={(event) => update({ label: event.target.value })}
            maxLength={80}
            placeholder="e.g. Kitchen box"
          />
        </Field>
        <Field label="Quantity" required error={error('quantity')}>
          <FieldInput
            type="number"
            inputMode="numeric"
            min={1}
            max={100}
            mono
            value={draft.quantity}
            onChange={(event) => update({ quantity: Number(event.target.value) })}
          />
        </Field>
        <Field label="Width" required error={error('widthMm')}>
          <MeasurementInput
            kind="length"
            value={draft.widthMm}
            onChange={(value) => update({ widthMm: value })}
            system={system}
            unitLabel="Width unit"
          />
        </Field>
        <Field label="Height" required error={error('heightMm')}>
          <MeasurementInput
            kind="length"
            value={draft.heightMm}
            onChange={(value) => update({ heightMm: value })}
            system={system}
            unitLabel="Height unit"
          />
        </Field>
        <Field label="Depth" required error={error('depthMm')}>
          <MeasurementInput
            kind="length"
            value={draft.depthMm}
            onChange={(value) => update({ depthMm: value })}
            system={system}
            unitLabel="Depth unit"
          />
        </Field>
        <Field label="Weight (each)" required error={error('weightG')}>
          <MeasurementInput
            kind="mass"
            value={draft.weightG}
            onChange={(value) => update({ weightG: value })}
            system={system}
            unitLabel="Weight unit"
          />
        </Field>
        <Field label="Colour" hint="Used in the 3D plan and checklist.">
          <div className={styles.palette} role="radiogroup" aria-label="Colour">
            {itemPalette.map((color) => (
              <button
                key={color}
                type="button"
                role="radio"
                aria-checked={draft.color === color}
                aria-label={`Colour ${color}`}
                className={styles.swatch}
                style={{ background: color }}
                data-selected={draft.color === color || undefined}
                onClick={() => update({ color })}
              />
            ))}
          </div>
        </Field>
      </div>

      {showRules ? (
        <fieldset className={styles.rules}>
          <legend className={styles.legend}>Handling rules</legend>
          <Switch
            label="Must stay upright"
            hint="Never laid on its side (TVs, fridges, wardrobe boxes)."
            checked={draft.mustStayUpright}
            onCheckedChange={(value) => update({ mustStayUpright: value })}
          />
          <Switch
            label="Fragile"
            hint="Nothing is stacked on it and it is flagged in the checklist."
            checked={draft.fragile}
            onCheckedChange={(value) =>
              update({ fragile: value, canHaveItemsOnTop: value ? false : draft.canHaveItemsOnTop })
            }
          />
          <Switch
            label="Others may stack on top"
            hint="Turn off for chairs, mattresses, bicycles and anything soft."
            checked={draft.canHaveItemsOnTop && !draft.fragile}
            disabled={draft.fragile}
            onCheckedChange={(value) => update({ canHaveItemsOnTop: value })}
          />
          {draft.canHaveItemsOnTop && !draft.fragile ? (
            <Field
              label="Maximum load on top"
              hint="Optional. Total weight this item can carry."
              error={error('maxSupportedLoadG')}
            >
              <MeasurementInput
                kind="mass"
                value={draft.maxSupportedLoadG}
                onChange={(value) => update({ maxSupportedLoadG: value })}
                system={system}
                unitLabel="Load unit"
              />
            </Field>
          ) : null}
          <Field label="When do you need it?" hint={priorityHelp[draft.unloadPriority]}>
            <FieldSelect
              value={draft.unloadPriority}
              onChange={(event) => update({ unloadPriority: event.target.value as UnloadPriority })}
            >
              {(Object.keys(priorityLabels) as UnloadPriority[]).map((priority) => (
                <option key={priority} value={priority}>
                  {priorityLabels[priority]}
                </option>
              ))}
            </FieldSelect>
          </Field>
          <Field
            label="Notes"
            hint="Private to you; never included in share links."
            error={error('notes')}
          >
            <FieldTextarea
              value={draft.notes}
              onChange={(event) => update({ notes: event.target.value })}
              maxLength={500}
              rows={2}
            />
          </Field>
        </fieldset>
      ) : null}

      <div className="row">
        <Button type="submit" loading={busy}>
          {submitLabel}
        </Button>
        {onCancel ? (
          <Button type="button" variant="ghost" onClick={onCancel}>
            Cancel
          </Button>
        ) : null}
        <span className="muted small">Press Enter to add and keep typing.</span>
      </div>
    </form>
  );
}
