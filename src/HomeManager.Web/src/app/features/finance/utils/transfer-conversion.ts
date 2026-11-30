export interface TransferSuggestion {
  toAmount: number;
  /** Empty string when both accounts share the same currency. */
  hint: string;
}

/**
 * Suggests the destination amount of a transfer between two accounts.
 * Same currency: 1:1, no hint. Otherwise converts through the rate table
 * (missing rate or missing table = rate 1), rounded to 2 decimals, and builds the rate hint (4 decimals).
 */
export function suggestTransferAmount(
  amount: number,
  fromCurrency: string,
  toCurrency: string,
  rates: Record<string, number> | undefined | null,
): TransferSuggestion {
  if (fromCurrency === toCurrency) return { toAmount: amount, hint: '' };

  const fromRate = rates?.[fromCurrency] ?? 1;
  const toRate = rates?.[toCurrency] ?? 1;
  const toAmount = Math.round((amount * fromRate) / toRate * 100) / 100;
  const effectiveRate = Math.round((fromRate / toRate) * 10000) / 10000;
  return {
    toAmount,
    hint: `Taxa de câmbio estimada: 1 ${fromCurrency} ≈ ${effectiveRate} ${toCurrency}`,
  };
}

export interface PlanningPrefillSource {
  description: string;
  amount: number;
  currency: string;
  category?: string;
}

export interface TransactionFormCurrent {
  description: string | null;
  amount: number | null;
  currency: string | null;
  category: string | null;
}

/**
 * Fields to patch into the transaction form when a planning item is picked.
 * Only fills fields still at their defaults (empty description/amount/category, currency BRL or empty).
 */
export function buildPlanningPrefillPatch(
  current: TransactionFormCurrent,
  item: PlanningPrefillSource,
): Record<string, unknown> {
  const patch: Record<string, unknown> = {};
  if (!current.description) patch['description'] = item.description;
  if (!current.amount) patch['amount'] = item.amount;
  if (current.currency === 'BRL' || !current.currency) patch['currency'] = item.currency;
  if (!current.category && item.category) patch['category'] = item.category;
  return patch;
}
