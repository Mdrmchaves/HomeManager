import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { FinanceService } from './finance.service';
import { FinanceStateService } from './finance-state.service';
import { FinanceAccount } from '../models/finance-account.model';
import { FinanceTransaction, PagedResponse } from '../models/finance-transaction.model';
import { FinancePlanningItem } from '../models/finance-planning.model';
import { FinanceRates } from '../models/finance-budget.model';
import { aTransaction, anAccount, aPlanningItem, resetBuilderIds } from '../../../testing';

const RATES: FinanceRates = {
  id: 'rates-1',
  householdId: 'h1',
  rates: { BRL: 1, EUR: 6 },
  updatedAt: '2026-06-01T00:00:00Z',
};

const pagedOf = (items: FinanceTransaction[]): PagedResponse<FinanceTransaction> => ({
  items,
  total: items.length,
  page: 1,
  pageSize: 100,
  hasMore: false,
});

function createFinanceMock() {
  return {
    getAccounts: vi.fn<FinanceService['getAccounts']>(),
    getTransactions: vi.fn<FinanceService['getTransactions']>(),
    getPlanningItems: vi.fn<FinanceService['getPlanningItems']>(),
    getRates: vi.fn<FinanceService['getRates']>(),
  };
}
type FinanceMock = ReturnType<typeof createFinanceMock>;

