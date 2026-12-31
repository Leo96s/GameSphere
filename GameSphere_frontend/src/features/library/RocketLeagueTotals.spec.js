import { createSSRApp } from 'vue';
import { renderToString } from 'vue/server-renderer';
import { describe, expect, it } from 'vitest';
import { setLocale } from '@/i18n';
import RocketLeagueTotals from './RocketLeagueTotals.vue';
import { readTotals } from './rocketLeague';

const total = (written, matches) => ({ written, matches, total: (written ?? 0) + matches });
const names = ['wins', 'goals', 'mvps', 'saves', 'shots', 'assists', 'demos', 'overtimeWins', 'hatTricks', 'epicSaves'];
const rocketLeague = {
  totals: Object.fromEntries(names.map((name) => [name, total(name === 'wins' ? 640 : null, 2)])),
  matches: 2, since: '2026-12-31T10:00:00Z', lastMatch: null,
};

describe('the numbers of Rocket League', () => {
  it('shows what was typed and what came from matches, with a label for each field', async () => {
    setLocale('en');
    const text = await renderToString(createSSRApp(RocketLeagueTotals, { gameId: 7, rocketLeague }));

    expect(text).toContain('640 typed by you and 2 from matches');
    expect(text).toContain('From matches only');
    expect(text.match(/<input/g)).toHaveLength(6);
    expect(text.match(/<label/g)).toHaveLength(6);
  });

  it('says when the person left the last match before its end', async () => {
    setLocale('pt');
    const lastMatch = { endedAt: '2026-12-31T10:00:00Z', won: false, overtime: true, left: true, goals: 1, saves: 0, assists: 0 };
    const text = await renderToString(createSSRApp(RocketLeagueTotals, { gameId: 7, rocketLeague: { ...rocketLeague, lastMatch } }));

    expect(text).toContain('Derrota, saíste antes do fim: golos 1');
  });

  it('sends blanks as not typed and refuses what is not a whole number up to a million', () => {
    const values = { wins: ' 640 ', goals: '1000001', saves: '', assists: '1.5', shots: '0', mvps: '' };

    expect(readTotals(values).invalid).toEqual(['goals', 'assists']);
    expect(readTotals({ ...values, goals: '1000000', assists: '' }).body)
      .toEqual({ wins: 640, goals: 1000000, saves: null, assists: null, shots: 0, mvps: null });
  });
});
