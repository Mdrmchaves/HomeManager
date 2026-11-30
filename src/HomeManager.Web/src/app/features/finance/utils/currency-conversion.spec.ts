import { convertAmount } from './currency-conversion';

describe('convertAmount', () => {
  const rates = { BRL: 1, EUR: 6, USD: 5, PYG: 0.001 };

  it('keeps the amount when from and to are the same and rates exist', () => {
    expect(convertAmount(100, 'EUR', 'EUR', rates)).toBe(100);
  });

  it('converts through the base currency', () => {
    expect(convertAmount(10, 'EUR', 'BRL', rates)).toBe(60);
    expect(convertAmount(60, 'BRL', 'EUR', rates)).toBe(10);
    expect(convertAmount(10, 'USD', 'EUR', rates)).toBeCloseTo(8.3333, 4);
  });

  it('without rates keeps same-currency amounts', () => {
    expect(convertAmount(50, 'BRL', 'BRL', undefined)).toBe(50);
    expect(convertAmount(50, 'BRL', 'BRL', null)).toBe(50);
  });

  it('without rates drops different-currency amounts to 0', () => {
    expect(convertAmount(50, 'EUR', 'BRL', undefined)).toBe(0);
  });

  it('treats an unknown currency as rate 1 (current behavior)', () => {
    expect(convertAmount(10, 'XXX', 'BRL', rates)).toBe(10);
    expect(convertAmount(10, 'BRL', 'XXX', rates)).toBe(10);
  });

  it('handles zero amount', () => {
    expect(convertAmount(0, 'EUR', 'BRL', rates)).toBe(0);
  });
});
