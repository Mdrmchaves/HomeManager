import { aTransaction, anAccount, resetBuilderIds } from '../../../../testing';
import {
  computeAccountBalances, computeByCategory, computeCcInvoices, computeHistoryWithWidths,
  computeMetrics, formatMonthLabel,
} from './dashboard-metrics';

const rates = { BRL: 1, EUR: 6 };

describe('computeMetrics', () => {
  beforeEach(() => resetBuilderIds());

  it('empty list gives zeros', () => {
    expect(computeMetrics([], rates, 'BRL')).toEqual({ income: 0, expenses: 0, flow: 0 });
  });

  it('sums income and expenses and computes flow', () => {
    const txs = [
      aTransaction({ type: 'income', amount: 1000 }),
      aTransaction({ type: 'expense', amount: 300 }),
      aTransaction({ type: 'expense', amount: 10, currency: 'EUR' }),
    ];
    expect(computeMetrics(txs, rates, 'BRL')).toEqual({ income: 1000, expenses: 360, flow: 640 });
  });

  it('ignores transfers', () => {
    const txs = [aTransaction({ type: 'transfer', amount: 500 })];
    expect(computeMetrics(txs, rates, 'BRL')).toEqual({ income: 0, expenses: 0, flow: 0 });
  });

  it('without rates drops foreign-currency transactions', () => {
    const txs = [aTransaction({ type: 'income', amount: 100 }), aTransaction({ type: 'income', amount: 9, currency: 'EUR' })];
    expect(computeMetrics(txs, undefined, 'BRL').income).toBe(100);
  });

  it('negative flow when expenses exceed income', () => {
    const txs = [aTransaction({ type: 'expense', amount: 50 })];
    expect(computeMetrics(txs, rates, 'BRL').flow).toBe(-50);
  });
});

describe('computeCcInvoices', () => {
  beforeEach(() => resetBuilderIds());

  it('lists only active cc accounts', () => {
    const accs = [
      anAccount({ type: 'account' }),
      anAccount({ type: 'cc', isActive: false }),
      anAccount({ type: 'cc', name: 'Nu', currentInvoice: 250, limit: 1000 }),
    ];
    const r = computeCcInvoices(accs, rates, 'BRL');
    expect(r).toHaveLength(1);
    expect(r[0]).toMatchObject({ name: 'Nu', invoiceConverted: 250, limitConverted: 1000, usedPct: 25, isOverLimit: false });
  });

  it('flags over-limit and caps usedPct at 100', () => {
    const r = computeCcInvoices([anAccount({ type: 'cc', currentInvoice: 1500, limit: 1000 })], rates, 'BRL');
    expect(r[0]).toMatchObject({ usedPct: 100, isOverLimit: true });
  });

  it('no limit: null limit, 0%, not over limit', () => {
    const r = computeCcInvoices([anAccount({ type: 'cc', currentInvoice: 500 })], rates, 'BRL');
    expect(r[0]).toMatchObject({ limitConverted: null, usedPct: 0, isOverLimit: false });
  });

  it('limit 0: 0% and invoice above 0 counts as NOT over limit (current behavior)', () => {
    const r = computeCcInvoices([anAccount({ type: 'cc', currentInvoice: 500, limit: 0 })], rates, 'BRL');
    expect(r[0]).toMatchObject({ limitConverted: 0, usedPct: 0, isOverLimit: false });
  });

  it('missing invoice counts as 0', () => {
    const r = computeCcInvoices([anAccount({ type: 'cc', limit: 100 })], rates, 'BRL');
    expect(r[0]).toMatchObject({ invoiceConverted: 0, usedPct: 0 });
  });

  it('converts invoice and limit but computes % in the account currency', () => {
    const r = computeCcInvoices([anAccount({ type: 'cc', currency: 'EUR', currentInvoice: 10, limit: 100 })], rates, 'BRL');
    expect(r[0]).toMatchObject({ invoiceConverted: 60, limitConverted: 600, usedPct: 10 });
  });
});

