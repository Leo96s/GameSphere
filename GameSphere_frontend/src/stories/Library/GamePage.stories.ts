import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import GamePage from '@/features/library/GamePage.vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import { answerWith, requests, type Routes } from '../apiMock';

const game = {
  id: 5, title: 'Minecraft', description: 'Blocks.', genres: ['survival'], releaseDate: '2011-11-18', cardColor: 'green', status: 'playing',
  catalogId: 121, coverUrl: null, progress: { completed: 1, total: 4, lastSaveAt: '2026-12-01T10:00:00Z' },
  playTime: { minutes: 7080, selectedSource: 'manual', sources: [
    { source: 'manual', minutes: 7080, recordedAt: '2026-12-01T10:00:00Z' }, { source: 'file', minutes: 6000, recordedAt: '2026-11-01T10:00:00Z' },
  ] },
};
const achievement = (id: number, metric: string, target: number, progress: number, state: string, difficulty: string, xp: number) =>
  ({ id, metric, tier: id, target, progress, state, difficulty, xp, earnedAt: state === 'done' ? '2026-12-01T10:00:00Z' : null });
const done = achievement(1, 'mined', 100, 100, 'done', 'easy', 50);
const achievements = { total: 4, completed: 1, items: [
  done, achievement(2, 'mined', 1000, 900, 'inProgress', 'medium', 100),
  achievement(3, 'walked', 60, 12, 'inProgress', 'medium', 100), achievement(4, 'dragons', 1, 0, 'locked', 'epic', 600),
] };
const save = (id: number, version: number, reader: string | null) =>
  ({ id, version, fileName: `stats-${version}.json`, sizeBytes: 51_200, uploadedAt: '2026-12-01T10:00:00Z', reader, metrics: {} });
const other = { ...game, id: 7, title: 'Celeste', cardColor: 'pink' };
const loaded: Routes = {
  'get /library': { data: { items: [game, other], total: 2 } },
  'get /library/5': { data: game },
  'get /library/5/achievements': { data: achievements },
  'get /library/5/saves': { data: [save(12, 2, 'minecraft'), save(11, 1, 'minecraft')] },
  'get /steam': { data: { isAvailable: true, isLinked: false, syncedAt: null } },
  'get /library/progress': { data: { xp: 150, level: 1, xpInLevel: 150, xpForNextLevel: 200, completed: 2 } },
};
const nothing: Routes = {
  ...loaded,
  'get /library/5/achievements': { data: { total: 0, completed: 0, items: [] } },
  'get /library/5/saves': { data: [] },
};

const meta: Meta = {
  title: 'Features/GamePage',
  parameters: { layout: 'fullscreen' },
  decorators: [vueRouter([
    { path: '/', name: 'home', component: { template: '<div />' } },
    { path: '/library', name: 'library', component: { template: '<div />' } },
    { path: '/login', name: 'login', component: { template: '<div />' } },
  ])],
  beforeEach: () => {
    const { adapter } = api.defaults;
    setLocale('en');
    return () => { api.defaults.adapter = adapter; };
  },
};
export default meta;

const page = (routes: Routes) => () => {
  answerWith(routes);
  return { components: { GamePage }, template: '<GamePage :id="5" />' };
};
export const SwitchGame: StoryObj = {
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const switcher = within(await within(canvasElement).findByRole('navigation', { name: 'Switch game' }));
    expect(switcher.getAllByRole('link')).toHaveLength(1);
    expect(switcher.getByRole('link', { name: 'Celeste' })).toHaveAttribute('href', expect.stringContaining('/library/7'));
  },
};

// Dialogs are drawn at the end of the document.
const dialog = async () => within(await within(document.body).findByRole('dialog'));

export const Achievements: StoryObj = {
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: 'Minecraft', level: 1 });
    await canvas.findByRole('heading', { name: 'Closest to done' });
    expect(canvas.getByRole('heading', { name: /Blocks mined/ })).toBeInTheDocument();

    await userEvent.click(canvas.getByRole('button', { name: 'Locked 1' }));
    expect(canvas.getByRole('heading', { name: /Ender dragons/i })).toBeInTheDocument();
    expect(canvas.queryByRole('heading', { name: /Blocks mined/ })).toBeNull();
  },
};

export const NoSaves: StoryObj = {
  render: page(nothing),
  play: async ({ canvasElement }) => { await within(canvasElement).findByRole('heading', { name: 'No saves of this game yet' }); },
};

