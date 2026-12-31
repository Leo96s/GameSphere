import { formatNumber, hasText, t } from '@/i18n';

/** The keys of the automatic reading are "auto:concept" or "auto:concept:kind", shown as "Concept (kind)". */
const counterName = (metric) => {
  const [prefix, concept, kind] = metric.split(':');
  const keys = [`counters.${concept}`, ...(kind ? [`counterKinds.${kind}`] : [])];
  if (prefix !== 'auto' || !keys.every(hasText)) return t('metrics.unknown');
  const [name, qualifier] = keys.map((key) => t(key));
  return qualifier ? `${name} (${qualifier})` : name;
};

/** A metric that the interface does not know yet shows with a general name, never with its key. */
export const metricName = (metric) => (hasText(`metrics.${metric}`) ? t(`metrics.${metric}`) : counterName(metric));

export const groupByMetric = (items) => {
  const groups = new Map();
  for (const item of items) {
    if (!groups.has(item.metric)) groups.set(item.metric, { metric: item.metric, name: metricName(item.metric), completed: 0, items: [] });
    const group = groups.get(item.metric);
    group.items.push(item);
    if (item.state === 'done') group.completed += 1;
  }
  return [...groups.values()].sort((a, b) => a.name.localeCompare(b.name));
};

/** The next steps, one for each metric so that the same counter does not fill the list. */
export const closestToDone = (items, count = 3) => {
  const seen = new Set();
  return items.filter((item) => item.state === 'inProgress')
    .sort((a, b) => b.progress / b.target - a.progress / a.target)
    .filter(({ metric }) => !seen.has(metric) && seen.add(metric))
    .slice(0, count);
};

/** Earned first, the newest at the top. Then the missing ones, from the most common to the rarest. */
export const orderSteam = (items) => [...items].sort((a, b) => {
  const isDone = a.state === 'done';
  if (isDone !== (b.state === 'done')) return isDone ? -1 : 1;
  return isDone ? Date.parse(b.earnedAt) - Date.parse(a.earnedAt) : b.steam.percent - a.steam.percent;
});

const DIFFICULTIES = ['easy', 'medium', 'hard', 'epic', 'legendary', 'unique', 'godGamer'];
const time = ({ earnedAt }) => (earnedAt ? Date.parse(earnedAt) : 0);
const hardness = ({ difficulty }) => DIFFICULTIES.indexOf(difficulty);

/**
 * What the list shows, in its order: the earned ones, the newest first, and of the same time the hardest; the missing ones, the closest first;
 * and apart, the hidden ones, of which the server sends no name.
 */
export const listAchievements = (items) => {
  const done = items.filter(({ state }) => state === 'done');
  const missing = items.filter(({ state }) => state !== 'done');
  const isHidden = ({ steam }) => Boolean(steam && !steam.name);
  const ratio = ({ progress, target }) => progress / target;
  const step = (item) => (item.steam ? 1 : item.position ?? item.tier);
  return {
    done: done.sort((a, b) => time(b) - time(a) || hardness(b) - hardness(a) || b.tier - a.tier),
    todo: missing.filter((item) => !isHidden(item))
      .sort((a, b) => ratio(b) - ratio(a) || step(a) - step(b) || (b.steam?.percent ?? 0) - (a.steam?.percent ?? 0)),
    hidden: missing.filter(isHidden),
  };
};

/** How many players have it, with one decimal at most. */
export const rarityText = (percent) => (percent > 0 && percent < 0.1
  ? t('game.rarityBelow', { percent: formatNumber(0.1, 1) })
  : t('game.rarity', { percent: formatNumber(percent, 1) }));
