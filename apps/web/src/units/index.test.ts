import { describe, expect, it } from 'vitest';
import {
  formatLength,
  formatLengthExact,
  formatMass,
  parseLengthToMm,
  parseMassToG,
  parseMeasurementInput,
  toG,
  toMm,
} from './index';

describe('exact conversions', () => {
  it('matches the server constants and half-away-from-zero rounding', () => {
    expect(toMm('1', 'in')).toBe(25);
    expect(toMm('2.5', 'mm')).toBe(3);
    expect(toMm('12', 'in')).toBe(305);
    expect(toMm('74', 'ft_in')).toBe(1880);
    expect(toMm('177.8', 'cm')).toBe(1778);
    expect(toMm('0.1', 'm')).toBe(100);
    expect(toG('1', 'lb')).toBe(454);
    expect(toG('1500', 'lb')).toBe(680389);
    expect(toG('12', 'kg')).toBe(12000);
  });

  it('does not suffer binary floating point drift', () => {
    // 0.1 + 0.2 style inputs would drift with Number arithmetic; the fraction parser is exact.
    expect(toMm('0.3', 'm')).toBe(300);
    expect(toMm('1.1', 'cm')).toBe(11);
    expect(toG('0.7', 'kg')).toBe(700);
  });

  it('rejects malformed decimals', () => {
    expect(() => toMm('1e3', 'mm')).toThrow(RangeError);
    expect(() => toMm('-5', 'mm')).toThrow(RangeError);
    expect(() => toMm('1.2.3', 'mm')).toThrow(RangeError);
  });

  it('round-trips every millimetre value through the exact display formatter', () => {
    const units = ['mm', 'cm', 'm', 'in', 'ft_in'] as const;
    for (let mm = 1; mm <= 10_000; mm += 7) {
      for (const unit of units) {
        expect(toMm(formatLengthExact(mm, unit), unit)).toBe(mm);
      }
    }
  });
});

describe('display formatting', () => {
  it('formats metric and imperial lengths without mutating the canonical value', () => {
    const canonical = 1778;
    expect(formatLength(canonical, 'imperial')).toBe('5′ 10″');
    expect(formatLength(canonical, 'metric')).toBe('1.78 m');
    expect(formatLength(450, 'metric')).toBe('45 cm');
    expect(formatLength(100, 'imperial')).toBe('3.9″');
    expect(canonical).toBe(1778);
  });

  it('formats mass', () => {
    expect(formatMass(12000, 'metric')).toBe('12 kg');
    expect(formatMass(500, 'metric')).toBe('500 g');
    expect(formatMass(680389, 'imperial')).toBe('1500 lb');
  });
});

describe('strict input parsing', () => {
  it('accepts plain decimals with either separator and unit suffixes', () => {
    expect(parseMeasurementInput('45')).toEqual({ value: '45' });
    expect(parseMeasurementInput('45,5 cm')).toEqual({ value: '45.5', unit: 'cm' });
    expect(parseMeasurementInput('12"')).toEqual({ value: '12', unit: 'in' });
    expect(parseMeasurementInput('5\'10"')).toEqual({ value: '70', unit: 'ft_in' });
    expect(parseMeasurementInput('6 ft 2 in')).toEqual({ value: '74', unit: 'ft_in' });
    expect(parseMeasurementInput('6 ft')).toEqual({ value: '72', unit: 'ft_in' });
    expect(parseMeasurementInput('20 lbs')).toEqual({ value: '20', unit: 'lb' });
  });

  it('rejects ambiguous or unsafe text', () => {
    expect(parseMeasurementInput('1,234.5')).toBeNull();
    expect(parseMeasurementInput('1e3')).toBeNull();
    expect(parseMeasurementInput('-4')).toBeNull();
    expect(parseMeasurementInput('NaN')).toBeNull();
    expect(parseMeasurementInput('12 yards')).toBeNull();
    expect(parseMeasurementInput('')).toBeNull();
  });

  it('converts to canonical values with a fallback unit', () => {
    expect(parseLengthToMm('70', 'in')).toBe(1778);
    expect(parseLengthToMm('1.7 m', 'cm')).toBe(1700);
    expect(parseLengthToMm('12 kg', 'cm')).toBeNull();
    expect(parseMassToG('1500', 'lb')).toBe(680389);
    expect(parseMassToG('45 cm', 'kg')).toBeNull();
  });
});
