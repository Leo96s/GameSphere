import { readFileSync } from 'node:fs';
import { renderToString } from '@vue/server-renderer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createSSRApp, h, ref } from 'vue';
import { setLocale } from '@/i18n';
import MedalChip from './MedalChip.vue';
import MedalItem from './MedalItem.vue';
import MedalsPage from './MedalsPage.vue';
import { bestMedals, closestMedals, generalItem, medalItem } from './medals';

const answers = vi.hoisted(() => ({ medals: [], general: [] }));
const failures = vi.hoisted(() => ({}));
vi.mock('@/services/libraryService', () => ({
  getMedals: () => 'medals', getGeneralAchievements: () => 'general', errorMessage: () => '',
}));
// The server renders before an answer arrives, so the page gets its data at once.
vi.mock('@/composables/useRequest', () => ({
  useRequest: (load) => ({
    data: ref(answers[load()]), error: ref(failures[load()] ?? null), isSlow: ref(false), run: () => {}, cancel: () => {},
  }),
}));

const eight = [5, 15, 40, 100, 250, 500, 1000, 2000];
const medal = (id, group, value, goals = eight) => ({ id, group, value, goals, tier: goals.filter((goal) => value >= goal).length });
const goals = (...pairs) => pairs.map(([target, tier]) => ({ target, tier }));
const COMPLETE = goals([1, 1], [3, 2], [5, 3], [10, 6], [25, 7], [50, 8], [100, 9]);
const general = (id, value, tier) => ({ id, value, tier, goals: COMPLETE, earnedXp: 100, totalXp: 9900 });

const render = (component, props) => {
  const app = createSSRApp({ render: () => h(component, props) });
  app.component('RouterLink', { render() { return h('a', this.$slots.default?.()); } });
  return renderToString(app);
};
const text = (html) => html.replace(/<!--.*?-->/g, '').replace(/<[^>]*>/g, ' ').replace(/\s+/g, ' ').trim();
const section = (html, id) => html.match(new RegExp(`<section[^>]*aria-labelledby="${id}"[\\s\\S]*?</section>`))?.[0] ?? '';

describe('página das medalhas com os níveis novos', () => {
  beforeEach(() => setLocale('en'));
  afterEach(() => {
    Object.assign(answers, { medals: [], general: [] });
    delete failures.medals;
    delete failures.general;
  });

  it('as gerais não entram na contagem, nos filtros nem em Quase a ganhar', async () => {
    Object.assign(answers, {
      medals: [medal('games', 'library', 999), medal('hours', 'hours', 0)],
      // Much closer to the next tier than any medal.
      general: [general('completeGames', 99, 8), general('dedicatedGames', 100, 9)],
    });
    const html = await render(MedalsPage);

    expect(text(html)).toContain('1 of 2 earned');
    expect(text(html)).toContain('All 2 Earned 1 Not earned 1');
    expect(text(section(html, 'closest'))).toContain('999 games in the library');
    expect(text(section(html, 'closest'))).not.toMatch(/100%|dedicated/);
    expect(text(section(html, 'general'))).toContain('99 games at 100%');
    expect(html.indexOf('aria-labelledby="closest"')).toBeLessThan(html.indexOf('aria-labelledby="general"'));
    expect(html.indexOf('aria-labelledby="general"')).toBeLessThan(html.indexOf('id="medals-group"'));
  });

  // Above the general ones there is "almost there", which would push down what the person reads.
  it('as gerais esperam que as medalhas respondam ou falhem', async () => {
    Object.assign(answers, { medals: null, general: [general('completeGames', 1, 1)] });
    expect(section(await render(MedalsPage), 'general')).toBe('');

    failures.medals = new Error('falhou');
    expect(text(section(await render(MedalsPage), 'general'))).toContain('1 game at 100%');
  });

  it('os filtros e os grupos esperam que as gerais respondam ou falhem', async () => {
    Object.assign(answers, { medals: [medal('games', 'library', 7)], general: null });
    const pending = await render(MedalsPage);
    expect(pending).not.toContain('id="medals-group"');
    expect(section(pending, 'medals-library')).toBe('');
    expect(text(section(pending, 'closest'))).toContain('7 games in the library');

    failures.general = new Error('falhou');
    const failed = await render(MedalsPage);
    expect(failed).toContain('id="medals-group"');
    expect(text(section(failed, 'medals-library'))).toContain('7 games in the library');
  });

  it('não parte com uma medalha, uma geral ou um nível que não conhece', async () => {
    Object.assign(answers, {
      medals: [medal('brandNew', 'elsewhere', 7)],
      general: [general('brandNewCounter', 4, 2)],
    });
    const html = await render(MedalsPage);

    expect(text(html)).toContain('brandNew');
    expect(text(html)).toContain('brandNewCounter');
  });

  // A newer server, with a tier above the last one and its goal. The name of that tier is not checked.
  it('não parte com um nível acima dos que conhece', async () => {
    answers.medals = [medal('games', 'library', 20_000, [...eight, 5000, 10_000])];

    expect(answers.medals[0].tier).toBe(10);
    expect(text(await render(MedalsPage))).toContain('20,000 games in the library');
  });

  it('as melhores e as mais perto consideram os níveis 6 a 8', () => {
    const list = [
      medal('games', 'library', 500), medal('hours', 'hours', 1000), medal('saves', 'saves', 2000),
      medal('epic', 'achievements', 250), medal('story', 'dedication', 40),
    ];

    expect(bestMedals(list).map(({ id, tier }) => [id, tier])).toEqual([['saves', 8], ['hours', 7], ['games', 6], ['epic', 5]]);
    expect(closestMedals([medal('games', 'library', 999), medal('hours', 'hours', 1999)]).map(({ id }) => id)).toEqual(['hours', 'games']);
  });
});

