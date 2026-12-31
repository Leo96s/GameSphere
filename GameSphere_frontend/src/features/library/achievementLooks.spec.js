import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import en from '@/i18n/en';
import pt from '@/i18n/pt';

const read = (path) => readFileSync(fileURLToPath(new URL(path, import.meta.url)));
const site = './achievement-looks.json';
const desktop = '../../../../GameSphere_desktop/Assets/achievement-looks.json';
const looks = () => JSON.parse(read(site));

// Of the library as a whole, so never the achievements of one game.
const general = ['games', 'totalHours', 'completeGames', 'dedicatedGames', 'unknown'];
const measures = Object.keys(pt.metrics).filter((key) => !general.includes(key));

describe('achievement looks', () => {
  it('has the same file, with its licence, on the site and in the app', () => {
    expect(read(desktop).equals(read(site))).toBe(true);
    const licence = './achievement-looks.LICENSE.txt';
    expect(read('../../../../GameSphere_desktop/Assets/achievement-looks.LICENSE.txt').equals(read(licence))).toBe(true);
    expect(read(licence).toString()).toContain('Phosphor Icons');
  });

  it('gives every measure a symbol, a title and a sentence in both languages', () => {
    const { glyphs, metrics } = looks();
    for (const measure of measures) {
      const look = metrics[measure];
      expect(look, measure).toBeDefined();
      expect(glyphs[look.symbol], measure).toBeTruthy();
    }
    for (const [measure, look] of Object.entries(metrics)) {
      expect(glyphs[look.symbol], measure).toBeTruthy();
      for (const language of ['pt', 'en']) {
        const [title, one, many, ...rest] = look[language];
        expect(rest, measure).toEqual([]);
        for (const text of [title, one, many]) expect(text?.trim(), `${measure} ${language}`).toBeTruthy();
        expect(one, `${measure} ${language}`).not.toContain('{n}');
        expect(many, `${measure} ${language}`).toContain('{n}');
      }
    }
  });

  it('does not repeat a title', () => {
    for (const language of ['pt', 'en']) {
      const titles = Object.values(looks().metrics).map((look) => look[language][0]);
      expect(titles.filter((title, index) => titles.indexOf(title) !== index), language).toEqual([]);
    }
  });

  it('gives every part of an automatic measure a family with a symbol', () => {
    const { glyphs, families, parts } = looks();
    for (const part of [...Object.keys(pt.counters), ...Object.keys(pt.counterKinds), ...Object.keys(en.counters), ...Object.keys(en.counterKinds)]) {
      expect(glyphs[families[parts[part]]], part).toBeTruthy();
    }
    expect(glyphs[families.generic]).toBe(glyphs.star);
  });

  it('keeps only the glyphs that are used, besides the lock and the star', () => {
    const { glyphs, families, metrics } = looks();
    const used = new Set(['lock', 'star', ...Object.values(families), ...Object.values(metrics).map((look) => look.symbol)]);
    expect(Object.keys(glyphs).sort()).toEqual([...used].sort());
  });
});
