import { beforeEach, describe, expect, it } from 'vitest';
import { setLocale, t } from '@/i18n';
import chip from './MedalChip.vue?raw';
import { bestMedals, closestMedals, groupMedals, medalName, medalValue, tierName } from './medals';

const medal = (id, group, value, goals = [5, 15, 40, 100, 250, 500, 1000, 2000]) => ({ id, group, value, goals, tier: goals.filter((goal) => value >= goal).length });
const ids = (medals) => medals.map(({ id }) => id);

const GENRES = ['action', 'adventure', 'platformer', 'puzzle', 'rpg', 'simulation', 'survival'];
// The same list as Medal.cs.
const ALL = [
  'games', 'finished', 'years', 'hours', 'singleGame', 'games10h', 'games50h', 'games100h', 'endlessHours', 'story', 'complete',
  'before2000', 'years2000', 'years2010', 'years2020', 'achievements', 'hard', 'epic', 'fullCard', 'level', 'saves',
  ...GENRES.flatMap((genre) => [genre, `${genre}Hours`]),
];
// The medals from the IGDB data, by group.
const CATALOGUE = {
  styles: ['shooter', 'strategy', 'indie', 'racing', 'sport', 'fighting', 'hackAndSlash', 'cards', 'narrative', 'arcade'],
  settings: ['openWorld', 'fantasy', 'scienceFiction', 'horror', 'sandbox', 'historical', 'stealth', 'warfare', 'drama', 'comedy', 'mystery', 'business'],
  modes: ['solo', 'multiplayer', 'coop', 'splitScreen', 'mmo', 'battleRoyale'],
  perspectives: ['firstPerson', 'thirdPerson', 'topDown', 'sideView', 'virtualReality'],
  series: ['seriesFan', 'seriesCollector'],
  studios: ['studios', 'favouriteStudio', 'countries'],
  acclaimed: ['rated80', 'rated90'],
};
ALL.push(...Object.values(CATALOGUE).flat());
/** The drawings of the chip, read from its source. */
const motifs = new Map([...chip.match(/const MOTIFS[^\n]*\{\n([\s\S]*?)\n\}/)[1].matchAll(/^\s*(\w+): "([^"]+)",$/gm)].map(([, id, path]) => [id, path]));

describe('medals', () => {
  beforeEach(() => setLocale('en'));

  it.each(['pt', 'en'])('tem nome e valor próprios para as 75 medalhas em %s', (language) => {
    setLocale(language);
    const names = ALL.map(medalName);

    expect(new Set(names).size).toBe(75);
    for (const id of ALL) {
      expect(names).not.toContain(id);
      expect(medalValue({ id, value: 2 })).not.toContain('medals.');
      expect(medalValue({ id, value: 2 }), id).not.toBe('2');
    }
    for (let tier = 0; tier <= 9; tier += 1) expect(tierName(tier)).not.toContain('medals.');
  });

  it.each(['pt', 'en'])('tem singular para as 40 medalhas do IGDB em %s', (language) => {
    setLocale(language);
    const added = Object.values(CATALOGUE).flat();

    expect(added).toHaveLength(40);
    for (const id of added) {
      expect(medalValue({ id, value: 1 }), id).toMatch(/^1 \S/);
    }
  });

  it('tem um desenho diferente para cada medalha', () => {
    const drawn = ALL.filter((id) => !id.endsWith('Hours') || id === 'endlessHours');

    for (const id of drawn) expect(motifs.has(id), id).toBe(true);
    for (const id of drawn) expect(drawn.filter((other) => motifs.get(other) === motifs.get(id)), id).toEqual([id]);
  });

  it.each(['pt', 'en'])('tem nome para os 14 grupos em %s', (language) => {
    setLocale(language);
    const groups = ['library', 'hours', 'dedication', 'eras', 'achievements', 'saves', 'genres', ...Object.keys(CATALOGUE)];

    expect(groupMedals([...groups].reverse().map((group) => medal(group, group, 0))).map(({ id }) => id)).toEqual(groups);
    for (const group of groups) expect(t(`medals.families.${group}`)).not.toContain('medals.');
  });

  it('mostra uma medalha e um grupo que ainda não conhece', () => {
    const unknown = medal('brandNew', 'elsewhere', 7);

    expect(medalName('brandNew')).toBe('brandNew');
    expect(medalValue(unknown)).toBe('7');
    expect(groupMedals([unknown, medal('games', 'library', 1)]).map(({ id, medals }) => [id, ids(medals)]))
      .toEqual([['library', ['games']], ['other', ['brandNew']]]);
  });

  it('ordena os grupos como no plano', () => {
    const groups = ['genres', 'saves', 'achievements', 'eras', 'dedication', 'hours', 'library'];

    expect(groupMedals(groups.map((group) => medal(group, group, 0))).map(({ id }) => id)).toEqual([...groups].reverse());
  });

  it('mostra as três mais perto do nível seguinte, uma por grupo', () => {
    const list = [
      medal('games', 'library', 4), medal('finished', 'library', 3), medal('hours', 'hours', 14),
      medal('saves', 'saves', 2), medal('epic', 'achievements', 1), medal('story', 'dedication', 0), medal('complete', 'eras', 2000),
    ];

    expect(ids(closestMedals(list))).toEqual(['hours', 'games', 'saves']);
  });

  it('escolhe as melhores, no máximo uma por grupo', () => {
    const list = [
      medal('games', 'library', 250), medal('finished', 'library', 100), medal('hours', 'hours', 40),
      medal('saves', 'saves', 5), medal('epic', 'achievements', 0),
    ];

    expect(ids(bestMedals(list))).toEqual(['games', 'hours', 'saves']);
  });

  it.each([
    ['pt', ['Por ganhar', 'Bronze', 'Prata', 'Ouro', 'Platina', 'Diamante', 'Épico', 'Lendário', 'Único', 'God Gamer']],
    ['en', ['Not earned', 'Bronze', 'Silver', 'Gold', 'Platinum', 'Diamond', 'Epic', 'Legendary', 'Unique', 'God Gamer']],
  ])('dá nome aos nove níveis em %s', (language, names) => {
    setLocale(language);

    expect([0, 1, 2, 3, 4, 5, 6, 7, 8, 9].map(tierName)).toEqual(names);
  });

  it('não sugere medalhas no topo ou a zero, e aceita menos de três', () => {
    expect(closestMedals([])).toEqual([]);
    expect(closestMedals([medal('games', 'library', 2000), medal('hours', 'hours', 9000), medal('saves', 'saves', 0)])).toEqual([]);
    expect(ids(closestMedals([medal('games', 'library', 2000), medal('finished', 'library', 1)]))).toEqual(['finished']);
  });

  it('não sugere o nível enquanto é 1, que é onde todas as contas começam', () => {
    const level = (value) => medal('level', 'achievements', value, [5, 10, 25, 50, 100, 150, 200, 300]);

    expect(closestMedals([level(1)])).toEqual([]);
    expect(ids(closestMedals([level(2)]))).toEqual(['level']);
    expect(ids(closestMedals([medal('games', 'library', 1)]))).toEqual(['games']);
  });

  it('mostra no perfil no máximo quatro, só ganhas, pelo nível mais alto', () => {
    const list = [
      medal('games', 'library', 5), medal('hours', 'hours', 15), medal('saves', 'saves', 40),
      medal('story', 'dedication', 100), medal('before2000', 'eras', 250), medal('epic', 'achievements', 4),
    ];

    expect(ids(bestMedals(list))).toEqual(['before2000', 'story', 'saves', 'hours']);
    expect(bestMedals([medal('games', 'library', 4)])).toEqual([]);
  });
});
