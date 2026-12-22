import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import en from '@/i18n/en';
import pt from '@/i18n/pt';

const css = readFileSync(new URL('../../style.css', import.meta.url), 'utf8');
const chip = readFileSync(new URL('./DifficultyChip.vue', import.meta.url), 'utf8');
const difficulties = ['easy', 'medium', 'hard', 'epic', 'legendary', 'unique', 'godGamer'];

const block = (selector) => css.match(new RegExp(`\\n${selector} \\{([^}]*)\\}`))[1];
const tokens = (selector) => Object.fromEntries([...block(selector).matchAll(/--([\w-]+):\s*(#[0-9a-f]{6})(?:([0-9a-f]{2}))?;/gi)]
  .map(([, name, colour, alpha]) => [name, { colour, alpha: alpha ? parseInt(alpha, 16) / 255 : 1 }]));
const themes = { light: tokens(':root'), dark: { ...tokens(':root'), ...tokens('\\.dark') } };

const channels = (colour) => [1, 3, 5].map((start) => parseInt(colour.slice(start, start + 2), 16));
const luminance = (rgb) => rgb.map((value) => value / 255)
  .map((value) => (value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4))
  .reduce((total, value, index) => total + value * [0.2126, 0.7152, 0.0722][index], 0);
const contrast = (first, second) => {
  const [high, low] = [luminance(first), luminance(second)].sort((a, b) => b - a);
  return (high + 0.05) / (low + 0.05);
};

describe.each(Object.entries(themes))('etiquetas de dificuldade no tema %s', (_, theme) => {
  it.each(difficulties)('o texto de %s tem contraste de 4,5:1 ou mais', (difficulty) => {
    const name = `difficulty-${difficulty.replace('G', '-g')}`;

    expect(contrast(channels(theme[name].colour), channels(theme[`${name}-ink`].colour))).toBeGreaterThanOrEqual(4.5);
  });

  it('o brilho da lendária não tira o contraste ao texto', () => {
    const { colour: shine, alpha } = theme['difficulty-legendary-shine'];
    const lit = channels(theme['difficulty-legendary'].colour).map((value, index) => value * (1 - alpha) + channels(shine)[index] * alpha);

    expect(contrast(lit, channels(theme['difficulty-legendary-ink'].colour))).toBeGreaterThanOrEqual(4.5);
  });

  it('o dourado não é o amarelo do XP', () => {
    expect(theme['difficulty-legendary'].colour).not.toBe(theme.earned.colour);
  });
});

describe('etiquetas de dificuldade no escuro', () => {
  it.each(['easy', 'medium', 'hard', 'epic', 'unique'])('%s tem fundo forte com texto branco e distingue-se do cartão', (difficulty) => {
    const { dark } = themes;

    expect(dark[`difficulty-${difficulty}-ink`].colour).toBe('#ffffff');
    expect(contrast(channels(dark[`difficulty-${difficulty}`].colour), channels(dark.card.colour))).toBeGreaterThanOrEqual(3);
  });
});

describe('etiquetas de dificuldade', () => {
  it('têm nome nas duas línguas e estilo para cada dificuldade', () => {
    for (const messages of [pt, en]) expect(Object.keys(messages.difficulty)).toEqual(difficulties);
    for (const difficulty of difficulties) expect(chip).toContain(`.${difficulty} {`);
  });
});
