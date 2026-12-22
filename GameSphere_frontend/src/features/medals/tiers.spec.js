import { readFileSync } from 'node:fs';
import { renderToString } from '@vue/server-renderer';
import { beforeEach, describe, expect, it } from 'vitest';
import { createSSRApp, h } from 'vue';
import { blend, channels, contrast, themes } from '@/components/game/themeColours';
import { setLocale } from '@/i18n';
import MedalChip from './MedalChip.vue';
import MedalItem from './MedalItem.vue';
import { generalItem, medalItem } from './medals';

const chip = readFileSync(new URL('./MedalChip.vue', import.meta.url), 'utf8');
const difficultyChip = readFileSync(new URL('../../components/game/DifficultyChip.vue', import.meta.url), 'utf8');
const rainbow = difficultyChip.match(/linear-gradient\(90deg, ([^)]+)\)/)[1].split(', ');

const render = (component, props) => renderToString(createSSRApp({ render: () => h(component, props) }));
const text = (html) => html.replace(/<!--.*?-->/g, '').replace(/<[^>]*>/g, ' ').replace(/\s+/g, ' ').trim();
const count = (html, name) => html.match(new RegExp(`class="${name}[" ]`, 'g'))?.length ?? 0;

const goals = (...pairs) => pairs.map(([target, tier]) => ({ target, tier }));
const HOURS = goals([50, 1], [100, 1], [250, 2], [500, 3], [1000, 4], [2500, 5], [5000, 6], [10_000, 6], [20_000, 7], [50_000, 8], [100_000, 9]);
const COMPLETE = goals([1, 1], [3, 2], [5, 3], [10, 6], [25, 7], [50, 8], [100, 9]);
const general = (id, value, tier, list) => ({ id, value, tier, goals: list, earnedXp: 100, totalXp: 10_700 });
const eight = [5, 15, 40, 100, 250, 500, 1000, 2000];

describe.each(Object.entries(themes))('cores dos níveis novos no tema %s', (_, theme) => {
  const colour = (name) => channels(theme[name].colour);
  const backgrounds = [theme.background.colour, theme.card.colour].map(channels);

  it.each(['epic', 'legendary', 'unique', 'god-gamer'])('%s tem o texto a 4,5:1 e vê-se contra a página e o cartão', (tier) => {
    expect(contrast(colour(tier), colour(`${tier}-ink`))).toBeGreaterThanOrEqual(4.5);
    // The outline of god gamer has many colours, the others have their edge.
    const outlines = tier === 'god-gamer' ? rainbow.map(channels) : [colour(`${tier}-edge`)];
    for (const background of backgrounds) {
      const seen = contrast(colour(tier), background) >= 3 || outlines.every((outline) => contrast(outline, background) >= 3);
      expect(seen, `${tier} on ${background}`).toBe(true);
    }
  });

  it('o brilho do lendário não tira o contraste ao texto', () => {
    const alpha = Number(chip.match(/\.shine \{[^}]*fill-opacity: ([\d.]+)/)[1]);

    expect(contrast(blend(colour('legendary'), colour('legendary-lit'), alpha), colour('legendary-ink'))).toBeGreaterThanOrEqual(4.5);
  });

  it('o lendário não é o ouro nem o amarelo do XP', () => {
    expect([theme.gold.colour, theme.earned.colour]).not.toContain(theme.legendary.colour);
  });
});

