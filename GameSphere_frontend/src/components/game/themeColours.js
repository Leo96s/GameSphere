/* Test helpers: the colour tokens of style.css in each theme, and their contrast. */
import { readFileSync } from 'node:fs';

const css = readFileSync(new URL('../../style.css', import.meta.url), 'utf8');

const block = (selector) => css.match(new RegExp(`\\n${selector} \\{([^}]*)\\}`))[1];
const tokens = (selector) => Object.fromEntries([...block(selector).matchAll(/--([\w-]+):\s*(#[0-9a-f]{6})(?:([0-9a-f]{2}))?;/gi)]
  .map(([, name, colour, alpha]) => [name, { colour, alpha: alpha ? parseInt(alpha, 16) / 255 : 1 }]));
export const themes = { light: tokens(':root'), dark: { ...tokens(':root'), ...tokens('\\.dark') } };

export const channels = (colour) => [1, 3, 5].map((start) => parseInt(colour.slice(start, start + 2), 16));
const luminance = (rgb) => rgb.map((value) => value / 255)
  .map((value) => (value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4))
  .reduce((total, value, index) => total + value * [0.2126, 0.7152, 0.0722][index], 0);
export const contrast = (first, second) => {
  const [high, low] = [luminance(first), luminance(second)].sort((a, b) => b - a);
  return (high + 0.05) / (low + 0.05);
};
/** A colour with transparency over another. */
export const blend = (under, over, alpha) => under.map((value, index) => value * (1 - alpha) + over[index] * alpha);
