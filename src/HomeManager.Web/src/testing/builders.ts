import { FinanceAccount } from '../app/core/models/finance-account.model';
import { FinanceTransaction } from '../app/core/models/finance-transaction.model';
import { FinancePlanningItem } from '../app/core/models/finance-planning.model';
import { Household } from '../app/core/models/household.model';
import { InventoryItem } from '../app/core/models/inventory-item.model';

let seq = 0;
const nextId = (p: string) => `${p}-${++seq}`;

/** Resets the id sequence (optional; call in beforeEach for stable ids). */
export function resetBuilderIds() {
  seq = 0;
}

export function anAccount(o: Partial<FinanceAccount> = {}): FinanceAccount {
  return {
    id: nextId('acc'),
    householdId: 'household-1',
    name: 'Conta corrente',
    currency: 'BRL',
    type: 'account',
    closeMonthIsNext: false,
    balance: 0,
    isActive: true,
    createdAt: '2026-06-01T00:00:00Z',
    ...o,
  };
}

export function aTransaction(o: Partial<FinanceTransaction> = {}): FinanceTransaction {
  return {
    id: nextId('tx'),
    householdId: 'household-1',
    accountId: 'acc-1',
    description: 'Despesa',
    amount: 100,
    currency: 'BRL',
    date: '2026-06-15',
    refMonth: '2026-06',
    type: 'expense',
    category: 'lf',
    createdAt: '2026-06-15T15:00:00Z',
    ...o,
  };
}

export function aPlanningItem(o: Partial<FinancePlanningItem> = {}): FinancePlanningItem {
  return {
    id: nextId('plan'),
    householdId: 'household-1',
    description: 'Aluguel',
    amount: 1000,
    currency: 'BRL',
    category: 'cf',
    type: 'fixed',
    dayOfMonth: 5,
    installmentsPaid: 0,
    isActive: true,
    createdAt: '2026-06-01T00:00:00Z',
    paidThisMonth: false,
    paidViaCC: false,
    ...o,
  };
}

export function aHousehold(o: Partial<Household> = {}): Household {
  return {
    id: nextId('household'),
    name: 'Casa',
    inviteCode: 'ABC123',
    createdAt: new Date('2026-06-01T00:00:00Z'),
    updatedAt: new Date('2026-06-01T00:00:00Z'),
    ...o,
  };
}

export function anInventoryItem(o: Partial<InventoryItem> = {}): InventoryItem {
  return {
    id: nextId('item'),
    householdId: 'household-1',
    name: 'Item',
    status: 'active',
    createdAt: new Date('2026-06-01T00:00:00Z'),
    updatedAt: new Date('2026-06-01T00:00:00Z'),
    ...o,
  };
}
