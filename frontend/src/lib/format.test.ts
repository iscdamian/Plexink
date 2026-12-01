import { describe, expect, it } from 'vitest';
import { formatMoney, minorToInput, parseMoney } from './format';

describe('money', () => {
  it('formats minor units per currency and locale', () => {
    expect(formatMoney(180000, 'USD', 'en-US')).toBe('$1,800');
    expect(formatMoney(36050, 'USD', 'en-US')).toBe('$360.50');
    expect(formatMoney(250000, 'MXN', 'es-MX')).toBe('$2,500');
    expect(formatMoney(250000, 'MXN', 'en-US')).toMatch(/^MXN\s?2,500$/);
  });

  it('parses typed amounts into integer minor units', () => {
    expect(parseMoney('1,800')).toBe(180000);
    expect(parseMoney('$360.5')).toBe(36050);
    expect(parseMoney('1250,50', 'MXN')).toBe(125050);
    expect(parseMoney('0.1')).toBe(10);
    expect(parseMoney('19.99')).toBe(1999);
    expect(parseMoney('')).toBeNull();
    expect(parseMoney('-5')).toBeNull();
    expect(parseMoney('abc')).toBeNull();
  });

  it('turns minor units back into an editable value', () => {
    expect(minorToInput(180000)).toBe('1800');
    expect(minorToInput(1999)).toBe('19.99');
    expect(minorToInput(1005)).toBe('10.05');
    expect(minorToInput(undefined)).toBe('');
  });
});
