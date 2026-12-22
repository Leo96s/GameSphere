import { readFileSync } from 'node:fs';
import { renderToString } from '@vue/server-renderer';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { createSSRApp, h } from 'vue';
import DifficultyChip from '@/components/game/DifficultyChip.vue';
import { groupByMetric } from '@/features/library/achievements';
import en from '@/i18n/en';
import pt from '@/i18n/pt';
import { setLocale } from '@/i18n';
import LandingPage from '@/views/Landing/LandingPage.vue';

vi.mock('@/services/authService', () => ({ getCurrentUser: () => null }));
vi.mock('vue-router', () => ({ RouterLink: (_, { slots }) => slots.default?.() }));

const render = (component, props) => renderToString(createSSRApp({ render: () => h(component, props) }));
const text = (html) => html.replace(/<!--.*?-->/g, '').replace(/<[^>]*>/g, ' ').replace(/\s+/g, ' ').trim();
const scale = [['easy', 50], ['medium', 100], ['hard', 250], ['epic', 600], ['legendary', 1200], ['unique', 2500], ['godGamer', 5000]];

describe.each([['pt', pt], ['en', en]])('etiquetas e listas em %s', (language, messages) => {
  beforeEach(() => setLocale(language));

  it.each(scale)('escreve o nome e o XP de %s', async (difficulty, xp) => {
    const html = await render(DifficultyChip, { difficulty, xp });

    expect(text(html)).toBe(`${messages.difficulty[difficulty]} ${xp} XP`);
    const classes = [...html.matchAll(/class="([^"]*)"/g)].map(([, value]) => value.split(' '));
    expect(classes.some((names) => names.includes('chip') && names.includes(difficulty))).toBe(true);
  });

  it('não fica em branco com uma dificuldade desconhecida e não inventa XP', async () => {
    const shown = text(await render(DifficultyChip, { difficulty: 'mythic' }));

    expect(shown).toBe('difficulty.mythic');
  });

  it('a página de entrada mostra os sete degraus por ordem', async () => {
    const page = text(await render(LandingPage, {}));
    const steps = scale.map(([difficulty, xp]) => `${messages.difficulty[difficulty]} ${xp} XP`).join(' ');

    expect(page).toContain(steps);
  });

  it('dá nome às métricas novas das gerais e avisa do DLC', () => {
    const groups = groupByMetric([{ metric: 'completeGames', state: 'done' }, { metric: 'dedicatedGames', state: 'locked' }]);

    expect(groups.map((group) => group.name).sort()).toEqual([messages.metrics.completeGames, messages.metrics.dedicatedGames].sort());
    expect(messages.medals.generalHint).toContain('DLC');
  });
});

describe('brilho com reduzir movimento', () => {
  const css = readFileSync(new URL('../../style.css', import.meta.url), 'utf8');
  const chip = readFileSync(new URL('./DifficultyChip.vue', import.meta.url), 'utf8');

  it('a regra global pára a animação, e o brilho não fica sobre o texto depois de parar', () => {
    const reduced = css.slice(css.indexOf('@media (prefers-reduced-motion: reduce)'));

    expect(reduced).toMatch(/\*, ::before, ::after \{[^}]*animation-iteration-count: 1 !important/);
    // Sem fill-mode, a etiqueta volta ao estado de repouso, que está fora dela.
    expect(chip).not.toMatch(/forwards|fill-mode|!important/);
    expect(chip).toMatch(/transform: translateX\(-100%\);\s*animation: shine/);
  });
});
