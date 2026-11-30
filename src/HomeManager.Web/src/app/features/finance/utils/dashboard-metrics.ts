import { FinanceAccount } from '../../../core/models/finance-account.model';
import { FinanceTransaction } from '../../../core/models/finance-transaction.model';
import { FinanceCategory, MonthlyHistoryPoint } from '../../../core/models/finance-budget.model';
import { convertAmount } from './currency-conversion';

type Rates = Record<string, number> | undefined | null;

export const MONTH_NAMES = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez'];

export interface DashboardMetrics { income: number; expenses: number; flow: number; }

export function computeMetrics(transactions: FinanceTransaction[], rates: Rates, target: string): DashboardMetrics {
  let income = 0, expenses = 0;
  for (const tx of transactions) {
    if (tx.type === 'income')  income   += convertAmount(tx.amount, tx.currency, target, rates);
    if (tx.type === 'expense') expenses += convertAmount(tx.amount, tx.currency, target, rates);
  }
  return { income, expenses, flow: income - expenses };
}

export interface CcInvoiceRow {
  id: string;
  name: string;
  invoiceConverted: number;
  limitConverted: number | null;
  usedPct: number;
  isOverLimit: boolean;
}

export function computeCcInvoices(accounts: FinanceAccount[], rates: Rates, target: string): CcInvoiceRow[] {
  return accounts
    .filter(a => a.type === 'cc' && a.isActive)
    .map(a => {
      const inv = a.currentInvoice ?? 0;
      const lim = a.limit ?? null;
      return {
        id:               a.id,
        name:             a.name,
        invoiceConverted: convertAmount(inv, a.currency, target, rates),
        limitConverted:   lim !== null ? convertAmount(lim, a.currency, target, rates) : null,
        usedPct:          lim && lim > 0 ? Math.min(100, Math.round((inv / lim) * 100)) : 0,
        isOverLimit:      !!lim && inv > lim,
      };
    });
}

/** Expense totals per category (converted), positive only, sorted descending. */
export function computeByCategory(
  transactions: FinanceTransaction[], rates: Rates, target: string,
): [FinanceCategory, number][] {
  const totals: Record<string, number> = {};
  for (const tx of transactions) {
    if (tx.type === 'expense' && tx.category) {
      totals[tx.category] = (totals[tx.category] ?? 0) + convertAmount(tx.amount, tx.currency, target, rates);
    }
  }
  return (Object.entries(totals) as [FinanceCategory, number][])
    .filter(([, v]) => v > 0)
    .sort((a, b) => b[1] - a[1]);
}

export interface AccountBalanceRow { id: string; name: string; balance: number; balanceConverted: number; }

export function computeAccountBalances(accounts: FinanceAccount[], rates: Rates, target: string): AccountBalanceRow[] {
  return accounts
    .filter(a => a.isActive && a.type === 'account')
    .map(a => ({
      id:               a.id,
      name:             a.name,
      balance:          a.balance,
      balanceConverted: convertAmount(a.balance, a.currency, target, rates),
    }));
}

/** "YYYY-MM" -> "mmm/yy" (e.g. "2026-04" -> "abr/26"). Malformed months yield "undefined/..". */
export function formatMonthLabel(m: string): string {
  const [y, mo] = m.split('-').map(Number);
  return `${MONTH_NAMES[mo - 1]}/${String(y).slice(2)}`;
}

export interface HistoryBar {
  label: string;
  income: number;
  expenses: number;
  incomeWidth: number;
  expenseWidth: number;
}

/** Bar widths in percent, relative to the largest value of the series (minimum scale 1). */
export function computeHistoryWithWidths(points: MonthlyHistoryPoint[]): HistoryBar[] {
  if (!points.length) return [];
  const max = Math.max(...points.flatMap(h => [h.income, h.expenses]), 1);
  return points.map(h => ({
    label:        formatMonthLabel(h.month),
    income:       h.income,
    expenses:     h.expenses,
    incomeWidth:  Math.round((h.income   / max) * 100),
    expenseWidth: Math.round((h.expenses / max) * 100),
  }));
}
