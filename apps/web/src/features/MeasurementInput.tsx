import { useState } from 'react';
import type { LengthUnit, MassUnit, UnitSystem } from '../api/types';
import { InputGroup, Select, Input, useFieldProps } from '../components/ui';
import {
  defaultLengthUnit,
  defaultMassUnit,
  formatLengthExact,
  fromG,
  parseLengthToMm,
  parseMassToG,
} from '../units';

const lengthUnits: { value: LengthUnit; label: string }[] = [
  { value: 'mm', label: 'mm' },
  { value: 'cm', label: 'cm' },
  { value: 'm', label: 'm' },
  { value: 'in', label: 'in' },
  { value: 'ft_in', label: 'ft+in' },
];

const massUnits: { value: MassUnit; label: string }[] = [
  { value: 'g', label: 'g' },
  { value: 'kg', label: 'kg' },
  { value: 'lb', label: 'lb' },
];

interface MeasurementInputProps {
  kind: 'length' | 'mass';
  /** Canonical value (mm or g) or null when empty. */
  value: number | null;
  onChange: (canonical: number | null, raw: string) => void;
  system: UnitSystem;
  placeholder?: string | undefined;
  unitLabel: string;
}

function toText(
  kind: 'length' | 'mass',
  canonical: number | null,
  unit: LengthUnit | MassUnit,
): string {
  if (canonical === null) return '';
  if (kind === 'length') return formatLengthExact(canonical, unit as LengthUnit);
  const value = fromG(canonical, unit as MassUnit);
  return String(Number(value.toFixed(unit === 'g' ? 0 : 5)));
}

/**
 * Text field plus unit selector. The canonical integer is the only state that leaves this
 * component; switching the unit re-renders the text from the canonical value, so toggling units
 * back and forth never accumulates rounding error.
 */
export function MeasurementInput({
  kind,
  value,
  onChange,
  system,
  placeholder,
  unitLabel,
}: MeasurementInputProps) {
  const [unit, setUnit] = useState<LengthUnit | MassUnit>(
    kind === 'length' ? defaultLengthUnit(system) : defaultMassUnit(system),
  );
  const [text, setText] = useState(() => toText(kind, value, unit));
  const [lastCanonical, setLastCanonical] = useState(value);
  const [lastSystem, setLastSystem] = useState(system);
  const fieldProps = useFieldProps();

  if (lastSystem !== system) {
    // Unit system switched: re-render the same canonical value in the new default unit.
    const preferred = kind === 'length' ? defaultLengthUnit(system) : defaultMassUnit(system);
    setLastSystem(system);
    setUnit(preferred);
    setText(toText(kind, value, preferred));
  }

  if (value !== lastCanonical) {
    // External change (e.g. preset applied): reflect it in the text.
    setLastCanonical(value);
    setText(toText(kind, value, unit));
  }

  const commit = (nextText: string, nextUnit: LengthUnit | MassUnit) => {
    if (nextText.trim().length === 0) {
      setLastCanonical(null);
      onChange(null, nextText);
      return;
    }
    const canonical =
      kind === 'length'
        ? parseLengthToMm(nextText, nextUnit as LengthUnit)
        : parseMassToG(nextText, nextUnit as MassUnit);
    setLastCanonical(canonical);
    onChange(canonical, nextText);
  };

  return (
    <InputGroup>
      <Input
        {...fieldProps}
        mono
        inputMode="decimal"
        autoComplete="off"
        value={text}
        placeholder={placeholder}
        onChange={(event) => {
          setText(event.target.value);
          commit(event.target.value, unit);
        }}
      />
      <Select
        aria-label={unitLabel}
        value={unit}
        onChange={(event) => {
          const nextUnit = event.target.value as LengthUnit | MassUnit;
          setUnit(nextUnit);
          setText(toText(kind, value, nextUnit));
        }}
      >
        {(kind === 'length' ? lengthUnits : massUnits).map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </Select>
    </InputGroup>
  );
}