describe('FinanceStateService', () => {
  let service: FinanceStateService;
  let finance: FinanceMock;

  const allMocks = () => [finance.getAccounts, finance.getTransactions, finance.getPlanningItems, finance.getRates];
  const httpCalls = () => allMocks().reduce((n, m) => n + m.mock.calls.length, 0);
  const clearMocks = () => allMocks().forEach(m => m.mockClear());

  beforeEach(() => {
    resetBuilderIds();
    finance = createFinanceMock();
    finance.getAccounts.mockReturnValue(of([]));
    finance.getTransactions.mockReturnValue(of(pagedOf([])));
    finance.getPlanningItems.mockReturnValue(of([]));
    finance.getRates.mockReturnValue(of(RATES));

    TestBed.configureTestingModule({
      providers: [{ provide: FinanceService, useValue: finance }],
    });
    service = TestBed.inject(FinanceStateService);
  });

  describe('init', () => {
    it('loads accounts, transactions, planning items and rates on the first call', async () => {
      const acc = anAccount();
      const tx = aTransaction();
      const plan = aPlanningItem();
      finance.getAccounts.mockReturnValue(of([acc]));
      finance.getTransactions.mockReturnValue(of(pagedOf([tx])));
      finance.getPlanningItems.mockReturnValue(of([plan]));

      await service.init('h1', '2026-06');

      expect(finance.getAccounts).toHaveBeenCalledWith('h1', '2026-06', true);
      expect(finance.getTransactions).toHaveBeenCalledWith('h1', { month: '2026-06', pageSize: 100 });
      expect(finance.getPlanningItems).toHaveBeenCalledWith('h1', '2026-06');
      expect(finance.getRates).toHaveBeenCalledWith('h1');
      expect(service.accounts()).toEqual([acc]);
      expect(service.transactions()).toEqual([tx]);
      expect(service.planningItems()).toEqual([plan]);
      expect(service.rates()).toEqual(RATES);
    });

    it('sets the loading flags while requests are pending and clears them afterwards', async () => {
      const accounts$ = new Subject<FinanceAccount[]>();
      const transactions$ = new Subject<PagedResponse<FinanceTransaction>>();
      const planning$ = new Subject<FinancePlanningItem[]>();
      finance.getAccounts.mockReturnValue(accounts$);
      finance.getTransactions.mockReturnValue(transactions$);
      finance.getPlanningItems.mockReturnValue(planning$);

      const pending = service.init('h1', '2026-06');

      expect(service.accountsLoading()).toBe(true);
      expect(service.transactionsLoading()).toBe(true);
      expect(service.planningLoading()).toBe(true);

      accounts$.next([]);
      accounts$.complete();
      transactions$.next(pagedOf([]));
      transactions$.complete();
      planning$.next([]);
      planning$.complete();
      await pending;

      expect(service.accountsLoading()).toBe(false);
      expect(service.transactionsLoading()).toBe(false);
      expect(service.planningLoading()).toBe(false);
    });

    it('passes month as undefined to the account and planning endpoints when month is empty', async () => {
      await service.init('h1', '');

      expect(finance.getAccounts).toHaveBeenCalledWith('h1', undefined, true);
      expect(finance.getPlanningItems).toHaveBeenCalledWith('h1', undefined);
    });

    it('does nothing when householdId is empty', async () => {
      await service.init('', '2026-06');

      expect(httpCalls()).toBe(0);
      expect(service.accounts()).toEqual([]);
      expect(service.rates()).toBeNull();
    });

    it('makes no requests when household and month are unchanged', async () => {
      await service.init('h1', '2026-06');
      clearMocks();

      await service.init('h1', '2026-06');

      expect(httpCalls()).toBe(0);
    });

    it('reloads accounts, transactions and planning but not rates when only the month changes', async () => {
      await service.init('h1', '2026-06');
      clearMocks();
      const julyTx = aTransaction({ refMonth: '2026-07' });
      finance.getTransactions.mockReturnValue(of(pagedOf([julyTx])));

      await service.init('h1', '2026-07');

      expect(finance.getAccounts).toHaveBeenCalledWith('h1', '2026-07', true);
      expect(finance.getTransactions).toHaveBeenCalledWith('h1', { month: '2026-07', pageSize: 100 });
      expect(finance.getPlanningItems).toHaveBeenCalledWith('h1', '2026-07');
      expect(finance.getRates).not.toHaveBeenCalled();
      expect(service.transactions()).toEqual([julyTx]);
    });

    it('reloads everything, including rates, when the household changes', async () => {
      await service.init('h1', '2026-06');
      clearMocks();
      const otherRates: FinanceRates = { ...RATES, householdId: 'h2', rates: { BRL: 1, USD: 5.5 } };
      finance.getRates.mockReturnValue(of(otherRates));

      await service.init('h2', '2026-06');

      expect(finance.getAccounts).toHaveBeenCalledWith('h2', '2026-06', true);
      expect(finance.getTransactions).toHaveBeenCalledWith('h2', { month: '2026-06', pageSize: 100 });
      expect(finance.getPlanningItems).toHaveBeenCalledWith('h2', '2026-06');
      expect(finance.getRates).toHaveBeenCalledWith('h2');
      expect(service.rates()).toEqual(otherRates);
    });
  });

  describe('invalidate', () => {
    it('clears every signal, so the next init reloads everything', async () => {
      await service.init('h1', '2026-06');
      service.invalidate();

      expect(service.accounts()).toEqual([]);
      expect(service.transactions()).toEqual([]);
      expect(service.planningItems()).toEqual([]);
      expect(service.rates()).toBeNull();

      clearMocks();
      await service.init('h1', '2026-06');

      expect(finance.getAccounts).toHaveBeenCalledTimes(1);
      expect(finance.getRates).toHaveBeenCalledWith('h1');
      expect(service.rates()).toEqual(RATES);
    });

    it('drops pending dirty flags, so syncIfDirty does nothing afterwards', async () => {
      await service.init('h1', '2026-06');
      service.addTransaction(aTransaction({ planningItemId: 'plan-1' }));
      service.invalidate();
      await service.init('h1', '2026-06');
      clearMocks();

      await service.syncIfDirty();

      expect(httpCalls()).toBe(0);
    });
  });

  describe('syncIfDirty', () => {
    it('does nothing before init', async () => {
      await service.syncIfDirty();

      expect(httpCalls()).toBe(0);
    });

    it('does nothing when nothing is dirty', async () => {
      await service.init('h1', '2026-06');
      clearMocks();

      await service.syncIfDirty();

      expect(httpCalls()).toBe(0);
    });

    it('reloads only accounts after a transaction without a planning link, and only once', async () => {
      await service.init('h1', '2026-06');
      service.addTransaction(aTransaction());
      clearMocks();

      await service.syncIfDirty();

      expect(finance.getAccounts).toHaveBeenCalledWith('h1', '2026-06', true);
      expect(finance.getPlanningItems).not.toHaveBeenCalled();

      clearMocks();
      await service.syncIfDirty();
      expect(httpCalls()).toBe(0);
    });

    it('reloads accounts and planning after adding a transaction linked to a planning item', async () => {
      await service.init('h1', '2026-06');
      service.addTransaction(aTransaction({ planningItemId: 'plan-1' }));
      clearMocks();

      await service.syncIfDirty();

      expect(finance.getAccounts).toHaveBeenCalledWith('h1', '2026-06', true);
      expect(finance.getPlanningItems).toHaveBeenCalledWith('h1', '2026-06');
    });

    it('marks planning dirty when a patch unlinks a transaction that was linked', async () => {
      const linked = aTransaction({ id: 'tx-linked', planningItemId: 'plan-1' });
      finance.getTransactions.mockReturnValue(of(pagedOf([linked])));
      await service.init('h1', '2026-06');
      service.patchTransaction(aTransaction({ id: 'tx-linked' }));
      clearMocks();

      await service.syncIfDirty();

      expect(finance.getPlanningItems).toHaveBeenCalledWith('h1', '2026-06');
    });

    it('marks planning dirty when a linked transaction is removed', async () => {
      const linked = aTransaction({ id: 'tx-linked', planningItemId: 'plan-1' });
      finance.getTransactions.mockReturnValue(of(pagedOf([linked])));
      await service.init('h1', '2026-06');
      service.removeTransaction('tx-linked');
      clearMocks();

      await service.syncIfDirty();

      expect(finance.getPlanningItems).toHaveBeenCalledWith('h1', '2026-06');
    });

    it('marks only accounts dirty when removing a transaction that is not in the list', async () => {
      await service.init('h1', '2026-06');
      service.removeTransaction('missing');
      clearMocks();

      await service.syncIfDirty();

      expect(finance.getAccounts).toHaveBeenCalledTimes(1);
      expect(finance.getPlanningItems).not.toHaveBeenCalled();
    });
  });

  describe('explicit reloads', () => {
    it('reloadAccounts fetches immediately and clears the accounts dirty flag', async () => {
      await service.init('h1', '2026-06');
      service.addTransaction(aTransaction());
      clearMocks();

      await service.reloadAccounts();
      expect(finance.getAccounts).toHaveBeenCalledWith('h1', '2026-06', true);

      clearMocks();
      await service.syncIfDirty();
      expect(finance.getAccounts).not.toHaveBeenCalled();
    });

    it('reloadPlanningItems fetches immediately and clears the planning dirty flag', async () => {
      await service.init('h1', '2026-06');
      service.addTransaction(aTransaction({ planningItemId: 'plan-1' }));
      clearMocks();

      await service.reloadPlanningItems();
      expect(finance.getPlanningItems).toHaveBeenCalledWith('h1', '2026-06');

      clearMocks();
      await service.syncIfDirty();
      expect(finance.getPlanningItems).not.toHaveBeenCalled();
    });

    it('refreshRates updates only the rates signal', async () => {
      await service.init('h1', '2026-06');
      const updated: FinanceRates = { ...RATES, rates: { BRL: 1, EUR: 6.2 } };
      finance.getRates.mockReturnValue(of(updated));
      clearMocks();

      await service.refreshRates();

      expect(finance.getRates).toHaveBeenCalledWith('h1');
      expect(finance.getAccounts).not.toHaveBeenCalled();
      expect(service.rates()).toEqual(updated);
    });

    it('reloadAccounts, reloadPlanningItems and refreshRates do nothing before init', async () => {
      await service.reloadAccounts();
      await service.reloadPlanningItems();
      await service.refreshRates();

      expect(httpCalls()).toBe(0);
    });
  });

  describe('optimistic mutations', () => {
    it('addTransaction prepends to the list immutably and makes no request', async () => {
      const existing = aTransaction({ id: 'tx-old' });
      finance.getTransactions.mockReturnValue(of(pagedOf([existing])));
      await service.init('h1', '2026-06');
      const before = service.transactions();
      clearMocks();
      const created = aTransaction({ id: 'tx-new' });

      service.addTransaction(created);

      expect(service.transactions()).toEqual([created, existing]);
      expect(service.transactions()).not.toBe(before);
      expect(before).toEqual([existing]);
      expect(httpCalls()).toBe(0);
    });

    it('patchTransaction replaces only the matching item and keeps the order', async () => {
      const a = aTransaction({ id: 'tx-a', description: 'A' });
      const b = aTransaction({ id: 'tx-b', description: 'B' });
      finance.getTransactions.mockReturnValue(of(pagedOf([a, b])));
      await service.init('h1', '2026-06');
      const before = service.transactions();
      const edited = { ...b, description: 'B editado', amount: 250 };
      clearMocks();

      service.patchTransaction(edited);

      expect(service.transactions()).toEqual([a, edited]);
      expect(service.transactions()).not.toBe(before);
      expect(before).toEqual([a, b]);
      expect(httpCalls()).toBe(0);
    });

    it('patchTransaction with an unknown id leaves the list content unchanged', async () => {
      const a = aTransaction({ id: 'tx-a' });
      finance.getTransactions.mockReturnValue(of(pagedOf([a])));
      await service.init('h1', '2026-06');

      service.patchTransaction(aTransaction({ id: 'tx-unknown' }));

      expect(service.transactions()).toEqual([a]);
    });

    it('removeTransaction removes only the given id immutably', async () => {
      const a = aTransaction({ id: 'tx-a' });
      const b = aTransaction({ id: 'tx-b' });
      finance.getTransactions.mockReturnValue(of(pagedOf([a, b])));
      await service.init('h1', '2026-06');
      const before = service.transactions();
      clearMocks();

      service.removeTransaction('tx-a');

      expect(service.transactions()).toEqual([b]);
      expect(before).toEqual([a, b]);
      expect(httpCalls()).toBe(0);
    });

    it('addPlanningItem prepends to the list', async () => {
      const existing = aPlanningItem({ id: 'plan-old' });
      finance.getPlanningItems.mockReturnValue(of([existing]));
      await service.init('h1', '2026-06');
      const created = aPlanningItem({ id: 'plan-new' });

      service.addPlanningItem(created);

      expect(service.planningItems()).toEqual([created, existing]);
    });

    it('patchPlanningItem keeps the server-computed paid status of the previous item', async () => {
      const paid = aPlanningItem({
        id: 'plan-1',
        paidThisMonth: true,
        paidTransactionId: 'tx-9',
        paidViaCC: true,
      });
      finance.getPlanningItems.mockReturnValue(of([paid]));
      await service.init('h1', '2026-06');
      clearMocks();

      // The edit response always comes back with paidThisMonth: false.
      service.patchPlanningItem(
        aPlanningItem({ id: 'plan-1', description: 'Novo nome', amount: 1200, paidThisMonth: false, paidViaCC: false })
      );

      expect(service.planningItems()).toEqual([
        expect.objectContaining({
          id: 'plan-1',
          description: 'Novo nome',
          amount: 1200,
          paidThisMonth: true,
          paidTransactionId: 'tx-9',
          paidViaCC: true,
        }),
      ]);
      expect(httpCalls()).toBe(0);
    });

    it('patchPlanningItem with an unknown id leaves the list content unchanged', async () => {
      const a = aPlanningItem({ id: 'plan-a' });
      finance.getPlanningItems.mockReturnValue(of([a]));
      await service.init('h1', '2026-06');

      service.patchPlanningItem(aPlanningItem({ id: 'plan-unknown' }));

      expect(service.planningItems()).toEqual([a]);
    });

    it('removePlanningItem removes only the given id', async () => {
      const a = aPlanningItem({ id: 'plan-a' });
      const b = aPlanningItem({ id: 'plan-b' });
      finance.getPlanningItems.mockReturnValue(of([a, b]));
      await service.init('h1', '2026-06');

      service.removePlanningItem('plan-a');

      expect(service.planningItems()).toEqual([b]);
    });
  });

  describe('network errors', () => {
    it('keeps the previous accounts when the reload fails, and still resolves', async () => {
      const acc = anAccount({ id: 'acc-kept' });
      finance.getAccounts.mockReturnValue(of([acc]));
      await service.init('h1', '2026-06');
      const julyTx = aTransaction({ refMonth: '2026-07' });
      finance.getAccounts.mockReturnValue(throwError(() => new Error('network')));
      finance.getTransactions.mockReturnValue(of(pagedOf([julyTx])));

      await expect(service.init('h1', '2026-07')).resolves.toBeUndefined();

      expect(service.accounts()).toEqual([acc]);
      expect(service.accountsLoading()).toBe(false);
      expect(service.transactions()).toEqual([julyTx]);
    });

    it('keeps the previous transactions when the reload fails', async () => {
      const tx = aTransaction({ id: 'tx-kept' });
      finance.getTransactions.mockReturnValue(of(pagedOf([tx])));
      await service.init('h1', '2026-06');
      finance.getTransactions.mockReturnValue(throwError(() => new Error('network')));

      await service.init('h1', '2026-07');

      expect(service.transactions()).toEqual([tx]);
      expect(service.transactionsLoading()).toBe(false);
    });

    it('keeps the previous planning items when the reload fails', async () => {
      const plan = aPlanningItem({ id: 'plan-kept' });
      finance.getPlanningItems.mockReturnValue(of([plan]));
      await service.init('h1', '2026-06');
      finance.getPlanningItems.mockReturnValue(throwError(() => new Error('network')));

      await service.init('h1', '2026-07');

      expect(service.planningItems()).toEqual([plan]);
      expect(service.planningLoading()).toBe(false);
    });

    it('keeps the previous rates when refreshRates fails', async () => {
      await service.init('h1', '2026-06');
      finance.getRates.mockReturnValue(throwError(() => new Error('network')));

      await service.refreshRates();

      expect(service.rates()).toEqual(RATES);
    });

    it('caches the household before the first load succeeds, so a failed first load is not retried', async () => {
      // BUG?: init() grava cachedHouseholdId/cachedMonth antes de carregar. Se a primeira carga falha,
      // a store fica vazia e um novo init() com os mesmos argumentos vira no-op (só retenta após invalidate()).
      finance.getAccounts.mockReturnValueOnce(throwError(() => new Error('network')));

      await service.init('h1', '2026-06');
      expect(service.accounts()).toEqual([]);

      finance.getAccounts.mockClear();
      await service.init('h1', '2026-06');
      expect(finance.getAccounts).not.toHaveBeenCalled();
    });
  });
});
