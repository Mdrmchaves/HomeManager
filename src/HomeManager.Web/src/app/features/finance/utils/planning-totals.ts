import { FinanceAccount } from '../../../core/models/finance-account.model';
import { FinancePlanningItem } from '../../../core/models/finance-planning.model';
import { convertAmount } from './currency-conversion';

export interface PlanningTotalsInput {
  ccAccounts: FinanceAccount[];
  items: FinancePlanningItem[];
  rates: Record<string, number> | undefined | null;
  target: string;
  excludedCcIds: ReadonlySet<string>;
  excludedItemIds: ReadonlySet<string>;
  /** Items paid via credit card that the user chose to count anyway. */
  manualCcIncludeIds: ReadonlySet<string>;
}

function ccSum(i: PlanningTotalsInput): number {
  return i.ccAccounts
    .filter(a => !i.excludedCcIds.has(a.id))
    .reduce((sum, a) => sum + convertAmount(a.currentInvoice ?? 0, a.currency, i.target, i.rates), 0);
}

function itemsSum(i: PlanningTotalsInput, onlyUnpaid: boolean): number {
  return i.items
    .filter(item =>
      !i.excludedItemIds.has(item.id) &&
      (!onlyUnpaid || !item.paidThisMonth) &&
      !(item.paidViaCC && !i.manualCcIncludeIds.has(item.id)))
    .reduce((sum, item) => sum + convertAmount(item.amount, item.currency, i.target, i.rates), 0);
}

/** Month total: CC invoices + planning items, minus excluded ones and CC-paid items (unless manually included). */
export function computeConvertedTotal(input: PlanningTotalsInput): number {
  return ccSum(input) + itemsSum(input, false);
}

/** Same as the total, but ignoring planning items already paid this month ("falta pagar"). */
export function computeFaltaPagar(input: PlanningTotalsInput): number {
  return ccSum(input) + itemsSum(input, true);
}

/**
 * Month in which the last installment lands, as a pt-BR "mmm de yyyy" label,
 * or null when there are no installments or none remain.
 */
export function installmentEndMonth(
  totalInstallments: number | undefined | null,
  installmentsPaid: number,
  now: Date = new Date(),
): string | null {
  if (!totalInstallments) return null;
  const remaining = totalInstallments - installmentsPaid;
  if (remaining <= 0) return null;
  const d = new Date(now.getTime());
  d.setMonth(d.getMonth() + remaining);
  return d.toLocaleDateString('pt-BR', { month: 'short', year: 'numeric' });
}
