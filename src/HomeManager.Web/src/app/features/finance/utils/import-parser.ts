import { TransactionCategory } from '../../../core/models/finance-transaction.model';

export interface ParsedTransaction {
  accountId?: string;
  description: string;
  amount: number;
  currency: string;
  date: string;
  type: 'income' | 'expense';
  category?: TransactionCategory;
  refMonth?: string;
}

export interface ParsedAccount {
  name: string;
  currency: string;
  type: 'account' | 'cc';
  closeDay?: number;
  closeMonthIsNext: boolean;
  dueDay?: number;
  limit?: number;
}

export interface ValidationError {
  index: number;
  field: string;
  message: string;
}

export type ImportMode = 'transactions' | 'accounts';

export const VALID_TYPES = ['income', 'expense'];
export const VALID_CATEGORIES = ['lf', 'cf', 'co', 'mt', 'pr', 'es'];
export const VALID_CURRENCIES = ['BRL', 'EUR', 'USD', 'PYG'];
export const VALID_ACCOUNT_TYPES = ['account', 'cc'];

export interface ImportParseResult {
  parseError: string;
  validationErrors: ValidationError[];
  transactions: ParsedTransaction[];
  accounts: ParsedAccount[];
}

/** Parses the raw textarea content. Blank input yields an empty (no error) result. */
export function parseImportJson(value: string, mode: ImportMode): ImportParseResult {
  const result: ImportParseResult = { parseError: '', validationErrors: [], transactions: [], accounts: [] };

  if (!value.trim()) return result;

  let parsed: unknown;
  try {
    parsed = JSON.parse(value);
  } catch (e: unknown) {
    result.parseError = e instanceof Error ? e.message : 'Erro de parse';
    return result;
  }

  if (!Array.isArray(parsed)) {
    result.parseError = 'O JSON deve ser um array [ ... ]';
    return result;
  }

  if (mode === 'transactions') {
    const r = validateTransactions(parsed);
    result.validationErrors = r.errors;
    result.transactions = r.transactions;
  } else {
    const r = validateAccounts(parsed);
    result.validationErrors = r.errors;
    result.accounts = r.accounts;
  }
  return result;
}

/** Validates transaction items. Returns no transactions if there is any error. */
export function validateTransactions(parsed: unknown[]): { errors: ValidationError[]; transactions: ParsedTransaction[] } {
  const errors: ValidationError[] = [];
  const transactions: ParsedTransaction[] = [];

  for (let i = 0; i < parsed.length; i++) {
    const item = parsed[i] as Record<string, unknown>;

    if (!item['description'] || typeof item['description'] !== 'string') {
      errors.push({ index: i, field: 'description', message: 'Obrigatório e deve ser string' });
    }
    if (!item['amount'] || typeof item['amount'] !== 'number' || (item['amount'] as number) <= 0) {
      errors.push({ index: i, field: 'amount', message: 'Obrigatório, número > 0' });
    }
    if (!item['currency'] || !VALID_CURRENCIES.includes(item['currency'] as string)) {
      errors.push({ index: i, field: 'currency', message: `Deve ser um de: ${VALID_CURRENCIES.join(', ')}` });
    }
    if (!item['date'] || typeof item['date'] !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(item['date'] as string)) {
      errors.push({ index: i, field: 'date', message: 'Obrigatório, formato YYYY-MM-DD' });
    }
    if (!item['type'] || !VALID_TYPES.includes(item['type'] as string)) {
      errors.push({ index: i, field: 'type', message: `Deve ser 'income' ou 'expense'` });
    }
    if (item['category'] && !VALID_CATEGORIES.includes(item['category'] as string)) {
      errors.push({ index: i, field: 'category', message: `Deve ser um de: ${VALID_CATEGORIES.join(', ')}` });
    }
    if (item['refMonth'] && !/^\d{4}-\d{2}$/.test(item['refMonth'] as string)) {
      errors.push({ index: i, field: 'refMonth', message: 'Formato YYYY-MM' });
    }

    if (errors.filter(e => e.index === i).length === 0) {
      transactions.push({
        accountId: item['accountId'] as string | undefined,
        description: item['description'] as string,
        amount: item['amount'] as number,
        currency: item['currency'] as string,
        date: item['date'] as string,
        type: item['type'] as 'income' | 'expense',
        category: item['category'] as TransactionCategory | undefined,
        refMonth: item['refMonth'] as string | undefined,
      });
    }
  }

  return { errors, transactions: errors.length === 0 ? transactions : [] };
}

/** Validates account items. Returns no accounts if there is any error. */
export function validateAccounts(parsed: unknown[]): { errors: ValidationError[]; accounts: ParsedAccount[] } {
  const errors: ValidationError[] = [];
  const accounts: ParsedAccount[] = [];

  for (let i = 0; i < parsed.length; i++) {
    const item = parsed[i] as Record<string, unknown>;

    if (!item['name'] || typeof item['name'] !== 'string' || !(item['name'] as string).trim()) {
      errors.push({ index: i, field: 'name', message: 'Obrigatório e deve ser string' });
    }
    if (!item['currency'] || !VALID_CURRENCIES.includes(item['currency'] as string)) {
      errors.push({ index: i, field: 'currency', message: `Deve ser um de: ${VALID_CURRENCIES.join(', ')}` });
    }
    if (!item['type'] || !VALID_ACCOUNT_TYPES.includes(item['type'] as string)) {
      errors.push({ index: i, field: 'type', message: `Deve ser 'account' ou 'cc'` });
    }
    if (item['type'] === 'cc') {
      if (item['closeDay'] !== undefined && item['closeDay'] !== null) {
        const d = item['closeDay'] as number;
        if (typeof d !== 'number' || d < 1 || d > 31) {
          errors.push({ index: i, field: 'closeDay', message: 'Deve ser número entre 1 e 31' });
        }
      }
      if (item['dueDay'] !== undefined && item['dueDay'] !== null) {
        const d = item['dueDay'] as number;
        if (typeof d !== 'number' || d < 1 || d > 31) {
          errors.push({ index: i, field: 'dueDay', message: 'Deve ser número entre 1 e 31' });
        }
      }
    }

    if (errors.filter(e => e.index === i).length === 0) {
      const isCC = item['type'] === 'cc';
      accounts.push({
        name: (item['name'] as string).trim(),
        currency: item['currency'] as string,
        type: item['type'] as 'account' | 'cc',
        closeDay: isCC ? (item['closeDay'] as number | undefined) : undefined,
        closeMonthIsNext: isCC ? !!(item['closeMonthIsNext'] as boolean | undefined) : false,
        dueDay: isCC ? (item['dueDay'] as number | undefined) : undefined,
        limit: isCC ? (item['limit'] as number | undefined) : undefined,
      });
    }
  }

  return { errors, accounts: errors.length === 0 ? accounts : [] };
}