export const MissingReader: StoryObj = {
  render: page({ ...nothing, 'get /library/5/saves': { data: [save(12, 1, null)] } }),
  play: async ({ canvasElement }) => { await within(canvasElement).findByRole('heading', { name: 'We cannot read this save yet' }); },
};

export const NotFound: StoryObj = {
  render: page({ ...loaded, 'get /library/5': { status: 404, data: { code: 'game_not_found' } } }),
  play: async ({ canvasElement }) => { await within(canvasElement).findByText(/This game is no longer in your library/); },
};

let achievementsDown = false;
export const ProgressFailsAlone: StoryObj = {
  render: () => {
    achievementsDown = true;
    return page({ ...loaded, 'get /library/5/achievements': () => (achievementsDown ? { status: 500 } : { data: achievements }) })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: 'Minecraft', level: 1 });
    await canvas.findByRole('alert');
    achievementsDown = false;
    await userEvent.click(canvas.getByRole('button', { name: 'Try again' }));
    await canvas.findByRole('heading', { name: 'Closest to done' });
  },
};

export const UploadShowsWhatWasEarned: StoryObj = {
  render: page({ ...loaded, 'post /library/5/saves': { status: 201, data: { ...save(13, 3, 'minecraft'), unlocked: [done] } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.upload(await canvas.findByLabelText('Upload save'), new File(['{}'], 'stats.json'));
    const result = await dialog();
    expect(result.getByRole('heading', { name: '1 new achievement' })).toBeInTheDocument();
    expect(result.getByText(/Blocks mined/)).toBeInTheDocument();
    await userEvent.click(result.getByRole('button', { name: 'Close' }));
  },
};

export const RefusedUpload: StoryObj = {
  render: page({ ...loaded, 'post /library/5/saves': { status: 409, data: { code: 'save_other_game' } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.upload(await canvas.findByLabelText('Upload save'), new File(['{}'], 'stats.json'));
    await canvas.findByText('This save is from another game.');
  },
};

export const DeleteVersionAsksFirst: StoryObj = {
  render: page({ ...loaded, 'delete /library/5/saves/11': { status: 204 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Saves' }));
    await userEvent.click(await canvas.findByRole('button', { name: 'Delete version 1' }));
    const isDeleted = () => requests.some(({ method }) => method === 'delete');
    await userEvent.click((await dialog()).getByRole('button', { name: 'Cancel' }));
    expect(isDeleted()).toBe(false);

    await waitFor(() => expect(document.querySelector('[role=dialog]')).toBeNull());
    await userEvent.click(canvas.getByRole('button', { name: 'Delete version 1' }));
    await userEvent.click((await dialog()).getByRole('button', { name: 'Delete version' }));
    await waitFor(() => expect(isDeleted()).toBe(true));
  },
};

export const Hours: StoryObj = {
  render: page({ ...loaded, 'put /library/5/hours': { data: { ...game, progress: null, playTime: { minutes: 7200, selectedSource: 'manual', sources: [] } } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
    expect(canvas.getByText('100 h')).toBeInTheDocument();
    const hours = canvas.getByRole('spinbutton', { name: 'Hours' });
    expect(hours).toHaveValue(118);
    await userEvent.clear(hours);
    await userEvent.type(hours, '120');
    await userEvent.click(canvas.getByRole('button', { name: 'Save hours' }));
    await waitFor(() => expect(requests.some(({ method, body }) => method === 'put' && body.minutes === 7200)).toBe(true));
    await canvas.findByText('120 h');
    // The answer to a change has no progress, and the page keeps the one it had.
    expect(canvas.getByText('1 / 4')).toBeInTheDocument();
  },
};

const withSource = (selectedSource: string, minutes: number) => ({ ...game, progress: null, playTime: { ...game.playTime, minutes, selectedSource } });

export const ChooseWhichHoursCount: StoryObj = {
  render: page({ ...loaded, 'put /library/5/hours/source': ({ body }) => body.source === 'file' ? { data: withSource('file', 6000) } : { status: 500 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
    const typed = canvas.getByRole('radio', { name: /Typed by you/ });
    const file = canvas.getByRole('radio', { name: /Read from a file/ });
    expect(typed).toBeChecked();
    await userEvent.click(file);
    await waitFor(() => expect(file).toBeEnabled());
    expect(file).toBeChecked();

    // The server refuses the next change, so the choice goes back.
    await userEvent.click(typed);
    await canvas.findByRole('alert');
    await waitFor(() => expect(file).toBeChecked());
    await canvas.findByRole('link', { name: 'Go to linked accounts' });
  },
};

export const HoursEarnAchievements: StoryObj = {
  render: () => {
    let reads = 0;
    const hours = achievement(9, 'hours', 10, 0, 'locked', 'easy', 50);
    const length = { storyMinutes: 1350, normalMinutes: 1680, completeMinutes: 2880, isEndless: false, addOns: [{ name: 'In the Jungle', minutes: 60 }] };
    const answer = (item: any) => ({ data: { total: 1, completed: item.state === 'done' ? 1 : 0, items: [item] } });
    return page({
      ...loaded,
      'get /library/5': { data: { ...game, length } },
      'get /library/5/saves': { data: [] },
      'get /library/5/achievements': () => answer(++reads === 1 ? hours : { ...hours, progress: 10, state: 'done' }),
      'put /library/5/hours': { data: { ...game, length, progress: null } },
    })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: /Hours played/ });
    // Without a save the page still says what one would bring.
    expect(canvas.getByText(/Upload the first save|first save/)).toBeInTheDocument();
    expect(canvas.getByText('0 / 1', { selector: 'dd' })).toBeInTheDocument();
    await userEvent.click(canvas.getByRole('tab', { name: 'Hours' }));
    await userEvent.click(await canvas.findByRole('button', { name: 'Save hours' }));
    await canvas.findByText('1 / 1', { selector: 'dd' });
    await userEvent.click(canvas.getByRole('tab', { name: 'Details' }));
    const length = within(await canvas.findByRole('region', { name: 'How long it takes' }));
    length.getByText('48 h');
    length.getByText('In the Jungle');
  },
};

export const ChooseSteamGame: StoryObj = {
  render: page({
    ...loaded,
    'get /steam': { data: { isAvailable: true, isLinked: true, syncedAt: null } },
    'get /steam/games': { data: [{ appId: 10, name: 'Counter-Strike', minutes: 600 }, { appId: 20, name: 'Minecraft Dungeons', minutes: 90 }] },
    'put /steam/games/20/library/5': { data: { ...game, progress: null, playTime: { minutes: 90, selectedSource: 'steam', sources: [{ source: 'steam', minutes: 90, recordedAt: '2026-12-01T10:00:00Z' }] } } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
    await userEvent.click(await canvas.findByRole('button', { name: 'Choose Steam game' }));
    await userEvent.type(await canvas.findByLabelText('Search your Steam games'), 'dungeons');
    expect(canvas.queryByText('Counter-Strike')).toBeNull();
    await userEvent.click(canvas.getByRole('button', { name: /Use\s*Minecraft Dungeons/ }));
    expect(await canvas.findByRole('radio', { name: /Steam/ })).toBeChecked();
  },
};

export const SteamHidesTheGames: StoryObj = {
  render: page({
    ...loaded,
    'get /steam': { data: { isAvailable: true, isLinked: true, syncedAt: null } },
    'get /steam/games': { status: 409, data: { code: 'steam_private' } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
    await userEvent.click(await canvas.findByRole('button', { name: 'Choose Steam game' }));
    await canvas.findByText(/set "Game details" to public/);
  },
};

export const EditDetailsAndRemove: StoryObj = {
  render: page({ ...loaded, 'put /library/5': (request) => ({ data: { ...game, ...request.body, progress: null } }), 'delete /library/5': { status: 204 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    const title = canvas.getByLabelText('Title');
    await userEvent.clear(title);
    await userEvent.click(canvas.getByRole('button', { name: 'Save details' }));
    await canvas.findByText('Enter the title of the game.');
    await userEvent.type(title, 'My world');
    await userEvent.click(canvas.getByRole('button', { name: 'Save details' }));
    await canvas.findByRole('heading', { name: 'My world', level: 1 });
    expect(requests.find(({ method }) => method === 'put')?.body).toMatchObject({ title: 'My world', catalogId: 121, status: 'playing' });

    await userEvent.click(canvas.getByRole('button', { name: 'Remove game' }));
    await userEvent.click((await dialog()).getByRole('button', { name: 'Remove game' }));
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ method: 'delete', url: '/library/5' }));
  },
};