describe('chip dos níveis', () => {
  beforeEach(() => setLocale('en'));

  it.each([
    [0, 2, 0, 0], [1, 2, 1, 0], [5, 6, 5, 0], [6, 6, 0, 1], [7, 6, 0, 2], [8, 6, 0, 3], [9, 6, 0, 4],
  ])('no nível %i tem %i pernas de cada lado, %i riscos e %i estrelas', async (tier, legs, grooves, stars) => {
    const html = await render(MedalChip, { medal: { id: 'games', tier, goals: [...eight, 5000].slice(0, 9) } });

    expect([count(html, 'leg'), count(html, 'groove'), count(html, 'star')]).toEqual([legs, grooves, stars]);
  });

  it.each([
    [60, 0, HOURS, '100'], [100, 1, HOURS, '100'], [5000, 5, HOURS, '2,500'], [10_000, 6, HOURS, '10,000'],
    [100_000, 9, HOURS, '100,000'], [9, 3, COMPLETE, '5'],
  ])('com %i no nível %i mostra a meta que dá o nível', async (value, tier, list, shown) => {
    const html = await render(MedalChip, { medal: { id: 'hours', tier, goals: list, value } });

    expect(text(html)).toBe(shown);
  });

  it('o brilho do lendário é cortado pela face, com um identificador próprio em cada um', async () => {
    const html = await renderToString(createSSRApp({
      render: () => [1, 2].map(() => h(MedalChip, { medal: { id: 'games', tier: 7, goals: eight } })),
    }));
    const ids = [...html.matchAll(/<clipPath id="([^"]+)"/g)].map(([, id]) => id);

    expect(new Set(ids).size).toBe(2);
    for (const id of ids) expect(html).toContain(`clip-path="url(#${id})"`);
    expect(await render(MedalChip, { medal: { id: 'games', tier: 6, goals: eight } })).not.toContain('class="shine"');
    expect(chip).not.toMatch(/forwards|fill-mode|!important/);
  });

  it('o contorno do God Gamer tem as cores da etiqueta', async () => {
    const html = await render(MedalChip, { medal: { id: 'games', tier: 9, goals: [...eight, 5000] } });

    expect(rainbow).toHaveLength(5);
    for (const colour of rainbow) expect(html).toContain(`stop-color="${colour}"`);
  });
});

describe('conquistas gerais na lista', () => {
  it.each([
    ['pt', 'Próxima meta: 50, a caminho de bronze', 'Próxima: bronze, com 100'],
    ['en', 'Next goal: 50, towards bronze', 'Next: bronze, at 100'],
  ])('com duas metas num nível, diz em %s o que falta', async (language, first, second) => {
    setLocale(language);
    const shown = async (value) => text(await render(MedalItem, { item: generalItem(general('totalHours', value, 0, HOURS)) }));

    expect(await shown(10)).toContain(first);
    expect(await shown(60)).toContain(second);
  });

  it('junta as metas do mesmo nível e mostra o XP', async () => {
    setLocale('en');
    const shown = text(await render(MedalItem, { item: generalItem(general('totalHours', 60, 0, HOURS)) }));

    expect(shown).toContain('Hours in all games');
    expect(shown).toContain('Not earned. 60 hours in all games');
    expect(shown).toContain('Bronze 50 and 100 Silver 250');
    expect(shown).toContain('Epic 5,000 and 10,000');
    expect(shown).toContain('100 / 10,700 XP');
    // Without the tags, so that the spaces are the ones on the screen.
    const html = await render(MedalItem, { item: generalItem(general('totalHours', 60, 0, HOURS)) });
    expect(html.replace(/<!--.*?-->|<[^>]*>/g, '').replace(/\s+/g, ' ')).toContain('Bronze 50 and 100');
  });

  it('salta os níveis que o grupo não tem e mantém God Gamer com maiúsculas', async () => {
    setLocale('en');
    const shown = async (value, tier) => text(await render(MedalItem, { item: generalItem(general('completeGames', value, tier, COMPLETE)) }));

    expect(await shown(5, 3)).toContain('Next: epic, at 10');
    expect(await shown(50, 8)).toContain('Next: God Gamer, at 100');
    expect(await shown(100, 9)).not.toContain('Next');
    expect(await shown(5, 3)).not.toMatch(/Platinum|Diamond/);
  });

  it.each(['pt', 'en'])('tem nome, unidade e desenho próprios em %s', (language) => {
    setLocale(language);
    const items = ['games', 'totalHours', 'completeGames', 'dedicatedGames'].map((id) => generalItem(general(id, 1, 0, COMPLETE)));

    expect(items.map(({ id }) => id)).toEqual(['games', 'hours', 'fullCard', 'games100h']);
    for (const { name, valueText } of items) expect(`${name} ${valueText}`).not.toMatch(/medals\.|metrics\./);
    expect(items[0].valueText).not.toBe(medalItem({ id: 'games', group: 'library', value: 1, tier: 0, goals: eight }).valueText);
  });

  it('uma medalha continua sem XP e com uma meta por nível', async () => {
    setLocale('en');
    const shown = text(await render(MedalItem, { item: medalItem({ id: 'games', group: 'library', value: 300, tier: 5, goals: eight }) }));

    expect(shown).toContain('Diamond. 300 games in the library');
    expect(shown).toContain('Next: epic, at 500');
    expect(shown).toContain('Diamond 250 Epic 500 Legendary 1,000 Unique 2,000');
    expect(shown).not.toContain('XP');
  });
});
