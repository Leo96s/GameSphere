import { beforeEach, describe, expect, it } from 'vitest';
import { setLocale } from '@/i18n';
import { bestMedals, closestMedals, groupMedals, medalName, medalValue, tierName } from './medals';

const medal = (id, group, value, goals = [5, 15, 40, 100, 250]) => ({ id, group, value, goals, tier: goals.filter((goal) => value >= goal).length });
const ids = (medals) => medals.map(({ id }) => id);

const GENRES = ['action', 'adventure', 'platformer', 'puzzle', 'rpg', 'simulation', 'survival'];
// The same list as Medal.cs.
const ALL = [
  'games', 'finished', 'years', 'hours', 'singleGame', 'games10h', 'games50h', 'games100h', 'endlessHours', 'story', 'complete',
  'before2000', 'years2000', 'years2010', 'years2020', 'achievements', 'hard', 'epic', 'fullCard', 'level', 'saves',
  ...GENRES.flatMap((genre) => [genre, `${genre}Hours`]),
];

describe('medals', () => {
  beforeEach(() => setLocale('en'));

  it.each(['pt', 'en'])('tem nome e valor próprios para as 35 medalhas em %s', (language) => {
    setLocale(language);
    const names = ALL.map(medalName);

    expect(new Set(names).size).toBe(35);
    for (const id of ALL) {
      expect(names).not.toContain(id);
      expect(medalValue({ id, value: 2 })).not.toContain('medals.');
    }
    for (let tier = 0; tier <= 5; tier += 1) expect(tierName(tier)).not.toContain('medals.');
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
      medal('saves', 'saves', 2), medal('epic', 'achievements', 1), medal('story', 'dedication', 0), medal('complete', 'eras', 250),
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
    ['pt', ['Por ganhar', 'Bronze', 'Prata', 'Ouro', 'Platina', 'Diamante']],
    ['en', ['Not earned', 'Bronze', 'Silver', 'Gold', 'Platinum', 'Diamond']],
  ])('dá nome aos cinco níveis em %s', (language, names) => {
    setLocale(language);

    expect([0, 1, 2, 3, 4, 5].map(tierName)).toEqual(names);
  });

  it('não sugere medalhas no topo ou a zero, e aceita menos de três', () => {
    expect(closestMedals([])).toEqual([]);
    expect(closestMedals([medal('games', 'library', 250), medal('hours', 'hours', 9000), medal('saves', 'saves', 0)])).toEqual([]);
    expect(ids(closestMedals([medal('games', 'library', 250), medal('finished', 'library', 1)]))).toEqual(['finished']);
  });

  it('não sugere o nível enquanto é 1, que é onde todas as contas começam', () => {
    const level = (value) => medal('level', 'achievements', value, [5, 10, 25, 50, 100]);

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
