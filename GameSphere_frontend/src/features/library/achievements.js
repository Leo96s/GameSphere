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

/** How many players have it, with one decimal at most. */
export const rarityText = (percent) => (percent > 0 && percent < 0.1
  ? t('game.rarityBelow', { percent: formatNumber(0.1, 1) })
  : t('game.rarity', { percent: formatNumber(percent, 1) }));
