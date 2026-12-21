import { beforeEach, describe, expect, it } from 'vitest';
import { setLocale, t, hasText } from '@/i18n';
import { closestToDone, groupByMetric, metricName } from './achievements';

const item = (id, metric, target, progress, state = 'inProgress') => ({ id, metric, target, progress, state, tier: id });

describe('achievements', () => {
  beforeEach(() => setLocale('en'));

  it('junta por dado e ordena pelo nome que o utilizador vê', () => {
    const groups = groupByMetric([item(1, 'walked', 10, 5), item(2, 'mined', 100, 100, 'done'), item(3, 'mined', 200, 150)]);

    expect(groups.map(({ metric, completed, items }) => [metric, completed, items.length])).toEqual([['mined', 1, 2], ['walked', 0, 1]]);
  });

  it('mostra as três em curso mais perto do fim, uma por dado', () => {
    const list = [
      item(1, 'mined', 100, 90), item(2, 'mined', 200, 90), item(3, 'walked', 10, 5), item(4, 'jumps', 10, 8),
      item(5, 'deaths', 10, 1), item(6, 'mobs', 10, 10, 'done'), item(7, 'bred', 10, 0, 'locked'),
    ];

    expect(closestToDone(list).map(({ id }) => id)).toEqual([1, 4, 3]);
  });

  it('usa o nome do dado quando ainda não há texto', () => {
    expect(metricName('mined')).toBe('Blocks mined');
    expect(metricName('brandNew')).toBe('brandNew');
  });

  // The same list as SaveMetricKeys.cs.
  it.each(('fish species depth haul missions recipes recipeUpgrades photos mined debris crafted walked mobs jumps deaths playtime '
    + 'harpoon weaponHunts melee weapons collected blockKinds diamonds craftedKinds mobKinds dragons withers pickedUp toolsBroken '
    + 'swum sailed ridden glided climbed damage sleeps trades bred fished chests enchanted raids').split(' '))('tem texto para %s', (metric) => {
    expect(hasText(`metrics.${metric}`), t(`metrics.${metric}`)).toBe(true);
  });
});
