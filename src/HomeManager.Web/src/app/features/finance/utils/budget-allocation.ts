/** Sum of all category percentages. */
export function totalAllocated(goals: Record<string, number>): number {
  return Object.values(goals).reduce((s, v) => s + v, 0);
}

/** Percentage of a category; missing or 0 -> 0. */
export function goalPercent(goals: Record<string, number>, cat: string): number {
  return goals[cat] || 0;
}

/** Money amount allocated to a category: income * pct / 100. */
export function goalAmount(income: number, goals: Record<string, number>, cat: string): number {
  return income * goalPercent(goals, cat) / 100;
}

/** Returns a new goals map with `cat` clamped to 0..100 (NaN is kept as NaN). */
export function withGoal(goals: Record<string, number>, cat: string, value: number): Record<string, number> {
  return { ...goals, [cat]: Math.min(100, Math.max(0, value)) };
}
