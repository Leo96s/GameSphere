import { createSSRApp } from 'vue';
import { renderToString } from 'vue/server-renderer';
import { beforeEach, describe, expect, it } from 'vitest';
import { setLocale } from '@/i18n';
import en from '@/i18n/en';
import pt from '@/i18n/pt';
import looks from './achievement-looks.json';
import AchievementIcon from './AchievementIcon.vue';
import AchievementsTab from './AchievementsTab.vue';
import { lookOf } from './achievementLooks';
import { listAchievements } from './achievements';

const render = async (component, props) => (await renderToString(createSSRApp(component, props))).replace(/<!--.*?-->/g, '');
const item = (id, extra = {}) => ({
  id, metric: 'mined', tier: id, target: 100 * id, progress: 0, xp: 100, difficulty: 'medium', state: 'locked',
  earnedAt: null, position: id, positions: 40, ...extra,
});
const official = (id, extra = {}, steam = {}) => item(id, {
  metric: 'steam', target: 1, position: 1, positions: 1,
  steam: { name: { pt: `Nome ${id}`, en: `Name ${id}` }, description: null, iconUrl: null, percent: 30, isHidden: false, ...steam },
  ...extra,
});

const general = ['games', 'totalHours', 'completeGames', 'dedicatedGames', 'unknown'];
const measures = [...new Set([...Object.keys(looks.metrics), ...Object.keys(pt.metrics)])].filter((key) => !general.includes(key));
const automatic = [...Object.keys(en.counters).map((id) => `auto:${id}`), 'auto:kills:boss', 'auto:kills:rare', 'auto:brandNew'];

describe('what an achievement shows', () => {
  beforeEach(() => setLocale('en'));

  it.each(['pt', 'en'])('gives every measure, and an invented one, a symbol and a title in %s without a raw key', (locale) => {
    setLocale(locale);
    for (const metric of [...measures, ...automatic, 'brandNewMeasure']) {
      for (const target of [1, 2500]) {
        const look = lookOf(item(1, { metric, target }));
        expect(look.path, metric).toBeTruthy();
        expect(look.title, metric).toBeTruthy();
        expect(look.description, metric).toBeTruthy();
        for (const text of [look.title, look.description]) {
          expect(text, metric).not.toMatch(/auto:|rl:|\{|metrics\.|counters\.|achievementList|brandNew/);
        }
      }
    }
  });

  it('uses the sentence for one, and formats the number in the language', () => {
    expect(lookOf(item(1, { metric: 'mined', target: 1 })).description).toBe('Mine 1 block');
    expect(lookOf(item(1, { metric: 'mined', target: 25000 })).description).toBe('Mine 25,000 blocks');
    setLocale('pt');
    expect(lookOf(item(1, { metric: 'mined', target: 1 })).description).toBe('Parte 1 bloco');
    // Four digits are grouped too, as in the app.
    expect(lookOf(item(1, { metric: 'mined', target: 1000 })).description).toMatch(/^Parte 1\s000 blocos$/);
  });

  it('names an automatic measure by the name the site has, with the symbol of its family', () => {
    const look = lookOf(item(1, { metric: 'auto:kills:boss', target: 5, positions: 1 }));
    expect(look).toMatchObject({ title: 'Kills (bosses)', description: 'Reach 5 in “Kills (bosses)”', symbol: 'sword' });
    setLocale('pt');
    expect(lookOf(item(1, { metric: 'auto:fished', target: 5, positions: 1 }))).toMatchObject({ symbol: 'fish', description: 'Chega a 5 em «Peixes pescados»' });
    // A kind that has no symbol of its own leaves that of the concept.
    expect(lookOf(item(1, { metric: 'auto:kills:rare' })).symbol).toBe('sword');
  });

  it('calls an unknown measure a feat, with a star', () => {
    expect(lookOf(item(1, { metric: 'brandNew', positions: 1 }))).toMatchObject({ title: 'Feat', symbol: 'star' });
    setLocale('pt');
    expect(lookOf(item(1, { metric: 'brandNew', positions: 1 })).title).toBe('Proeza');
  });

  it('has a numeral only with more than one position', () => {
    expect(lookOf(item(1, { positions: 1 })).title).toBe('Miner');
    expect(lookOf(item(4)).title).toBe('Miner IV');
    expect(lookOf(item(19)).title).toBe('Miner XIX');
    expect(lookOf(item(4, { position: undefined, positions: undefined })).title).toBe('Miner');
  });

  it('takes the texts of Steam, and a lock for a hidden one', () => {
    expect(lookOf(official(2))).toMatchObject({ title: 'Name 2', description: '', symbol: 'trophy' });
    expect(lookOf(official(2, {}, { name: null, isHidden: true }))).toMatchObject({ title: 'Hidden achievement', symbol: 'lock' });
  });

  it('has the colour of the difficulty', () => {
    expect(lookOf(item(1, { difficulty: 'godGamer' })).color).toBe('var(--ach-tile-godGamer)');
  });
});

describe('the icon', () => {
  const path = looks.glyphs.trophy;

  it('shows the symbol without an image address', async () => {
    const html = await render(AchievementIcon, { achievement: official(1) });
    expect(html).toContain(path);
    expect(html).not.toContain('<img');
  });

  it('shows the symbol while the image loads, and does not show the image yet', async () => {
    const html = await render(AchievementIcon, { achievement: official(1, {}, { iconUrl: 'https://example.com/a.jpg' }) });
    expect(html).toContain(path);
    expect(html).toMatch(/<img[^>]*class="[^"]*waiting/);
  });
});

