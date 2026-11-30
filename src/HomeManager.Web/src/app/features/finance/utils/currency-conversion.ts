/**
 * Converts `amount` from currency `from` to currency `to` using a rate table
 * (each rate is the value of 1 unit of that currency in the base currency).
 *
 * - Without a rate table, only same-currency amounts survive; anything else becomes 0.
 * - A currency missing from the table is treated as rate 1 (silently).
 */
export function convertAmount(
  amount: number,
  from: string,
  to: string,
  rates: Record<string, number> | undefined | null,
): number {
  if (!rates) return from === to ? amount : 0;
  return amount * (rates[from] ?? 1) / (rates[to] ?? 1);
}
