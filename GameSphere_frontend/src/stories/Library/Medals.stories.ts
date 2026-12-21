import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, within } from 'storybook/test';
import MedalsPage from '@/features/medals/MedalsPage.vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import { answerWith, type Routes } from '../apiMock';

const genres = ['action', 'adventure', 'platformer', 'puzzle', 'rpg', 'simulation', 'survival'];
const medal = (id: string, value: number, goals: number[]) => ({ id, value, goals, tier: goals.filter((goal) => value >= goal).length });
const list = ([games, hours, achievements, hard, genre]: number[]) => [
  medal('games', games, [5, 15, 40]), medal('hours', hours, [50, 200, 1000]),
  medal('achievements', achievements, [10, 50, 150]), medal('hard', hard, [3, 15, 50]),
  ...genres.map((id, index) => medal(id, Math.max(0, genre - index), [3, 8, 20])),
];

const meta: Meta = {
  title: 'Library/Medals',
  parameters: { layout: 'fullscreen' },
  decorators: [vueRouter(['/', '/login', '/library/add'].map((path) => ({ path, component: { template: '<div />' } })))],
  beforeEach: () => {
    const { adapter } = api.defaults;
    setLocale('en');
    return () => { api.defaults.adapter = adapter; };
  },
};
export default meta;

const goal = (id: number, metric: string, target: number, value: number) => ({
  id, metric, tier: id, target, progress: Math.min(value, target), state: value >= target ? 'done' : 'inProgress', difficulty: 'easy', xp: 50, earnedAt: null,
});
const general = { data: [goal(1, 'games', 5, 16), goal(2, 'games', 25, 16), goal(3, 'totalHours', 50, 1200)] };

const page = (routes: Routes) => () => {
  answerWith({ 'get /library/achievements/general': general, ...routes });
  return { components: { MedalsPage }, template: '<MedalsPage />' };
};

export const Earned: StoryObj = {
  render: page({ 'get /library/medals': { data: list([16, 1200, 12, 2, 8]) } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('9 of 11 earned. They reflect everything you have done. They give no XP.');
    await canvas.findByText('Silver. 16 games in the library');
    await canvas.findByText('Gold. 1,200 hours played');
    await canvas.findByText('Next: gold, at 40');
    await canvas.findByText('Not earned. 2 hard or epic achievements');
    expect(canvas.getByRole('heading', { name: 'Survival' })).toBeInTheDocument();
    const achievements = within(canvas.getByRole('region', { name: 'General achievements' }));
    await achievements.findByRole('heading', { name: /Games played\s*1 \/ 2/ });
    achievements.getByText('16 / 25');
  },
};

export const Empty: StoryObj = {
  render: page({ 'get /library/medals': { data: list([0, 0, 0, 0, 0]) } }),
  play: async ({ canvasElement }) => { await within(canvasElement).findByText(/No medals yet/); },
};

export const Failure: StoryObj = {
  render: () => {
    let calls = 0;
    return page({ 'get /library/medals': () => (++calls === 1 ? { status: 500 } : { data: list([5, 0, 0, 0, 0]) }) })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('button', { name: 'Try again' }));
    await canvas.findByText('Bronze. 5 games in the library');
  },
};