describe('the list', () => {
  beforeEach(() => setLocale('en'));
  const done = (id, earnedAt) => item(id, { state: 'done', progress: 100 * id, earnedAt });

  it('puts the earned by date, the missing by how close they are, and the hidden apart', () => {
    const list = listAchievements([
      item(1), item(2, { state: 'inProgress', progress: 150 }), done(3, '2026-01-01T00:00:00Z'),
      item(4, { state: 'inProgress', progress: 100 }), done(5, '2026-02-01T00:00:00Z'),
      official(6, {}, { percent: 80 }), official(7, {}, { percent: 10 }), official(8, {}, { name: null, isHidden: true }),
    ]);

    expect(list.done.map(({ id }) => id)).toEqual([5, 3]);
    expect(list.todo.map(({ id }) => id)).toEqual([2, 4, 6, 7, 1]);
    expect(list.hidden.map(({ id }) => id)).toEqual([8]);
  });

  it('puts the hardest first among those earned at the same time, as the app does', () => {
    const at = '2026-02-01T00:00:00Z';
    const list = listAchievements([
      { ...done(1, at), difficulty: 'easy' }, { ...done(2, at), difficulty: 'godGamer' }, { ...done(3, at), difficulty: 'easy' },
      { ...done(4, at), difficulty: 'hard' }, { ...done(5, '2026-03-01T00:00:00Z'), difficulty: 'easy' },
    ]);
    expect(list.done.map(({ id }) => id)).toEqual([5, 2, 4, 3, 1]);
  });

  it('leaves an earned one without a date for the end', () => {
    const list = listAchievements([
      { ...done(1, null), difficulty: 'godGamer' }, done(2, '2026-01-01T00:00:00Z'), { ...done(3, null), difficulty: 'epic' }, done(4, '2026-02-01T00:00:00Z'),
    ]);
    expect(list.done.map(({ id }) => id)).toEqual([4, 2, 1, 3]);
  });

  it.each([[1, 8, '13%'], [199, 200, '99%'], [3, 3, '100%']])('says %i of %i as %s, whole only with all of them', async (won, all, expected) => {
    const items = Array.from({ length: all }, (_, index) => (index < won ? done(index + 1, '2026-01-01T00:00:00Z') : item(index + 1)));
    expect(await render(AchievementsTab, { items, reader: null })).toContain(`(${expected})`);
  });

  it('shows 12 of each group and offers the rest', async () => {
    const items = Array.from({ length: 30 }, (_, index) => item(index + 1));
    const html = await render(AchievementsTab, { items, reader: null });
    expect(html.match(/<li/g)).toHaveLength(12);
    expect(html).toContain('Show all 30');
    expect(await render(AchievementsTab, { items: items.slice(0, 12), reader: null })).not.toContain('Show all');
  });

  it('says how many are earned', async () => {
    const html = await render(AchievementsTab, { items: [done(1, '2026-12-31T12:00:00Z'), item(2)], reader: null });
    expect(html).toContain('1 of 2 (50%) achievements earned');
    expect(html).toContain('Unlocked 31 Dec 2026 at');
    expect(html).toContain('Not unlocked');
  });

  it('has an empty state', async () => {
    const html = await render(AchievementsTab, { items: [], reader: null });
    expect(html).toContain('No achievements in this game yet');
  });

  it('has an error state that can try again', async () => {
    const html = await render(AchievementsTab, { items: null, reader: null, error: new Error('x') });
    expect(html).toContain('role="alert"');
    expect(html).toContain('We could not read the achievements');
    expect(html).toContain('Try again');
  });

  it('keeps the last reading when a new one fails', async () => {
    const html = await render(AchievementsTab, { items: [item(1)], reader: null, error: { code: 'ERR_NETWORK' }, readAt: new Date(2026, 11, 31, 21, 52) });
    expect(html).toContain('Offline. These are the numbers from the last reading, 31 Dec 2026 at 21:52.');
    expect(html).toContain('<li');
  });

  it('shows the loading state', async () => {
    const html = await render(AchievementsTab, { items: null, reader: null });
    expect(html).toContain('aria-busy="true"');
    expect(html).toContain('Loading achievements');
  });
});
