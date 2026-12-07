import { PriceSlotDto } from '../models/api.models';
import { dayTickLabels, formatCents, formatSlot, onTimeGrid, summarize, utc } from './prices';

const slot = (id: number, hourUtc: number, eurPerKWh: number): PriceSlotDto => ({
  id,
  market: 'AT',
  startUtc: `2026-12-07T${String(hourUtc).padStart(2, '0')}:00:00Z`,
  endUtc: `2026-12-07T${String(hourUtc + 1).padStart(2, '0')}:00:00Z`,
  priceEurPerMWh: eurPerKWh * 1000,
  priceEurPerKWh: eurPerKWh,
  fetchedAtUtc: '2026-12-06T13:00:00Z',
});

describe('price helpers', () => {
  it('shows cent per kWh on the Austrian clock', () => {
    expect(formatCents(0.12345)).toBe('12.35 ct/kWh');
    expect(formatCents(-0.004)).toBe('-0.40 ct/kWh');
    // 13:00 UTC is 14:00 in Vienna in winter
    expect(formatSlot(slot(1, 13, 0.1))).toBe('14:00–15:00');
  });

  it('reads timestamps without an offset as UTC', () => {
    expect(utc('2026-12-07T13:00:00').toISOString()).toBe('2026-12-07T13:00:00.000Z');
    expect(utc('2026-12-07T14:00:00+01:00').toISOString()).toBe('2026-12-07T13:00:00.000Z');
  });

  it('marks the 3 cheapest and 3 most expensive hours of a day', () => {
    const day = Array.from({ length: 24 }, (_, h) => slot(h + 1, h, 0.1 + ((h * 7) % 24) / 100));
    const s = summarize(day)!;
    const count = (level: string) => [...s.levels.values()].filter((l) => l === level).length;
    expect([count('cheap'), count('expensive'), count('normal')]).toEqual([3, 3, 18]);
    expect(s.min.priceEurPerKWh).toBe(0.1);
    expect(s.max.priceEurPerKWh).toBeCloseTo(0.33);
    expect(s.levels.get(s.min.id)).toBe('cheap');
    expect(s.levels.get(s.max.id)).toBe('expensive');
    expect(s.average).toBeCloseTo(0.215);
  });

  it('never marks an hour both cheap and expensive, and marks nothing when all prices are equal', () => {
    const two = summarize([slot(1, 0, 0.1), slot(2, 1, 0.2)])!;
    expect([...two.levels.values()]).toEqual(['cheap', 'expensive']);
    const flat = summarize([slot(1, 0, 0.1), slot(2, 1, 0.1), slot(3, 2, 0.1)])!;
    expect([...flat.levels.values()]).toEqual(['normal', 'normal', 'normal']);
    expect(summarize([])).toBeNull();
  });
});

describe('history time axis', () => {
  it('puts a gap where hours are missing instead of joining the neighbours', () => {
    const grid = onTimeGrid([slot(1, 0, 0.1), slot(2, 1, 0.2), slot(3, 4, 0.3)]);
    expect(grid.map((s) => s?.id ?? null)).toEqual([1, 2, null, null, 3]);
    expect(onTimeGrid([])).toEqual([]);
  });

  it('labels each day once, and thins the labels on long ranges', () => {
    const hour = 3600_000;
    const start = Date.parse('2026-12-01T23:00:00Z'); // 00:00 on 2 Dec in Vienna
    const grid = new Array(3 * 24).fill(null);
    expect(dayTickLabels(grid, start, hour).filter(Boolean)).toEqual(['Wed 2 Dec', 'Thu 3 Dec', 'Fri 4 Dec']);
    const month = new Array(30 * 24).fill(null);
    expect(dayTickLabels(month, start, hour).filter(Boolean).length).toBeLessThanOrEqual(8);
    expect(dayTickLabels(month, start, hour, 3).filter(Boolean).length).toBeLessThanOrEqual(3);
    // Starts at 22:00 Vienna: the 2-hour stub of the first day gets no label of its own.
    const late = Date.parse('2026-12-01T21:00:00Z');
    expect(dayTickLabels(new Array(50).fill(null), late, hour).filter(Boolean)).toEqual(['Wed 2 Dec', 'Thu 3 Dec']);
  });
});
