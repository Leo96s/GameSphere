import { describe, expect, it } from 'vitest';
import { toMinutes } from './playTime';

describe('toMinutes', () => {
  it.each([
    ['12', '30', 750],
    ['', '', 0],
    [47, 0, 2820],
    ['100000', '0', 6_000_000],
  ])('junta %s horas e %s minutos', (hours, minutes, total) => expect(toMinutes(hours, minutes)).toBe(total));

  it.each([
    ['-1', '0'], ['1.5', '0'], ['1', '60'], ['1', '-5'], ['100000', '1'], ['abc', '0'],
  ])('recusa %s horas e %s minutos', (hours, minutes) => expect(toMinutes(hours, minutes)).toBeNull());
});
