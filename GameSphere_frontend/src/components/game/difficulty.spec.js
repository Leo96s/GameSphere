import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import en from '@/i18n/en';
import pt from '@/i18n/pt';
import { blend, channels, contrast, themes } from './themeColours';

const chip = readFileSync(new URL('./DifficultyChip.vue', import.meta.url), 'utf8');
const difficulties = ['easy', 'medium', 'hard', 'epic', 'legendary', 'unique', 'godGamer'];

describe.each(Object.entries(themes))('etiquetas de dificuldade no tema %s', (_, theme) => {
  it.each(difficulties)('o texto de %s tem contraste de 4,5:1 ou mais', (difficulty) => {
    const name = `difficulty-${difficulty.replace('G', '-g')}`;

    expect(contrast(channels(theme[name].colour), channels(theme[`${name}-ink`].colour))).toBeGreaterThanOrEqual(4.5);
  });

  it('o brilho da lendária não tira o contraste ao texto', () => {
    const { colour: shine, alpha } = theme['difficulty-legendary-shine'];
    const lit = blend(channels(theme['difficulty-legendary'].colour), channels(shine), alpha);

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
