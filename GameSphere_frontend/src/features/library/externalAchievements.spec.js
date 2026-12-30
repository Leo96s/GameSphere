import { createSSRApp } from 'vue';
import { renderToString } from 'vue/server-renderer';
import { beforeEach, describe, expect, it } from 'vitest';
import { setLocale } from '@/i18n';
import AchievementsTab from './AchievementsTab.vue';

const steam = (id, source) => ({
  id, metric: 'steam', tier: id, target: 1, progress: source ? 1 : 0, xp: 50, difficulty: 'easy',
  state: source ? 'done' : 'locked', earnedAt: source ? '2026-01-01T00:00:00Z' : null, source,
  steam: { name: { pt: 'n', en: 'n' }, description: { pt: 'd', en: 'd' }, iconUrl: null, percent: 60, isHidden: false },
});
const render = async (props) => (await renderToString(createSSRApp(AchievementsTab, { reader: null, ...props }))).replace(/<!--.*?-->/g, "");

describe('achievements of a game outside the Steam account', () => {
  beforeEach(() => setLocale('en'));

  it('says which ones the app detected and that the game is not in the account', async () => {
    const text = await render({ items: [steam(1, 'app'), steam(2, null)], outsideSteam: true });

    expect(text.match(/Detected by the app/g)).toHaveLength(1);
    expect(text).toContain('This game is not in your Steam account. The app marks these achievements from the record the game keeps on your PC.');
    setLocale('pt');
    expect(await render({ items: [steam(1, 'app')], outsideSteam: true })).toContain('Detetada pela app');
  });

  it('says nothing of it with an older server or an achievement of Steam', async () => {
    const text = await render({ items: [steam(1, 'steam'), steam(2, undefined)] });

    expect(text).not.toContain('Detected by the app');
    expect(text).not.toContain('not in your Steam account');
  });
});
