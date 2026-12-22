import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, within } from 'storybook/test';
import MedalsPage from '@/features/medals/MedalsPage.vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import { answerWith, type Routes } from '../apiMock';

const genres = ['action', 'adventure', 'platformer', 'puzzle', 'rpg', 'simulation', 'survival'];
const medal = (id: string, group: string, value: number, goals: number[]) => ({ id, group, value, goals, tier: goals.filter((goal) => value >= goal).length });
// A few medals of each group are enough for the page.
const list = ([games, hours, achievements, hard, genre]: number[]) => [
  medal('games', 'library', games, [5, 15, 40, 100, 250, 500, 1000, 2000]), medal('hours', 'hours', hours, [50, 200, 1000, 2500, 10_000, 20_000, 50_000, 100_000]),
  medal('story', 'dedication', 0, [1, 5, 15, 40, 100, 250, 500, 1000]),
  medal('achievements', 'achievements', achievements, [10, 50, 150, 500, 2000, 5000, 10_000, 25_000]), medal('hard', 'achievements', hard, [3, 15, 50, 150, 500, 1500, 5000, 10_000]),
  ...genres.map((id, index) => medal(id, 'genres', Math.max(0, genre - index), [3, 8, 20, 50, 120, 250, 500, 1000])),
  medal('rpgHours', 'genres', genre * 10, [25, 100, 300, 1000, 3000, 7500, 15_000, 30_000]),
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

// The goals of a general achievement, with the tier of each one.
const goals = (...pairs: [number, number][]) => pairs.map(([target, tier]) => ({ target, tier, xp: 100 }));
const general = { data: [
  { id: 'games', value: 16, tier: 2, earnedXp: 200, totalXp: 19_150, goals: goals([5, 1], [10, 2], [25, 3], [50, 4], [100, 5], [200, 6], [300, 6], [500, 7], [750, 7], [1000, 8], [2000, 8], [5000, 9], [10_000, 9]) },
  { id: 'totalHours', value: 1200, tier: 4, earnedXp: 900, totalXp: 10_700, goals: goals([50, 1], [100, 1], [250, 2], [500, 3], [1000, 4], [2500, 5], [5000, 6], [10_000, 6], [20_000, 7], [50_000, 8], [100_000, 9]) },
] };

const page = (routes: Routes) => () => {
  answerWith({ 'get /library/achievements/general': general, ...routes });
  return { components: { MedalsPage }, template: '<MedalsPage />' };
};

export const Earned: StoryObj = {
  render: page({ 'get /library/medals': { data: list([16, 1200, 12, 2, 8]) } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('10 of 13 earned. They reflect everything you have done. They give no XP and can go down if you remove games or if the IGDB data changes.');
    await canvas.findAllByText('Silver. 16 games in the library');
    await canvas.findAllByText('Gold. 1,200 hours played');
    await canvas.findAllByRole('heading', { name: 'RPG hours' });
    await canvas.findAllByText('Next: gold, at 40');
    await canvas.findAllByText('Not earned. 2 achievements, hard or above');
    expect(canvas.getByRole('heading', { name: 'Survival' })).toBeInTheDocument();
    const achievements = within(canvas.getByRole('region', { name: 'General achievements' }));
    await achievements.findByRole('heading', { name: 'Games played' });
    achievements.getByText('Silver. 16 games played');
    achievements.getByText('Next: gold, at 25');
    achievements.getByText('900 / 10,700 XP');
  },
};

const everyGroup = [
  ...list([16, 1200, 12, 2, 8]),
  medal('years2010', 'eras', 4, [3, 8, 20, 50, 120, 250, 500, 1000]), medal('saves', 'saves', 1, [1, 3, 10, 25, 60, 120, 250, 500]),
  medal('shooter', 'styles', 9, [3, 8, 20, 50, 120, 250, 500, 1000]), medal('openWorld', 'settings', 3, [3, 8, 20, 50, 120, 250, 500, 1000]),
  medal('coop', 'modes', 2, [3, 8, 20, 50, 120, 250, 500, 1000]), medal('firstPerson', 'perspectives', 21, [3, 8, 20, 50, 120, 250, 500, 1000]),
  medal('seriesFan', 'series', 3, [2, 3, 5, 8, 12, 16, 20, 25]), medal('countries', 'studios', 2, [3, 7, 12, 18, 25, 30, 35, 40]),
  medal('rated90', 'acclaimed', 0, [1, 3, 10, 25, 50, 75, 100, 150]),
];

export const EveryGroup: StoryObj = {
  render: page({ 'get /library/medals': { data: everyGroup } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const names = ['Library', 'Hours', 'Dedication', 'Eras', 'Achievements', 'Saves', 'Genres', 'Styles', 'Settings', 'Company', 'Perspective', 'Series', 'Studios', 'Acclaimed'];
    for (const name of names) await canvas.findByRole('region', { name });
    within(canvas.getByRole('region', { name: 'Acclaimed' })).getByText('Only games with 10 or more IGDB votes count.');
  },
};

export const AlmostEarned: StoryObj = {
  render: page({ 'get /library/medals': { data: list([14, 190, 0, 0, 0]) } }),
  play: async ({ canvasElement }) => {
    const almost = within(await within(canvasElement).findByRole('region', { name: 'Almost earned' }));
    expect(almost.getAllByRole('heading', { level: 3 }).map((title) => title.textContent)).toEqual(['Hour counter', 'Shelf']);
    expect(almost.queryByText(/They do not prove/)).toBeNull();
  },
};

export const AlmostEarnedDedication: StoryObj = {
  render: page({ 'get /library/medals': { data: [medal('story', 'dedication', 4, [1, 5, 15, 40, 100, 250, 500, 1000])] } }),
  play: async ({ canvasElement }) => {
    const almost = within(await within(canvasElement).findByRole('region', { name: 'Almost earned' }));
    almost.getByText('Dedication: They compare your hours with the IGDB average. They do not prove that you finished the game.');
  },
};

export const Filtered: StoryObj = {
  render: page({ 'get /library/medals': { data: list([16, 1200, 12, 2, 8]) } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const missing = await canvas.findByRole('button', { name: 'Not earned 3' });
    await userEvent.click(missing);
    expect(missing).toHaveAttribute('aria-pressed', 'true');
    expect(canvas.queryByRole('region', { name: 'Library' })).toBeNull();
    const dedication = within(canvas.getByRole('region', { name: 'Dedication' }));
    dedication.getByRole('heading', { name: 'Story time' });
    dedication.getByText(/They do not prove that you finished the game/);
    await userEvent.click(canvas.getByRole('button', { name: 'Earned 10' }));
    expect(canvas.queryByRole('region', { name: 'Dedication' })).toBeNull();
  },
};

export const NoResult: StoryObj = {
  render: page({ 'get /library/medals': { data: list([0, 0, 0, 0, 0]) } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('button', { name: 'Earned 0' }));
    await canvas.findByText('No medals with this filter.');
  },
};

/* Only the keyboard, a group and a state together, and a group that the site does not know. */
export const FiltersByKeyboard: StoryObj = {
  render: page({ 'get /library/medals': { data: [...list([16, 1200, 12, 2, 8]), medal('brandNew', 'elsewhere', 0, [1, 2, 3, 4, 5])] } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const options = within(document.body);
    (await canvas.findByRole('combobox', { name: 'Group' })).focus();
    await userEvent.keyboard('{Enter}');
    await options.findByRole('option', { name: 'Other' });
    await userEvent.keyboard('{End}{Enter}');
    await canvas.findByRole('heading', { name: 'brandNew' });
    expect(canvas.queryByRole('region', { name: 'Library' })).toBeNull();
    const earned = canvas.getByRole('button', { name: 'Earned 0' });
    earned.focus();
    await userEvent.keyboard(' ');
    expect(earned).toHaveAttribute('aria-pressed', 'true');
    await canvas.findByText('No medals with this filter.');
    await userEvent.tab();
    expect(canvas.getByRole('button', { name: 'Not earned 1' })).toHaveFocus();
    await userEvent.keyboard('{Enter}');
    await canvas.findByRole('region', { name: 'Other' });
  },
};

/* Every account starts at level 1, which is not progress towards anything. */
export const Empty: StoryObj = {
  render: page({ 'get /library/medals': { data: [...list([0, 0, 0, 0, 0]), medal('level', 'achievements', 1, [5, 10, 25, 50, 100, 150, 200, 300])] } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText(/No medals yet/);
    expect(canvas.queryByRole('region', { name: 'Almost earned' })).toBeNull();
  },
};

export const Failure: StoryObj = {
  render: () => {
    let calls = 0;
    return page({ 'get /library/medals': () => (++calls === 1 ? { status: 500 } : { data: list([5, 0, 0, 0, 0]) }) })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('button', { name: 'Try again' }));
    await canvas.findAllByText('Bronze. 5 games in the library');
  },
};
