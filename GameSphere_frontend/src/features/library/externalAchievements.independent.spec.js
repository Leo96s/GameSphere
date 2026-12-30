import { createSSRApp } from 'vue';
import { renderToString } from 'vue/server-renderer';
import { describe, expect, it } from 'vitest';
import { setLocale } from '@/i18n';
import AchievementsTab from './AchievementsTab.vue';

const item = (id, state, source, hidden = false) => ({
  id, metric: 'steam', tier: id, target: 1, progress: state === 'done' ? 1 : 0, xp: 100, difficulty: 'medium',
  state, earnedAt: state === 'done' ? '2026-01-01T00:00:00Z' : null, source,
  steam: hidden && state !== 'done'
    ? { name: null, description: null, iconUrl: null, percent: 30, isHidden: true }
    : { name: { pt: `Nome ${id}`, en: `Name ${id}` }, description: { pt: `Descrição ${id}`, en: `About ${id}` }, iconUrl: null, percent: 30, isHidden: hidden },
});
const render = async (props) => (await renderToString(createSSRApp(AchievementsTab, { reader: null, ...props }))).replace(/<!--.*?-->/g, '');

describe('PR 8A on the site, from the contract', () => {
  it.each([
    ['en', 'Detected by the app', 'About 1', 'This game is not in your Steam account. The app marks these achievements from the record the game keeps on your PC.'],
    ['pt', 'Detetada pela app', 'Descrição 1', 'Este jogo não está na tua conta Steam. A app marca estas conquistas com o registo que o jogo guarda no teu PC.'],
  ])('puts the %s texts below the description and at the top of the Steam section', async (locale, detected, description, notice) => {
    setLocale(locale);
    const text = await render({ items: [item(1, 'done', 'app'), item(2, 'locked', null, true)], outsideSteam: true });

    expect(text.indexOf(notice)).toBeGreaterThan(-1);
    expect(text.indexOf(notice)).toBeLessThan(text.indexOf(description));
    expect(text.indexOf(detected)).toBeGreaterThan(text.indexOf(description));
    expect(text).toContain('100');
    expect(text).not.toContain(`${locale === 'en' ? 'Name' : 'Nome'} 2`);
  });

  it('has no Steam section, and no notice, without official achievements', async () => {
    setLocale('en');
    const text = await render({ items: [], outsideSteam: true });

    expect(text).not.toContain('Steam account');
    expect(text).not.toContain('id="steam-achievements"');
  });
});
