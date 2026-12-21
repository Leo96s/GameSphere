import { ref } from 'vue';
import en from './en';
import pt from './pt';

const messages = { pt, en };
const storageKey = 'gamesphere-language';

const readInitial = () => {
  if (typeof window === 'undefined') return 'pt';
  const stored = window.localStorage?.getItem(storageKey);
  if (messages[stored]) return stored;
  return navigator.language?.toLowerCase().startsWith('pt') ? 'pt' : 'en';
};

export const locale = ref(readInitial());

const intlLocale = () => (locale.value === 'pt' ? 'pt-PT' : 'en-GB');

const applyToDocument = () => {
  if (typeof document !== 'undefined') document.documentElement.lang = intlLocale();
};

applyToDocument();

export const setLocale = (value) => {
  if (!messages[value]) return;
  locale.value = value;
  if (typeof window !== 'undefined') window.localStorage?.setItem(storageKey, value);
  applyToDocument();
};

/** Text for a key such as "library.title". Uses the current language, so templates update when it changes. */
export const t = (key, params = {}) => {
  const text = key.split('.').reduce((value, part) => value?.[part], messages[locale.value]);
  return (text ?? key).replace(/\{(\w+)\}/g, (match, name) => params[name] ?? match);
};

export const hasText = (key) => t(key) !== key;

export const formatNumber = (value, digits = 0) =>
  new Intl.NumberFormat(intlLocale(), { maximumFractionDigits: digits }).format(value);

/** Text with a number, from the keys "<key>_one" and "<key>_other". */
export const tn = (key, count) => t(`${key}_${count === 1 ? 'one' : 'other'}`, { count: formatNumber(count) });

export const formatDate = (value) =>
  new Intl.DateTimeFormat(intlLocale(), { day: '2-digit', month: '2-digit', year: 'numeric', timeZone: value.length === 10 ? 'UTC' : undefined })
    .format(new Date(value));

export const formatHours = (minutes) => `${formatNumber((minutes ?? 0) / 60, 1)} h`;

export const formatBytes = (bytes) => {
  const kilobytes = Math.max(1, bytes / 1024);
  if (kilobytes < 1024) return `${formatNumber(kilobytes)} KB`;
  const megabytes = kilobytes / 1024;
  return megabytes < 1024 ? `${formatNumber(megabytes, 1)} MB` : `${formatNumber(megabytes / 1024, 1)} GB`;
};

/** "today", "3 days ago", or the date when it is more than a month old. */
export const formatAge = (value) => {
  const startOfDay = (date) => new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
  const days = Math.round((startOfDay(new Date()) - startOfDay(new Date(value))) / 86_400_000);
  if (days <= 0) return t('common.today');
  if (days === 1) return t('common.yesterday');
  return days <= 30 ? t('common.daysAgo', { count: days }) : formatDate(value);
};