describe('computeByCategory', () => {
  beforeEach(() => resetBuilderIds());

  it('empty gives empty', () => {
    expect(computeByCategory([], rates, 'BRL')).toEqual([]);
  });

  it('aggregates expenses per category sorted descending', () => {
    const txs = [
      aTransaction({ category: 'lf', amount: 100 }),
      aTransaction({ category: 'cf', amount: 300 }),
      aTransaction({ category: 'lf', amount: 50 }),
    ];
    expect(computeByCategory(txs, rates, 'BRL')).toEqual([['cf', 300], ['lf', 150]]);
  });

  it('ignores income, transfers and expenses without category', () => {
    const txs = [
      aTransaction({ type: 'income', category: 'lf', amount: 100 }),
      aTransaction({ type: 'transfer', category: undefined, amount: 100 }),
      aTransaction({ type: 'expense', category: undefined, amount: 100 }),
    ];
    expect(computeByCategory(txs, rates, 'BRL')).toEqual([]);
  });

  it('converts currencies and drops categories whose converted total is 0 (no rates)', () => {
    const txs = [aTransaction({ category: 'co', amount: 10, currency: 'EUR' })];
    expect(computeByCategory(txs, rates, 'BRL')).toEqual([['co', 60]]);
    expect(computeByCategory(txs, undefined, 'BRL')).toEqual([]);
  });
});

describe('computeAccountBalances', () => {
  beforeEach(() => resetBuilderIds());

  it('lists only active non-cc accounts with converted balance', () => {
    const accs = [
      anAccount({ name: 'Euro', currency: 'EUR', balance: 10 }),
      anAccount({ type: 'cc', balance: 5 }),
      anAccount({ isActive: false, balance: 7 }),
    ];
    expect(computeAccountBalances(accs, rates, 'BRL')).toEqual([
      { id: 'acc-1', name: 'Euro', balance: 10, balanceConverted: 60 },
    ]);
  });

  it('negative balances are kept', () => {
    const r = computeAccountBalances([anAccount({ balance: -20 })], rates, 'BRL');
    expect(r[0].balanceConverted).toBe(-20);
  });

  it('empty gives empty', () => {
    expect(computeAccountBalances([], rates, 'BRL')).toEqual([]);
  });
});

describe('formatMonthLabel', () => {
  it.each([
    ['2026-01', 'jan/26'],
    ['2026-04', 'abr/26'],
    ['2025-12', 'dez/25'],
  ])('%s -> %s', (m, expected) => {
    expect(formatMonthLabel(m)).toBe(expected);
  });

  it('malformed month yields "undefined" label (current behavior)', () => {
    expect(formatMonthLabel('2026-13')).toBe('undefined/26');
  });
});

describe('computeHistoryWithWidths', () => {
  it('empty history gives empty list', () => {
    expect(computeHistoryWithWidths([])).toEqual([]);
  });

  it('scales widths relative to the max value', () => {
    const r = computeHistoryWithWidths([
      { month: '2026-03', income: 1000, expenses: 500 },
      { month: '2026-04', income: 250, expenses: 0 },
    ]);
    expect(r).toEqual([
      { label: 'mar/26', income: 1000, expenses: 500, incomeWidth: 100, expenseWidth: 50 },
      { label: 'abr/26', income: 250, expenses: 0, incomeWidth: 25, expenseWidth: 0 },
    ]);
  });

  it('all zeros: max floors at 1 so widths are 0', () => {
    const r = computeHistoryWithWidths([{ month: '2026-03', income: 0, expenses: 0 }]);
    expect(r[0]).toMatchObject({ incomeWidth: 0, expenseWidth: 0 });
  });

  it('values below 1 are scaled against the floor of 1', () => {
    const r = computeHistoryWithWidths([{ month: '2026-03', income: 0.5, expenses: 0.25 }]);
    expect(r[0]).toMatchObject({ incomeWidth: 50, expenseWidth: 25 });
  });
});