describe('texto e desenho dos níveis novos', () => {
  it.each([
    ['pt', ['Épico', 'Lendário', 'Único', 'God Gamer'], 'Tens o nível mais alto.'],
    ['en', ['Epic', 'Legendary', 'Unique', 'God Gamer'], 'You have the highest tier.'],
  ])('em %s o nível está escrito e o topo diz que está completo', async (language, names, complete) => {
    setLocale(language);
    for (const [index, name] of names.entries()) {
      const tier = index + 6;
      const html = await render(MedalItem, { item: generalItem(general('completeGames', COMPLETE[index + 3].target, tier)) });

      expect(html).toContain('aria-hidden="true"');
      expect(text(html)).toContain(`${name}. `);
      expect(text(html).includes(complete)).toBe(tier === 9);
    }
    const top = await render(MedalItem, { item: medalItem(medal('games', 'library', 2000)) });
    expect(text(top)).toContain(complete);
    expect(text(top)).toContain(`${names[2]}. `);
  });

  it('muitos chips lendários e God Gamer não repetem identificadores', async () => {
    const html = await renderToString(createSSRApp({
      render: () => Array.from({ length: 30 }, (_, index) => h(MedalChip, {
        medal: { id: 'games', tier: index % 2 ? 7 : 9, goals: [...eight, 5000] },
      })),
    }));
    const ids = [...html.matchAll(/ id="([^"]+)"/g)].map(([, id]) => id);

    expect(ids).toHaveLength(30);
    expect(new Set(ids).size).toBe(30);
    for (const id of ids) expect(html).toContain(`url(#${id})`);
  });

  it('com menos movimento a animação do brilho corre uma vez e sem duração', () => {
    const css = readFileSync(new URL('../../style.css', import.meta.url), 'utf8');
    const reduced = css.slice(css.indexOf('@media (prefers-reduced-motion: reduce)'));

    expect(reduced).toMatch(/^[^{]*\{\s*\*, ::before, ::after \{/);
    expect(reduced).toMatch(/animation-duration: 0\.01ms !important;\s*animation-iteration-count: 1 !important;/);
  });
});
