import { formatNumber, locale, t } from '@/i18n';
import looks from './achievement-looks.json';
import { metricName } from './achievements';

const { glyphs, families, parts, metrics } = looks;

const NUMERALS = [[1000, 'M'], [900, 'CM'], [500, 'D'], [400, 'CD'], [100, 'C'], [90, 'XC'], [50, 'L'], [40, 'XL'], [10, 'X'], [9, 'IX'], [5, 'V'], [4, 'IV'], [1, 'I']];
const roman = (value) => NUMERALS
  .reduce(([text, left], [size, sign]) => [text + sign.repeat(Math.floor(left / size)), left % size], ['', value])[0];

/** The most specific part of "auto:concept:kind" that has a symbol of its own. */
const familySymbol = (metric) => {
  const found = metric.startsWith('auto:')
    && metric.split(':').slice(1).reverse().map((part) => parts[part]).find((family) => family && family !== 'generic');
  return families[found || 'generic'];
};

const textsOf = ({ metric, target }) => {
  const own = metrics[metric];
  const n = formatNumber(target);
  if (own) {
    const [title, one, many] = own[locale.value];
    return { symbol: own.symbol, title, description: target === 1 ? one : many.replace('{n}', n) };
  }
  const name = metric.startsWith('auto:') ? metricName(metric) : null;
  const isNamed = Boolean(name) && name !== t('metrics.unknown');
  return {
    symbol: familySymbol(metric),
    title: isNamed ? name : t('achievementList.feat'),
    description: isNamed ? t('achievementList.reachNamed', { n, name }) : t('achievementList.reachUnnamed', { n }),
  };
};

const officialOf = ({ steam }) => (steam.name
  ? { symbol: metrics.steam.symbol, title: steam.name[locale.value], description: steam.description?.[locale.value] ?? '' }
  : { symbol: 'lock', title: t('game.steamHidden'), description: t('game.steamHiddenText') });

/** What an achievement shows wherever it appears: symbol, title, description and colour. */
export const lookOf = (achievement) => {
  const { steam, difficulty, position, positions } = achievement;
  const texts = steam ? officialOf(achievement) : textsOf(achievement);
  const numeral = !steam && positions > 1 && position ? ` ${roman(position)}` : '';
  return { ...texts, title: texts.title + numeral, path: glyphs[texts.symbol], color: `var(--ach-tile-${difficulty})` };
};
