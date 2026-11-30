import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { FinanceService } from './finance.service';
import { apiResponse, provideTestHttp } from '../../../testing';

describe('FinanceService', () => {
  let service: FinanceService;
  let http: HttpTestingController;
  const base = `${environment.apiUrl}/finance`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...provideTestHttp()] });
    service = TestBed.inject(FinanceService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  /** Asserts one request by verb + exact URL (query string included) and answers it with `data`. */
  function answer<T>(method: string, url: string, data: T) {
    const req = http.expectOne({ method, url });
    req.flush(apiResponse(data));
    return req;
  }

  describe('accounts', () => {
    it('getAccounts sends householdId only when month and includeInactive are omitted', () => {
      let out: unknown;
      service.getAccounts('h1').subscribe(r => (out = r));
      answer('GET', `${base}/accounts?householdId=h1`, [{ id: 'a' }]);
      expect(out).toEqual([{ id: 'a' }]);
    });

    it('getAccounts adds month and includeInactive=true when given', () => {
      service.getAccounts('h1', '2026-06', true).subscribe();
      answer('GET', `${base}/accounts?householdId=h1&month=2026-06&includeInactive=true`, []);
    });

    it('getAccounts omits includeInactive when false', () => {
      service.getAccounts('h1', undefined, false).subscribe();
      answer('GET', `${base}/accounts?householdId=h1`, []);
    });

    it('createAccount POSTs the body and unwraps data', () => {
      const body = { householdId: 'h1', name: 'Nubank', currency: 'BRL', type: 'cc' as const, closeDay: 10, closeMonthIsNext: false };
      let out: unknown;
      service.createAccount(body).subscribe(r => (out = r));
      const req = answer('POST', `${base}/accounts`, { id: 'a1' });
      expect(req.request.body).toEqual(body);
      expect(out).toEqual({ id: 'a1' });
    });

    it('updateAccount PUTs to /accounts/{id} with the body', () => {
      const body = { name: 'Novo', isActive: false };
      service.updateAccount('a1', body).subscribe();
      const req = answer('PUT', `${base}/accounts/a1`, { id: 'a1' });
      expect(req.request.body).toEqual(body);
    });

    it('deleteAccount sends DELETE and unwraps the boolean', () => {
      let out: boolean | undefined;
      service.deleteAccount('a1').subscribe(r => (out = r));
      answer('DELETE', `${base}/accounts/a1`, true);
      expect(out).toBe(true);
    });

    it('recalculateAccount POSTs an empty body to /accounts/{id}/recalculate', () => {
      service.recalculateAccount('a1').subscribe();
      const req = answer('POST', `${base}/accounts/a1/recalculate`, { id: 'a1' });
      expect(req.request.body).toEqual({});
    });

    it('importAccounts POSTs { householdId, accounts } to /accounts/import', () => {
      const accounts = [{ name: 'Cx', currency: 'BRL', type: 'account' as const, closeMonthIsNext: false }];
      let out: unknown;
      service.importAccounts('h1', accounts).subscribe(r => (out = r));
      const req = answer('POST', `${base}/accounts/import`, { imported: 1, skipped: 0 });
      expect(req.request.body).toEqual({ householdId: 'h1', accounts });
      expect(out).toEqual({ imported: 1, skipped: 0 });
    });
  });

  describe('transactions', () => {
    it('getTransactions sends only householdId when no options are given', () => {
      service.getTransactions('h1').subscribe();
      answer('GET', `${base}/transactions?householdId=h1`, { items: [], total: 0, page: 1, pageSize: 50, hasMore: false });
    });

    it('getTransactions maps every option to its query parameter, in order', () => {
      let out: unknown;
      service
        .getTransactions('h1', { month: '2026-06', accountId: 'a1', type: 'expense', category: 'lf', page: 2, pageSize: 20 })
        .subscribe(r => (out = r));
      const paged = { items: [{ id: 't1' }], total: 1, page: 2, pageSize: 20, hasMore: false };
      answer(
        'GET',
        `${base}/transactions?householdId=h1&month=2026-06&accountId=a1&type=expense&category=lf&page=2&pageSize=20`,
        paged,
      );
      expect(out).toEqual(paged);
    });

    it('getTransactions drops page and pageSize when they are 0 (falsy)', () => {
      service.getTransactions('h1', { page: 0, pageSize: 0 }).subscribe();
      answer('GET', `${base}/transactions?householdId=h1`, { items: [], total: 0, page: 1, pageSize: 50, hasMore: false });
    });

    it('createTransaction POSTs the body and unwraps data', () => {
      const body = {
        householdId: 'h1', accountId: 'a1', description: 'Mercado', amount: 100,
        currency: 'BRL', date: '2026-06-15', type: 'expense' as const, category: 'lf' as const,
      };
      let out: unknown;
      service.createTransaction(body).subscribe(r => (out = r));
      const req = answer('POST', `${base}/transactions`, { id: 't1' });
      expect(req.request.body).toEqual(body);
      expect(out).toEqual({ id: 't1' });
    });

    it('updateTransaction PUTs to /transactions/{id} with the body', () => {
      const body = { amount: 90, clearPlanningItemId: true };
      service.updateTransaction('t1', body).subscribe();
      const req = answer('PUT', `${base}/transactions/t1`, { id: 't1' });
      expect(req.request.body).toEqual(body);
    });

    it('deleteTransaction sends DELETE and unwraps the boolean', () => {
      let out: boolean | undefined;
      service.deleteTransaction('t1').subscribe(r => (out = r));
      answer('DELETE', `${base}/transactions/t1`, true);
      expect(out).toBe(true);
    });

    it('importTransactions POSTs { householdId, transactions } to /transactions/import', () => {
      const transactions = [{
        householdId: 'h1', description: 'x', amount: 1, currency: 'BRL',
        date: '2026-06-15', type: 'income' as const,
      }];
      let out: unknown;
      service.importTransactions('h1', transactions).subscribe(r => (out = r));
      const req = answer('POST', `${base}/transactions/import`, { imported: 1, skipped: 0 });
      expect(req.request.body).toEqual({ householdId: 'h1', transactions });
      expect(out).toEqual({ imported: 1, skipped: 0 });
    });
  });

  describe('planning (lives under /api/planning, not /api/finance)', () => {
    const planning = `${environment.apiUrl}/planning`;

    it('getPlanningItems sends householdId and month when given', () => {
      service.getPlanningItems('h1', '2026-06').subscribe();
      answer('GET', `${planning}?householdId=h1&month=2026-06`, []);
    });

    it('getPlanningItems sends only householdId when month is omitted', () => {
      service.getPlanningItems('h1').subscribe();
      answer('GET', `${planning}?householdId=h1`, []);
    });

    it('createPlanningItem POSTs to /planning with the body', () => {
      const body = {
        householdId: 'h1', description: 'Aluguel', amount: 1000, currency: 'BRL',
        type: 'fixed' as const, dayOfMonth: 5,
      };
      let out: unknown;
      service.createPlanningItem(body).subscribe(r => (out = r));
      const req = answer('POST', planning, { id: 'p1' });
      expect(req.request.body).toEqual(body);
      expect(out).toEqual({ id: 'p1' });
    });

    it('updatePlanningItem PUTs to /planning/{id} with the body', () => {
      const body = {
        description: 'Aluguel', amount: 1100, currency: 'BRL', type: 'fixed' as const,
        installmentsPaid: 0, isActive: true,
      };
      service.updatePlanningItem('p1', body).subscribe();
      const req = answer('PUT', `${planning}/p1`, { id: 'p1' });
      expect(req.request.body).toEqual(body);
    });

    it('deletePlanningItem sends DELETE to /planning/{id}', () => {
      let out: boolean | undefined;
      service.deletePlanningItem('p1').subscribe(r => (out = r));
      answer('DELETE', `${planning}/p1`, true);
      expect(out).toBe(true);
    });
  });

  describe('budget and rates', () => {
    it('getBudget GETs /budget with householdId', () => {
      service.getBudget('h1').subscribe();
      answer('GET', `${base}/budget?householdId=h1`, { householdId: 'h1' });
    });

    it('upsertBudget PUTs the body to /budget and unwraps data', () => {
      const body = { householdId: 'h1', income: 5000, incomeCurrency: 'BRL', goals: { lf: 50 } };
      let out: unknown;
      service.upsertBudget(body).subscribe(r => (out = r));
      const req = answer('PUT', `${base}/budget`, { householdId: 'h1' });
      expect(req.request.body).toEqual(body);
      expect(out).toEqual({ householdId: 'h1' });
    });

    it('getRates GETs /rates with householdId', () => {
      service.getRates('h1').subscribe();
      answer('GET', `${base}/rates?householdId=h1`, { rates: {} });
    });

    it('upsertRates PUTs the body to /rates and unwraps data', () => {
      const body = { householdId: 'h1', rates: { EUR: 6 } };
      let out: unknown;
      service.upsertRates(body).subscribe(r => (out = r));
      const req = answer('PUT', `${base}/rates`, { rates: { EUR: 6 } });
      expect(req.request.body).toEqual(body);
      expect(out).toEqual({ rates: { EUR: 6 } });
    });
  });

  describe('dashboard', () => {
    it('getDashboard sends householdId and month and unwraps data', () => {
      let out: unknown;
      service.getDashboard('h1', '2026-06').subscribe(r => (out = r));
      answer('GET', `${base}/dashboard?householdId=h1&month=2026-06`, { totalIncome: 10 });
      expect(out).toEqual({ totalIncome: 10 });
    });
  });

  it('propagates an HTTP error to the subscriber', () => {
    let status: number | undefined;
    service.getAccounts('h1').subscribe({ error: e => (status = e.status) });
    http.expectOne({ method: 'GET', url: `${base}/accounts?householdId=h1` })
      .flush('boom', { status: 500, statusText: 'Server Error' });
    expect(status).toBe(500);
  });
});
