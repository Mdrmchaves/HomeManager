import { aPlanningItem, anAccount, resetBuilderIds } from '../../../../testing';
import {
  PlanningTotalsInput, computeConvertedTotal, computeFaltaPagar, installmentEndMonth,
} from './planning-totals';

describe('planning totals', () => {
  beforeEach(() => resetBuilderIds());

  const base = (o: Partial<PlanningTotalsInput> = {}): PlanningTotalsInput => ({
    ccAccounts: [],
    items: [],
    rates: { BRL: 1, EUR: 6 },
    target: 'BRL',
    excludedCcIds: new Set(),
    excludedItemIds: new Set(),
    manualCcIncludeIds: new Set(),
    ...o,
  });

  it('empty input totals zero', () => {
    expect(computeConvertedTotal(base())).toBe(0);
    expect(computeFaltaPagar(base())).toBe(0);
  });

  it('sums items and cc invoices, converting currencies', () => {
    const input = base({
      items: [aPlanningItem({ amount: 100 }), aPlanningItem({ amount: 10, currency: 'EUR' })],
      ccAccounts: [anAccount({ type: 'cc', currentInvoice: 50 })],
    });
    expect(computeConvertedTotal(input)).toBe(100 + 60 + 50);
  });

  it('cc without invoice counts as 0', () => {
    expect(computeConvertedTotal(base({ ccAccounts: [anAccount({ type: 'cc' })] }))).toBe(0);
  });

  it('excluded items and excluded cc are left out', () => {
    const item = aPlanningItem({ amount: 100 });
    const cc = anAccount({ type: 'cc', currentInvoice: 50 });
    const input = base({
      items: [item], ccAccounts: [cc],
      excludedItemIds: new Set([item.id]), excludedCcIds: new Set([cc.id]),
    });
    expect(computeConvertedTotal(input)).toBe(0);
    expect(computeFaltaPagar(input)).toBe(0);
  });

  it('hides items paid via CC unless manually included ("esconder do total")', () => {
    const item = aPlanningItem({ amount: 200, paidViaCC: true });
    expect(computeConvertedTotal(base({ items: [item] }))).toBe(0);
    expect(computeConvertedTotal(base({ items: [item], manualCcIncludeIds: new Set([item.id]) }))).toBe(200);
  });

  it('manual include of an item not paid via CC changes nothing', () => {
    const item = aPlanningItem({ amount: 200 });
    expect(computeConvertedTotal(base({ items: [item], manualCcIncludeIds: new Set([item.id]) }))).toBe(200);
  });

  it('faltaPagar skips items already paid this month but total keeps them', () => {
    const paid = aPlanningItem({ amount: 100, paidThisMonth: true });
    const open = aPlanningItem({ amount: 30 });
    const input = base({ items: [paid, open] });
    expect(computeConvertedTotal(input)).toBe(130);
    expect(computeFaltaPagar(input)).toBe(30);
  });

  it('faltaPagar still counts cc invoices', () => {
    const input = base({ ccAccounts: [anAccount({ type: 'cc', currentInvoice: 80 })] });
    expect(computeFaltaPagar(input)).toBe(80);
  });

  it('without rates only target-currency amounts count', () => {
    const input = base({
      rates: undefined,
      items: [aPlanningItem({ amount: 100 }), aPlanningItem({ amount: 10, currency: 'EUR' })],
      ccAccounts: [anAccount({ type: 'cc', currentInvoice: 5, currency: 'EUR' })],
    });
    expect(computeConvertedTotal(input)).toBe(100);
  });

  it('converts to a non-BRL target', () => {
    const input = base({ target: 'EUR', items: [aPlanningItem({ amount: 60 })] });
    expect(computeConvertedTotal(input)).toBe(10);
  });
});

describe('installmentEndMonth', () => {
  const now = new Date(2026, 5, 15); // 15 Jun 2026 (local)

  it('returns null without installments', () => {
    expect(installmentEndMonth(undefined, 0, now)).toBeNull();
    expect(installmentEndMonth(null, 0, now)).toBeNull();
    expect(installmentEndMonth(0, 0, now)).toBeNull();
  });

  it('returns null when everything is paid (or overpaid)', () => {
    expect(installmentEndMonth(10, 10, now)).toBeNull();
    expect(installmentEndMonth(10, 12, now)).toBeNull();
  });

  it('single remaining installment lands next month', () => {
    const label = installmentEndMonth(1, 0, now)!;
    expect(label).toBe(new Date(2026, 6, 15).toLocaleDateString('pt-BR', { month: 'short', year: 'numeric' }));
  });

  it('crosses the year boundary', () => {
    const label = installmentEndMonth(12, 3, now)!; // 9 remaining -> Mar 2027
    expect(label).toContain('2027');
  });

  it('defaults to the current date', () => {
    expect(installmentEndMonth(3, 0)).toEqual(expect.any(String));
  });
});
