import { beforeEach, describe, expect, it } from 'vitest';
import en from './en';
import pt from './pt';
import { formatBytes, formatDate, formatHours, setLocale, t, tn } from './index';

const paths = (value, prefix = '') => Object.entries(value).flatMap(([key, child]) =>
  typeof child === 'object' ? paths(child, `${prefix}${key}.`) : [`${prefix}${key}`]);

describe('i18n', () => {
  beforeEach(() => setLocale('pt'));

  it('tem os mesmos textos nas duas línguas', () => {
    expect(paths(en).sort()).toEqual(paths(pt).sort());
  });

  it('usa os mesmos parâmetros nas duas línguas', () => {
    const read = (messages, path) => path.split('.').reduce((value, key) => value[key], messages);
    const params = (text) => [...text.matchAll(/\{(\w+)\}/g)].map((match) => match[1]).sort();
    for (const path of paths(pt)) {
      expect(params(read(en, path)), path).toEqual(params(read(pt, path)));
    }
  });

  it('muda de língua e preenche os parâmetros', () => {
    expect(t('library.title')).toBe('Biblioteca');
    expect(t('level.missing', { xp: 50, level: 3 })).toBe('Faltam 50 XP para o nível 3');
    setLocale('en');
    expect(t('library.title')).toBe('Library');
  });

  it('escolhe o singular e o plural', () => {
    expect(tn('library.games', 1)).toBe('1 jogo');
    expect(tn('library.games', 2)).toBe('2 jogos');
  });

  it('dá nome à fonte de horas da app do PC', () => {
    expect(t('game.sources.pc')).toBe('App do PC');
    setLocale('en');
    expect(t('game.sources.pc')).toBe('PC app');
  });

  it('dá nome à fonte de horas da Epic', () => {
    expect(t('game.sources.epic')).toBe('Epic');
    setLocale('en');
    expect(t('game.sources.epic')).toBe('Epic');
  });

  it('ignora uma língua que não existe', () => {
    setLocale('xx');
    expect(t('library.title')).toBe('Biblioteca');
  });

  it('formata tamanhos', () => {
    expect(formatBytes(200)).toBe('1 KB');
    expect(formatBytes(51200)).toBe('50 KB');
    expect(formatBytes(2.5 * 1024 * 1024)).toBe('2,5 MB');
    expect(formatBytes(1024 ** 3)).toBe('1 GB');
  });

  it('formata datas e horas', () => {
    expect(formatDate('2026-12-21')).toBe('21/12/2026');
    expect(formatHours(90)).toBe('1,5 h');
    expect(formatHours(null)).toBe('0 h');
    setLocale('en');
    expect(formatHours(90)).toBe('1.5 h');
  });
});
