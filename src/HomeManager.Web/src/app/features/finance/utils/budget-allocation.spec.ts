import { goalAmount, goalPercent, totalAllocated, withGoal } from './budget-allocation';

describe('budget allocation', () => {
  const goals = { lf: 10, cf: 50, co: 0, mt: 5.5 };

  it('totalAllocated sums percentages', () => {
    expect(totalAllocated(goals)).toBe(65.5);
    expect(totalAllocated({})).toBe(0);
  });

  it('totalAllocated may exceed 100 (no cap)', () => {
    expect(totalAllocated({ lf: 80, cf: 80 })).toBe(160);
  });

  it('goalPercent returns 0 for missing or zero entries', () => {
    expect(goalPercent(goals, 'cf')).toBe(50);
    expect(goalPercent(goals, 'co')).toBe(0);
    expect(goalPercent(goals, 'es')).toBe(0);
  });

  it('goalAmount is income * pct / 100', () => {
    expect(goalAmount(2000, goals, 'cf')).toBe(1000);
    expect(goalAmount(2000, goals, 'es')).toBe(0);
    expect(goalAmount(0, goals, 'cf')).toBe(0);
  });

  it('withGoal sets a value without mutating the original', () => {
    const next = withGoal(goals, 'co', 20);
    expect(next['co']).toBe(20);
    expect(goals.co).toBe(0);
    expect(next['cf']).toBe(50);
  });

  it('withGoal clamps to 0..100', () => {
    expect(withGoal(goals, 'lf', 150)['lf']).toBe(100);
    expect(withGoal(goals, 'lf', -5)['lf']).toBe(0);
  });

  it('withGoal with NaN stores NaN (current behavior)', () => {
    expect(withGoal(goals, 'lf', NaN)['lf']).toBeNaN();
  });
});
