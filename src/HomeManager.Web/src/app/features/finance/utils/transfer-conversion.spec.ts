import { buildPlanningPrefillPatch, suggestTransferAmount } from './transfer-conversion';

describe('suggestTransferAmount', () => {
  const rates = { BRL: 1, EUR: 6, USD: 5 };

  it('same currency: 1:1 and no hint, even without rates', () => {
    expect(suggestTransferAmount(123.45, 'BRL', 'BRL', null)).toEqual({ toAmount: 123.45, hint: '' });
    expect(suggestTransferAmount(10, 'EUR', 'EUR', rates)).toEqual({ toAmount: 10, hint: '' });
  });

  it('converts EUR to BRL with hint', () => {
    expect(suggestTransferAmount(10, 'EUR', 'BRL', rates)).toEqual({
      toAmount: 60,
      hint: 'Taxa de câmbio estimada: 1 EUR ≈ 6 BRL',
    });
  });

  it('rounds the amount to 2 decimals and the rate to 4', () => {
    const r = suggestTransferAmount(10, 'BRL', 'USD', rates);
    expect(r.toAmount).toBe(2);
    expect(r.hint).toBe('Taxa de câmbio estimada: 1 BRL ≈ 0.2 USD');
    const r2 = suggestTransferAmount(100, 'BRL', 'EUR', rates);
    expect(r2.toAmount).toBe(16.67);
    expect(r2.hint).toBe('Taxa de câmbio estimada: 1 BRL ≈ 0.1667 EUR');
  });

  it('without rates or with unknown currencies uses rate 1', () => {
    expect(suggestTransferAmount(10, 'EUR', 'BRL', undefined)).toEqual({
      toAmount: 10, hint: 'Taxa de câmbio estimada: 1 EUR ≈ 1 BRL',
    });
    expect(suggestTransferAmount(10, 'XXX', 'BRL', rates).toAmount).toBe(10);
  });

  it('zero amount converts to zero', () => {
    expect(suggestTransferAmount(0, 'EUR', 'BRL', rates).toAmount).toBe(0);
  });
});

describe('buildPlanningPrefillPatch', () => {
  const item = { description: 'Aluguel', amount: 1000, currency: 'EUR', category: 'cf' };
  const empty = { description: '', amount: null, currency: 'BRL', category: null };

  it('fills every default field', () => {
    expect(buildPlanningPrefillPatch(empty, item)).toEqual({
      description: 'Aluguel', amount: 1000, currency: 'EUR', category: 'cf',
    });
  });

  it('keeps user-typed values', () => {
    const typed = { description: 'Meu', amount: 5, currency: 'USD', category: 'lf' };
    expect(buildPlanningPrefillPatch(typed, item)).toEqual({});
  });

  it('treats an empty currency as default but a non-BRL one as typed', () => {
    expect(buildPlanningPrefillPatch({ ...empty, currency: '' }, item)['currency']).toBe('EUR');
    expect(buildPlanningPrefillPatch({ ...empty, currency: null }, item)['currency']).toBe('EUR');
    expect(buildPlanningPrefillPatch({ ...empty, currency: 'USD' }, item)).not.toHaveProperty('currency');
  });

  it('amount 0 counts as not typed', () => {
    expect(buildPlanningPrefillPatch({ ...empty, amount: 0 }, item)['amount']).toBe(1000);
  });

  it('does not set category when the item has none', () => {
    const r = buildPlanningPrefillPatch(empty, { ...item, category: undefined });
    expect(r).not.toHaveProperty('category');
  });
});
