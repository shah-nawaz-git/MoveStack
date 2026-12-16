import type { LengthUnit, MassUnit, UnitSystem } from '../api/types';

export type { LengthUnit, MassUnit, UnitSystem };

/**
 * Exact conversions. User input is parsed as a decimal string into an integer numerator and a
 * power-of-ten denominator so no binary floating-point rounding can leak into canonical values.
 * Rounding is half away from zero, matching the server (`MidpointRounding.AwayFromZero`).
 */
function fraction(value: number | string): [bigint, bigint] {
  const text = String(value).trim().replace(',', '.');
  if (!/^\d+(?:\.\d+)?$/.test(text)) throw new RangeError(`"${text}" is not a plain decimal`);
  const [whole = '0', decimals = ''] = text.split('.');
  return [BigInt(whole + decimals), 10n ** BigInt(decimals.length)];
}

function divideRounded(numerator: bigint, denominator: bigint): number {
  return Number((numerator * 2n + denominator) / (2n * denominator));
}

export function toMm(value: number | string, unit: LengthUnit): number {
  const [n, d] = fraction(value);
  switch (unit) {
    case 'mm':
      return divideRounded(n, d);
    case 'cm':
      return divideRounded(n * 10n, d);
    case 'm':
      return divideRounded(n * 1000n, d);
    case 'in':
    case 'ft_in':
      return divideRounded(n * 254n, d * 10n);
  }
}

export function toG(value: number | string, unit: MassUnit): number {
  const [n, d] = fraction(value);
  switch (unit) {
    case 'g':
      return divideRounded(n, d);
    case 'kg':
      return divideRounded(n * 1000n, d);
    case 'lb':
      return divideRounded(n * 45_359_237n, d * 100_000n);
  }
}

/** Canonical → display value (full precision, never used as a source of truth). */
export function fromMm(mm: number, unit: LengthUnit): number {
  switch (unit) {
    case 'mm':
      return mm;
    case 'cm':
      return mm / 10;
    case 'm':
      return mm / 1000;
    case 'in':
    case 'ft_in':
      return mm / 25.4;
  }
}

export function fromG(g: number, unit: MassUnit): number {
  switch (unit) {
    case 'g':
      return g;
    case 'kg':
      return g / 1000;
    case 'lb':
      return g / 453.59237;
  }
}

const trimZeros = (text: string) =>
  text.includes('.') ? text.replace(/0+$/, '').replace(/\.$/, '') : text;

function fixed(value: number, digits: number): string {
  return trimZeros(value.toFixed(digits));
}

/** Compact human-readable length: "45 cm", "1.25 m", "3′ 2″" (imperial rounds to whole inches). */
export function formatLength(mm: number, system: UnitSystem): string {
  if (system === 'metric') {
    if (mm >= 10_000) return `${fixed(mm / 1000, 2)} m`;
    if (mm >= 1000) return `${fixed(mm / 1000, 2)} m`;
    return `${fixed(mm / 10, 1)} cm`;
  }
  const inches = mm / 25.4;
  if (inches < 12) return `${fixed(inches, 1)}″`;
  const whole = Math.round(inches);
  return `${Math.floor(whole / 12)}′ ${whole % 12}″`;
}

/** Full-precision length used in editors so switching units never loses information. */
export function formatLengthExact(mm: number, unit: LengthUnit): string {
  const value = fromMm(mm, unit);
  return trimZeros(value.toFixed(unit === 'mm' ? 0 : 6)) || '0';
}

export function formatMass(g: number, system: UnitSystem): string {
  if (system === 'metric') return g >= 1000 ? `${fixed(g / 1000, 1)} kg` : `${g} g`;
  return `${fixed(g / 453.59237, 1)} lb`;
}

export function formatVolume(mm3: number, system: UnitSystem): string {
  if (system === 'metric') return `${fixed(mm3 / 1e9, 2)} m³`;
  return `${fixed(mm3 / 28_316_846.592, 1)} ft³`;
}

export function formatPercent(ratio: number): string {
  return `${Math.round(ratio * 100)}%`;
}

export const defaultLengthUnit = (system: UnitSystem): LengthUnit =>
  system === 'metric' ? 'cm' : 'in';
export const defaultMassUnit = (system: UnitSystem): MassUnit =>
  system === 'metric' ? 'kg' : 'lb';

export interface ParsedMeasurement {
  value: string;
  unit?: LengthUnit | MassUnit;
}

const unitAliases: Record<string, LengthUnit | MassUnit> = {
  mm: 'mm',
  cm: 'cm',
  m: 'm',
  in: 'in',
  '"': 'in',
  '″': 'in',
  ft: 'ft_in',
  "'": 'ft_in',
  '′': 'ft_in',
  lb: 'lb',
  lbs: 'lb',
  kg: 'kg',
  g: 'g',
};

/**
 * Strict parser for measurement fields. Accepts a plain decimal (either `.` or `,` as the single
 * decimal separator) with an optional unit suffix, or feet-and-inches (`5'10"`, `5 ft 10 in`).
 * Rejects exponent notation, negatives, thousands separators and anything with two separators.
 */
export function parseMeasurementInput(text: string): ParsedMeasurement | null {
  const value = text.trim().toLowerCase();
  if (value.length === 0 || /[e+-]/.test(value)) return null;
  if ((value.match(/[.,]/g) ?? []).length > 1) return null;

  const feetInches = value.match(/^(\d+)\s*(?:'|′|ft)\s*(?:(\d+(?:[.,]\d+)?)\s*(?:"|″|in)?)?$/);
  if (feetInches) {
    const feet = Number(feetInches[1]);
    const inches = Number((feetInches[2] ?? '0').replace(',', '.'));
    return { value: String(feet * 12 + inches), unit: 'ft_in' };
  }

  const plain = value.match(/^(\d+(?:[.,]\d+)?)\s*([a-z"″'′]*)$/);
  if (!plain) return null;
  const [, number = '', suffix = ''] = plain;
  if (suffix.length === 0) return { value: number.replace(',', '.') };
  const unit = unitAliases[suffix];
  return unit ? { value: number.replace(',', '.'), unit } : null;
}

/** Parses text in the given unit, returning canonical millimetres or null when invalid. */
export function parseLengthToMm(text: string, fallbackUnit: LengthUnit): number | null {
  const parsed = parseMeasurementInput(text);
  if (!parsed) return null;
  const unit = (parsed.unit ?? fallbackUnit) as LengthUnit;
  if (!['mm', 'cm', 'm', 'in', 'ft_in'].includes(unit)) return null;
  try {
    return toMm(parsed.value, unit);
  } catch {
    return null;
  }
}

export function parseMassToG(text: string, fallbackUnit: MassUnit): number | null {
  const parsed = parseMeasurementInput(text);
  if (!parsed) return null;
  const unit = (parsed.unit ?? fallbackUnit) as MassUnit;
  if (!['g', 'kg', 'lb'].includes(unit)) return null;
  try {
    return toG(parsed.value, unit);
  } catch {
    return null;
  }
}
