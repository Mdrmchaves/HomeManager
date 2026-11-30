import { parseImportJson, validateAccounts, validateTransactions } from './import-parser';

const tx = (o: Record<string, unknown> = {}) => ({
  description: 'Salário', amount: 1500, currency: 'EUR', date: '2026-04-01', type: 'income', ...o,
});

describe('parseImportJson', () => {
  it('blank input yields an empty result without error', () => {
    for (const v of ['', '   ', '\n\t']) {
      expect(parseImportJson(v, 'transactions')).toEqual({
        parseError: '', validationErrors: [], transactions: [], accounts: [],
      });
    }
  });

  it('malformed JSON sets the parser message', () => {
    const r = parseImportJson('[{', 'transactions');
    expect(r.parseError).not.toBe('');
    expect(r.transactions).toEqual([]);
  });

  it('non-array JSON is rejected', () => {
    expect(parseImportJson('{"a":1}', 'transactions').parseError).toBe('O JSON deve ser um array [ ... ]');
    expect(parseImportJson('42', 'accounts').parseError).toBe('O JSON deve ser um array [ ... ]');
  });

  it('empty array is valid and produces nothing', () => {
    const r = parseImportJson('[]', 'transactions');
    expect(r.parseError).toBe('');
    expect(r.validationErrors).toEqual([]);
    expect(r.transactions).toEqual([]);
  });

  it('dispatches by mode', () => {
    const t = parseImportJson(JSON.stringify([tx()]), 'transactions');
    expect(t.transactions).toHaveLength(1);
    expect(t.accounts).toHaveLength(0);

    const a = parseImportJson(JSON.stringify([{ name: 'X', currency: 'BRL', type: 'account' }]), 'accounts');
    expect(a.accounts).toHaveLength(1);
    expect(a.transactions).toHaveLength(0);
  });

  it('a transaction array parsed in accounts mode reports validation errors', () => {
    const r = parseImportJson(JSON.stringify([tx()]), 'accounts');
    expect(r.validationErrors.map(e => e.field)).toEqual(['name', 'type']);
  });

  it('null array item throws (current behavior: no guard for non-object items)', () => {
    expect(() => parseImportJson('[null]', 'transactions')).toThrow();
  });
});

describe('validateTransactions', () => {
  it('accepts a valid income and a valid expense with category', () => {
    const r = validateTransactions([tx(), tx({ type: 'expense', category: 'cf', refMonth: '2026-04', accountId: 'a1' })]);
    expect(r.errors).toEqual([]);
    expect(r.transactions).toHaveLength(2);
    expect(r.transactions[1]).toMatchObject({ category: 'cf', refMonth: '2026-04', accountId: 'a1' });
  });

  it('accepts null category (income) and keeps it', () => {
    const r = validateTransactions([tx({ category: null })]);
    expect(r.errors).toEqual([]);
    expect(r.transactions[0].category).toBeNull();
  });

  it.each([
    ['description', { description: '' }],
    ['description', { description: 5 }],
    ['amount', { amount: 0 }],
    ['amount', { amount: -3 }],
    ['amount', { amount: '10' }],
    ['currency', { currency: 'GBP' }],
    ['currency', { currency: undefined }],
    ['date', { date: '01/04/2026' }],
    ['date', { date: '2026-4-1' }],
    ['type', { type: 'transfer' }],
    ['category', { category: 'xx' }],
    ['refMonth', { refMonth: '2026-4' }],
  ])('flags %s for %j', (field, override) => {
    const r = validateTransactions([tx(override)]);
    expect(r.errors.map(e => e.field)).toContain(field);
    expect(r.transactions).toEqual([]);
  });

  it('reports the index of the failing record and discards all valid ones', () => {
    const r = validateTransactions([tx(), tx({ amount: 0 }), tx()]);
    expect(r.errors).toEqual([{ index: 1, field: 'amount', message: 'Obrigatório, número > 0' }]);
    expect(r.transactions).toEqual([]);
  });

  it('collects several errors for one record', () => {
    const r = validateTransactions([{}]);
    expect(r.errors.map(e => e.field)).toEqual(['description', 'amount', 'currency', 'date', 'type']);
  });

  it('error messages list the allowed values', () => {
    const r = validateTransactions([tx({ currency: 'GBP', category: 'zz' })]);
    expect(r.errors.find(e => e.field === 'currency')!.message).toBe('Deve ser um de: BRL, EUR, USD, PYG');
    expect(r.errors.find(e => e.field === 'category')!.message).toBe('Deve ser um de: lf, cf, co, mt, pr, es');
  });

  it('does not cross-check date calendar validity (2026-13-45 passes)', () => {
    expect(validateTransactions([tx({ date: '2026-13-45' })]).errors).toEqual([]);
  });

  it('empty list is valid', () => {
    expect(validateTransactions([])).toEqual({ errors: [], transactions: [] });
  });
});

describe('validateAccounts', () => {
  it('accepts a plain account and trims the name', () => {
    const r = validateAccounts([{ name: '  Conta  ', currency: 'BRL', type: 'account' }]);
    expect(r.errors).toEqual([]);
    expect(r.accounts[0]).toEqual({
      name: 'Conta', currency: 'BRL', type: 'account',
      closeDay: undefined, closeMonthIsNext: false, dueDay: undefined, limit: undefined,
    });
  });

  it('keeps cc-only fields for a cc and defaults closeMonthIsNext to false', () => {
    const r = validateAccounts([{ name: 'Nu', currency: 'BRL', type: 'cc', closeDay: 3, dueDay: 10, limit: 5000 }]);
    expect(r.accounts[0]).toMatchObject({ closeDay: 3, dueDay: 10, limit: 5000, closeMonthIsNext: false });
  });

  it('honors closeMonthIsNext for a cc', () => {
    const r = validateAccounts([{ name: 'Nu', currency: 'BRL', type: 'cc', closeMonthIsNext: true }]);
    expect(r.accounts[0].closeMonthIsNext).toBe(true);
  });

  it('drops cc-only fields for a plain account', () => {
    const r = validateAccounts([{ name: 'A', currency: 'BRL', type: 'account', closeDay: 3, closeMonthIsNext: true, limit: 9 }]);
    expect(r.accounts[0]).toMatchObject({ closeDay: undefined, closeMonthIsNext: false, limit: undefined });
  });

  it.each([
    ['name', { name: '   ' }],
    ['name', { name: 3 }],
    ['currency', { currency: 'JPY' }],
    ['type', { type: 'savings' }],
    ['closeDay', { type: 'cc', closeDay: 0 }],
    ['closeDay', { type: 'cc', closeDay: 32 }],
    ['closeDay', { type: 'cc', closeDay: '5' }],
    ['dueDay', { type: 'cc', dueDay: 40 }],
  ])('flags %s for %j', (field, override) => {
    const r = validateAccounts([{ name: 'A', currency: 'BRL', type: 'account', ...override }]);
    expect(r.errors.map(e => e.field)).toContain(field);
    expect(r.accounts).toEqual([]);
  });

  it('does not validate closeDay on non-cc accounts', () => {
    expect(validateAccounts([{ name: 'A', currency: 'BRL', type: 'account', closeDay: 99 }]).errors).toEqual([]);
  });

  it('null closeDay on a cc is accepted', () => {
    const r = validateAccounts([{ name: 'A', currency: 'BRL', type: 'cc', closeDay: null }]);
    expect(r.errors).toEqual([]);
    expect(r.accounts[0].closeDay).toBeNull();
  });

  it('empty list is valid', () => {
    expect(validateAccounts([])).toEqual({ errors: [], accounts: [] });
  });
});
