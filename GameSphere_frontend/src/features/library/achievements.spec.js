import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { beforeEach, describe, expect, it } from 'vitest';
import { setLocale, t, hasText } from '@/i18n';
import { closestToDone, groupByMetric, metricName, orderSteam, rarityText } from './achievements';

const item = (id, metric, target, progress, state = 'inProgress') => ({ id, metric, target, progress, state, tier: id });

describe('achievements', () => {
  beforeEach(() => setLocale('en'));

  it('junta por dado e ordena pelo nome que o utilizador vê', () => {
    const groups = groupByMetric([item(1, 'walked', 10, 5), item(2, 'mined', 100, 100, 'done'), item(3, 'mined', 200, 150)]);

    expect(groups.map(({ metric, completed, items }) => [metric, completed, items.length])).toEqual([['mined', 1, 2], ['walked', 0, 1]]);
  });

  it('mostra as três em curso mais perto do fim, uma por dado', () => {
    const list = [
      item(1, 'mined', 100, 90), item(2, 'mined', 200, 90), item(3, 'walked', 10, 5), item(4, 'jumps', 10, 8),
      item(5, 'deaths', 10, 1), item(6, 'mobs', 10, 10, 'done'), item(7, 'bred', 10, 0, 'locked'),
    ];

    expect(closestToDone(list).map(({ id }) => id)).toEqual([1, 4, 3]);
  });

  it('usa o nome do dado quando ainda não há texto', () => {
    expect(metricName('mined')).toBe('Blocks mined');
    expect(metricName('brandNew')).toBe('Other measure');
  });

  it('põe primeiro as ganhas, da mais recente para a mais antiga, e depois as que faltam, da mais comum para a mais rara', () => {
    const steam = (id, percent, earnedAt = null) => ({ id, state: earnedAt ? 'done' : 'locked', earnedAt, steam: { percent } });
    const list = [
      steam(1, 5), steam(2, 90, '2026-01-01T10:00:00Z'), steam(3, 60), steam(4, 1, '2026-12-01T10:00:00.5Z'),
      steam(5, 2, '2026-12-01T10:00:00Z'), steam(6, 0.05),
    ];

    expect(orderSteam(list).map(({ id }) => id)).toEqual([4, 5, 2, 3, 1, 6]);
    expect(list.map(({ id }) => id)).toEqual([1, 2, 3, 4, 5, 6]);
  });

  it('diz a raridade com uma casa decimal no máximo', () => {
    expect(rarityText(49.96)).toBe('50% of players');
    expect(rarityText(12.34)).toBe('12.3% of players');
    expect(rarityText(0.1)).toBe('0.1% of players');
    expect(rarityText(0.04)).toBe('less than 0.1% of players');
    expect(rarityText(0)).toBe('0% of players');
    setLocale('pt');
    expect(rarityText(12.34)).toBe('12,3% dos jogadores');
    expect(rarityText(0.04)).toBe('menos de 0,1% dos jogadores');
  });

  it.each([
    [0, '0% of players', '0% dos jogadores'],
    [0.04, 'less than 0.1% of players', 'menos de 0,1% dos jogadores'],
    [5, '5% of players', '5% dos jogadores'],
    [100, '100% of players', '100% dos jogadores'],
  ])('diz a raridade de %s% em inglês e em português', (percent, en, pt) => {
    expect(rarityText(percent)).toBe(en);
    setLocale('pt');
    expect(rarityText(percent)).toBe(pt);
  });

  it.each([
    ['pt', 'save do Red Dead Redemption 2', 'Percentagem do jogo'],
    ['en', 'Red Dead Redemption 2 save', 'Game completion (%)'],
  ])('diz em %s o que se lê do Red Dead Redemption 2', (locale, reader, metric) => {
    setLocale(locale);
    expect(t('readers.red-dead-redemption-2')).toBe(reader);
    expect(metricName('completion')).toBe(metric);
    expect(t('landing.factTexts.games')).toContain('Red Dead Redemption 2');
  });

  // The same list as SaveMetricKeys.cs.
  it.each(('fish species depth haul missions recipes recipeUpgrades photos mined debris crafted walked mobs jumps deaths playtime '
    + 'harpoon weaponHunts melee weapons collected blockKinds diamonds craftedKinds mobKinds dragons withers pickedUp toolsBroken '
    + 'swum sailed ridden glided climbed damage sleeps trades bred fished chests enchanted raids completion '
    + 'rdr2Kills rdr2Headshots rdr2Hits rdr2Disarms rdr2Hatshots rdr2Executions rdr2MeleeHits rdr2Counters rdr2Throws '
    + 'rdr2FurthestKill rdr2DeadEye rdr2Lassoed rdr2Hogtied rdr2Skinned '
    + 'rdr2Tracked rdr2Fish rdr2FishWeight rdr2Plants rdr2Crafted rdr2Provisions rdr2Medicine rdr2Ridden rdr2Walked '
    + 'rdr2Looted rdr2Ambushes rdr2UniqueEncounters rdr2Freefalls rdr2Shacks '
    + 'rl:wins rl:goals rl:mvps rl:saves rl:shots rl:assists rl:demos rl:overtimeWins rl:hatTricks rl:epicSaves rl:aerialGoals rl:overtimeGoals rl:bicycleHits rl:matchGoals rl:matchSaves rl:matchAssists rl:matchScore rl:matchDemos').split(' '))('tem texto para %s', (metric) => {
    expect(hasText(`metrics.${metric}`), t(`metrics.${metric}`)).toBe(true);
  });

  it.each([
    ['pt', 'Abates (chefes)', 'Missões concluídas', 'leitura automática'],
    ['en', 'Kills (bosses)', 'Missions completed', 'automatic reading'],
  ])('compõe em %s o nome das medidas da leitura automática', (locale, bosses, missions, reader) => {
    setLocale(locale);
    expect(metricName('auto:kills:boss')).toBe(bosses);
    expect(metricName('auto:missions')).toBe(missions);
    expect(metricName('auto:brandNew:boss')).toBe(t('metrics.unknown'));
    expect(metricName('auto:kills:brandNew')).toBe(t('metrics.unknown'));
    expect(t('readers.auto')).toBe(reader);
  });

  it('tem texto nas duas línguas para cada conceito e qualificador do servidor', () => {
    const source = readFileSync(resolve(process.cwd(),
      '../GameSphere_backend/Features/Saves/Readers/Automatic/CounterVocabulary.cs'), 'utf8');
    const concepts = [...source.matchAll(/^ +new\("(\w+)", CounterFrequency\./gm)].map((match) => match[1]);
    const kindList = source.slice(source.indexOf('Kinds ='), source.indexOf('ScarceKinds ='));
    const kinds = [...kindList.matchAll(/\("(\w+)", "/g)].map((match) => match[1]);

    expect(concepts.length).toBeGreaterThan(55);
    expect(kinds.length).toBeGreaterThan(20);
    for (const locale of ['pt', 'en']) {
      setLocale(locale);
      expect(concepts.filter((id) => !hasText(`counters.${id}`)), `counters ${locale}`).toEqual([]);
      expect(kinds.filter((id) => !hasText(`counterKinds.${id}`)), `counterKinds ${locale}`).toEqual([]);
    }
  });

  it.each(['pt', 'en'])('dá um nome em %s a cada um dos dez contadores do save de exemplo', (locale) => {
    setLocale(locale);
    const keys = ['mobs', 'auto:kills:boss', 'deaths', 'jumps', 'auto:items', 'auto:coins', 'auto:chests',
      'auto:missions', 'auto:walked', 'completion'];
    const names = keys.map(metricName);

    expect(names.filter((name, index) => name === keys[index])).toEqual([]);
    expect(new Set(names).size).toBe(keys.length);
  });

  it.each(['pt', 'en'])('não repete em %s o nome entre conceitos nem entre qualificadores', (locale) => {
    setLocale(locale);
    const source = readFileSync(resolve(process.cwd(),
      '../GameSphere_backend/Features/Saves/Readers/Automatic/CounterVocabulary.cs'), 'utf8');
    const conceptList = source.slice(source.indexOf('Concept[] All ='), source.indexOf('Kinds ='));
    const concepts = [...conceptList.matchAll(/new\("(\w+)"/g)].map((match) => match[1]);
    const kinds = [...source.slice(source.indexOf('Kinds ='), source.indexOf('ScarceKinds ='))
      .matchAll(/\("(\w+)", "/g)].map((match) => match[1]);
    const names = concepts.flatMap((concept) => ['', ...kinds].map((kind) => metricName(`auto:${concept}${kind && `:${kind}`}`)));

    expect(concepts.length).toBe(conceptList.split('new(').length - 1);
    expect(names.filter((name) => name.startsWith('auto:'))).toEqual([]);
    expect(new Set(names).size).toBe(names.length);
  });

  it.each([
    ['pt', 'Nível alcançado', 'Melhor vaga', 'Armas desbloqueadas'],
    ['en', 'Level reached', 'Best wave', 'Weapons unlocked'],
  ])('diz em %s o nível, uma marca e uma coleção', (locale, level, wave, weapons) => {
    setLocale(locale);
    expect(metricName('auto:level')).toBe(level);
    expect(metricName('auto:best:wave')).toBe(wave);
    expect(metricName('auto:set:weapons')).toBe(weapons);
    expect(metricName('auto:set:brandNew')).toBe(t('metrics.unknown'));
  });

  it.each([
    ['pt', 'Níveis desbloqueados ou concluídos'],
    ['en', 'Levels unlocked or completed'],
  ])('diz em %s que os níveis de uma lista podem estar só concluídos', (locale, name) => {
    setLocale(locale);
    expect(metricName('auto:set:levels')).toBe(name);
  });

  it.each([
    ['pt', 'Pessoas encontradas', 'Documentos vistos, lidos ou encontrados'],
    ['en', 'People met', 'Documents seen, read or found'],
  ])('diz em %s as pessoas e os documentos', (locale, people, documents) => {
    setLocale(locale);
    expect(metricName('auto:set:people')).toBe(people);
    expect(metricName('auto:set:documents')).toBe(documents);
  });

  it.each(['pt', 'en'])('tem em %s um nome diferente para o nível, cada marca e cada coleção do servidor', (locale) => {
    setLocale(locale);
    const source = readFileSync(resolve(process.cwd(),
      '../GameSphere_backend/Features/Saves/Readers/Automatic/RecordVocabulary.cs'), 'utf8');
    const ids = (from, to) => [...source.slice(source.indexOf(from), source.indexOf(to)).matchAll(/\("(\w+)", "/g)]
      .map((match) => match[1]);
    const marks = ids('Marks =', 'Collections =');
    const collections = ids('Collections =', 'MarkActions =');
    const keys = ['auto:level', ...marks.map((id) => `auto:best:${id}`), ...collections.map((id) => `auto:set:${id}`)];
    const names = keys.map(metricName);

    expect([marks.length, collections.length]).toEqual([7, 18]);
    expect(names.filter((name) => name.startsWith('auto:'))).toEqual([]);
    expect(new Set(names).size).toBe(names.length);
  });
});
