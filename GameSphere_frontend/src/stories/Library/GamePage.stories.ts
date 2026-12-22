import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import { reactive } from 'vue';
import Toaster from '@/components/ui/sonner/Sonner.vue';
import GamePage from '@/features/library/GamePage.vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import { answerWith, requests, type Answer, type Routes } from '../apiMock';
import { fakeTimers } from '../fakeTimers';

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
    expect(canvas.getByRole('heading', { name: /Blocks mined/, level: 2 })).toBeInTheDocument();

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

// Images inside the story, so nothing goes to the network.
const icon = 'data:image/svg+xml,<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"/>';
const brokenIcon = 'data:image/png;base64,AAAA';
const steam = (id: number, name: string | null, percent: number, state: string, extra: Record<string, unknown> = {}) => ({
  ...achievement(id, 'steam', 1, state === 'done' ? 1 : 0, state, 'hard', 250), earnedAt: state === 'done' ? '2026-12-01T10:00:00Z' : null,
  steam: {
    name: name && { pt: `${name} pt`, en: name }, description: name && { pt: `Sobre ${name}`, en: `About ${name}` },
    iconUrl: name && icon, percent, isHidden: false, ...extra,
  },
});
const steamItems = [
  done,
  steam(20, 'Rare find', 0.04, 'locked'),
  steam(21, 'First steps', 82.55, 'done', { iconUrl: brokenIcon }),
  steam(22, null, 12, 'locked', { isHidden: true }),
  steam(23, 'A very long name without any space' + 'x'.repeat(80), 30, 'locked'),
];
const withSteam: Routes = {
  ...loaded,
  'get /library/5/achievements': { data: { total: 5, completed: 2, items: steamItems } },
  'get /library/5/saves': { data: [] },
};
const steamSection = async (canvasElement: HTMLElement) =>
  within(await within(canvasElement).findByRole('region', { name: 'Steam achievements' }));

export const SteamAchievements: StoryObj = {
  render: page(withSteam),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const section = await steamSection(canvasElement);
    section.getByText('1 / 4');
    const rows = section.getAllByRole('listitem');
    expect(rows).toHaveLength(4);
    // Earned first, then the missing ones from the most common to the rarest.
    expect(rows[0]).toHaveTextContent(/First steps.*About First steps.*Hard\s*250 XP.*82\.6% of players.*Completed on 01\/12\/2026/);
    expect(rows[1]).toHaveTextContent('A very long name');
    expect(rows[2]).toHaveTextContent(/Hidden achievement.*It is revealed when you earn it\./);
    expect(rows[3]).toHaveTextContent('less than 0.1% of players');
    expect(within(rows[3]).queryByRole('progressbar')).toBeNull();
    expect(canvas.queryByRole('heading', { name: /^steam/ })).toBeNull();
    canvas.getByRole('heading', { name: /Blocks mined/ });
    canvas.getByText(/first save of this game to also get the achievements/);
    expect(document.documentElement.scrollWidth).toBeLessThanOrEqual(window.innerWidth);

    // The image that fails gives its place to a placeholder.
    await waitFor(() => expect(rows[0]!.querySelector('img')).toBeNull());
    const image = rows[3]!.querySelector('img')!;
    expect(image).toHaveAttribute('alt', '');
    expect(image).toHaveAttribute('referrerpolicy', 'no-referrer');
    expect(image).toHaveAttribute('loading', 'lazy');
    expect(rows[2]!.querySelector('img')).toBeNull();

    await userEvent.click(canvas.getByRole('button', { name: 'Completed 2' }));
    expect(section.getAllByRole('listitem')).toHaveLength(1);
    canvas.getByRole('heading', { name: /Blocks mined/ });
    await userEvent.click(canvas.getByRole('button', { name: 'In progress 0' }));
    expect(canvas.queryByRole('region', { name: 'Steam achievements' })).toBeNull();
    canvas.getByText('No achievements in this state.');
    await userEvent.click(canvas.getByRole('button', { name: 'Locked 3' }));
    expect((await steamSection(canvasElement)).getAllByRole('listitem')).toHaveLength(3);
    expect(canvas.queryByText('No achievements in this state.')).toBeNull();
  },
};

export const ManySteamAchievements: StoryObj = {
  render: page({
    ...withSteam,
    'get /library/5/achievements': { data: { total: 30, completed: 0, items: Array.from({ length: 30 }, (_, index) => steam(100 + index, `Step ${index + 1}`, 50, 'locked')) } },
    'get /library/5/saves': { data: [save(12, 1, null)] },
  }),
  play: async ({ canvasElement }) => {
    const section = await steamSection(canvasElement);
    expect(section.getAllByRole('listitem')).toHaveLength(24);
    within(canvasElement).getByText(/more achievements show up/);
    await userEvent.click(section.getByRole('button', { name: 'Show all' }));
    expect(section.getAllByRole('listitem')).toHaveLength(30);
    const firstNew = section.getAllByRole('listitem')[24]!;
    await waitFor(() => expect(firstNew).toHaveFocus());
    expect(firstNew).toHaveAttribute('tabindex', '-1');
    expect(section.queryByRole('button', { name: 'Show all' })).toBeNull();
  },
};

const linkedToSteam = {
  ...game,
  playTime: { minutes: 600, selectedSource: 'steam', sources: [{ source: 'steam', minutes: 600, recordedAt: '2026-12-01T10:00:00Z' }] },
};

const onlySteam = (items: unknown[], completed = 0): Routes => ({
  ...loaded,
  'get /library/5/achievements': { data: { total: items.length, completed, items } },
  'get /library/5/saves': { data: [] },
});

export const SteamOnlyGameAndLanguage: StoryObj = {
  render: page(onlySteam([
    // The server sends the name of a hidden one only when another copy of the game earned it.
    steam(1, 'Secret ending', 5, 'locked', { isHidden: true }),
    steam(2, 'Old one', 100, 'done', { isHidden: true }),
    { ...steam(3, 'No date', 0, 'done', { description: null }), earnedAt: null },
    steam(4, null, 3, 'locked', { isHidden: true }),
  ], 2)),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    let section = await steamSection(canvasElement);
    canvas.getByText(/first save|save of this game/i);
    expect(canvas.queryByRole('heading', { name: /Blocks mined/ })).toBeNull();
    expect(canvas.queryByRole('heading', { name: 'Closest to done' })).toBeNull();
    let rows = section.getAllByRole('listitem');
    expect(rows[0]).toHaveTextContent('Old one');
    expect(rows[0]).toHaveTextContent('100% of players');
    expect(rows[1]).toHaveTextContent(/No date.*0% of players.*Completed$/);
    expect(rows[1]).not.toHaveTextContent('About');
    expect(rows[2]).toHaveTextContent(/Secret ending.*About Secret ending.*5% of players/);
    expect(rows[2]).not.toHaveTextContent('Hidden achievement');
    expect(rows[3]).toHaveTextContent(/Hidden achievement.*It is revealed when you earn it\..*3% of players/);

    setLocale('pt');
    await canvas.findByText('Old one pt');
    section = within(canvas.getByRole('region', { name: 'Conquistas da Steam' }));
    rows = section.getAllByRole('listitem');
    expect(rows[0]).toHaveTextContent(/Old one pt.*Sobre Old one.*100% dos jogadores/);
    expect(rows[2]).toHaveTextContent('Secret ending pt');
    expect(rows[3]).toHaveTextContent('Conquista escondida');

    setLocale('en');
    await canvas.findByText('Old one');
    await userEvent.click(canvas.getByRole('button', { name: 'In progress 0' }));
    expect(canvas.queryByRole('region', { name: 'Steam achievements' })).toBeNull();
    canvas.getByText('No achievements in this state.');
  },
};

const manySteam = (count: number) => Array.from({ length: count }, (_, index) => steam(200 + index, `Step ${index + 1}`, 50, 'locked'));

export const ExactlyTwentyFourSteamAchievements: StoryObj = {
  render: page(onlySteam(manySteam(24))),
  play: async ({ canvasElement }) => {
    const section = await steamSection(canvasElement);
    expect(section.getAllByRole('listitem')).toHaveLength(24);
    expect(section.queryByRole('button', { name: 'Show all' })).toBeNull();
  },
};

export const TwentyFiveSteamAchievements: StoryObj = {
  render: page(onlySteam(manySteam(25))),
  play: async ({ canvasElement }) => {
    const section = await steamSection(canvasElement);
    expect(section.getAllByRole('listitem')).toHaveLength(24);
    await userEvent.click(section.getByRole('button', { name: 'Show all' }));
    expect(section.getAllByRole('listitem')).toHaveLength(25);
  },
};

let timers: ReturnType<typeof fakeTimers>;
const shown = reactive({ isOpen: true, id: 5 });
let arrived: 'no' | 'set' | 'earned' = 'no';
/** A game without Steam hours, so choosing is the first link and nothing is asked. */
const firstLink = (routes: Routes = {}) => {
  Object.assign(shown, { isOpen: true, id: 5 });
  arrived = 'no';
  answerWith({
    ...loaded,
    'get /steam': { data: { isAvailable: true, isLinked: true, syncedAt: null, pendingGames: 0 } },
    'get /steam/games': { data: [{ appId: 20, name: 'Minecraft Dungeons', minutes: 90 }] },
    'put /steam/games/20/library/5': { data: { ...linkedToSteam, progress: null } },
    'get /library/5/achievements': () => ({ data: arrived === 'no' ? achievements : { total: 5, completed: 2, items: arrived === 'set' ? unread : steamItems } }),
    ...routes,
  });
  return { components: { GamePage }, setup: () => ({ shown }), template: '<GamePage v-if="shown.isOpen" :id="shown.id" />' };
};
const reads = () => requests.filter(({ url }) => url === '/library/5/achievements').length;
const chooseFirst = async (canvasElement: HTMLElement) => {
  const canvas = within(canvasElement);
  await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
  await userEvent.click(await canvas.findByRole('button', { name: 'Choose Steam game' }));
  const use = await canvas.findByRole('button', { name: /Use\s*Minecraft Dungeons/ });
  timers = fakeTimers();
  await userEvent.click(use);
  await canvas.findByText(/Steam achievements are read in the background/);
  expect(document.querySelector('[role=dialog]')).toBeNull();
  expect(requests.filter(({ method }) => method === 'put')).toHaveLength(1);
  expect(timers.delays()).toEqual([3000]);
  return canvas;
};
const restoreTimers = () => () => timers?.restore();

export const FirstLinkAsksNothingAndGivesUpAfterThreeTries: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink(),
  play: async ({ canvasElement }) => {
    const canvas = await chooseFirst(canvasElement);
    const before = reads();
    await timers.run();
    expect(timers.delays()).toEqual([5000]);
    await timers.run();
    expect(timers.delays()).toEqual([12_000]);
    await timers.run();
    expect(timers.delays()).toEqual([]);
    expect(reads()).toBe(before + 3);
    await waitFor(() => expect(canvas.queryByText(/are read in the background/)).toBeNull());
  },
};

/** The shared set is there before anything of this person is read. */
const unread = steamItems.map((item) => (item === done ? item : { ...item, state: 'locked', progress: 0, earnedAt: null }));
const goOnUntilEarned = async (canvas: ReturnType<typeof within>) => {
  await userEvent.click(canvas.getByRole('tab', { name: 'Achievements' }));
  await timers.run();
  const section = within(await canvas.findByRole('region', { name: 'Steam achievements' }));
  section.getByText('0 / 4');
  expect(timers.delays()).toEqual([5000]);
  canvas.getByText(/are read in the background/);
  arrived = 'earned';
  await timers.run();
  await section.findByText('1 / 4');
  expect(timers.delays()).toEqual([12_000]);
  await timers.run();
  expect(timers.delays()).toEqual([]);
  await waitFor(() => expect(canvas.queryByText(/are read in the background/)).toBeNull());
};

export const SteamRetriesGoOnWhenTheSetIsThere: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink(),
  play: async ({ canvasElement }) => {
    const canvas = await chooseFirst(canvasElement);
    arrived = 'set';
    await goOnUntilEarned(canvas);
  },
};

export const ChangingTheSteamGameAsksFirst: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink({ 'get /library/5': { data: linkedToSteam } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
    await userEvent.click(await canvas.findByRole('button', { name: 'Choose Steam game' }));
    const use = await canvas.findByRole('button', { name: /Use\s*Minecraft Dungeons/ });
    await userEvent.click(use);
    const ask = await dialog();
    ask.getByText(/achievements of the previous one are deleted, with their XP/);
    await userEvent.click(ask.getByRole('button', { name: 'Cancel' }));
    expect(requests.some(({ method }) => method === 'put')).toBe(false);

    await waitFor(() => expect(document.querySelector('[role=dialog]')).toBeNull());
    await userEvent.click(use);
    const change = (await dialog()).getByRole('button', { name: 'Change game' });
    timers = fakeTimers();
    await userEvent.click(change);
    await canvas.findByText(/Steam achievements are read in the background/);
    arrived = 'set';
    await goOnUntilEarned(canvas);
  },
};

let answerChoice: (answer: Answer) => void;
/** The answer to the choice waits until the story gives it. */
const slowChoice = () => ({
  'put /steam/games/20/library/5': () => new Promise<Answer>((resolve) => { answerChoice = resolve; }),
});

export const ConfirmingTheChangeKeepsTheFocus: StoryObj = {
  render: () => firstLink({ 'get /library/5': { data: linkedToSteam }, ...slowChoice() }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
    await userEvent.click(await canvas.findByRole('button', { name: 'Choose Steam game' }));
    const use = await canvas.findByRole('button', { name: /Use\s*Minecraft Dungeons/ });
    await userEvent.click(use);
    await userEvent.click((await dialog()).getByRole('button', { name: 'Change game' }));
    await waitFor(() => expect(document.querySelector('[role=dialog]')).toBeNull());
    await waitFor(() => expect(use).toHaveFocus());
    expect(use).toHaveAttribute('aria-disabled', 'true');
    // The button fades, so the look takes a moment.
    await waitFor(() => expect(getComputedStyle(use).opacity).toBe('0.5'));
    expect(getComputedStyle(use).pointerEvents).toBe('none');
    // Saving, so it does nothing.
    use.click();
    expect(document.querySelector('[role=dialog]')).toBeNull();
    expect(requests.filter(({ method }) => method === 'put')).toHaveLength(1);
    answerChoice({ data: { ...linkedToSteam, progress: null } });
    await waitFor(() => expect(use).toHaveAttribute('aria-disabled', 'false'));
  },
};

/** Chooses a game and goes to another tab before the answer. */
const chooseAndLeave = async (canvasElement: HTMLElement) => {
  const canvas = within(canvasElement);
  await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
  await userEvent.click(await canvas.findByRole('button', { name: 'Choose Steam game' }));
  await userEvent.click(await canvas.findByRole('button', { name: /Use\s*Minecraft Dungeons/ }));
  await userEvent.click(canvas.getByRole('tab', { name: 'Achievements' }));
  await waitFor(() => expect(canvas.queryByLabelText('Search your Steam games')).toBeNull());
  return canvas;
};

export const SteamChosenAfterLeavingTheTab: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink(slowChoice()),
  play: async ({ canvasElement }) => {
    timers = fakeTimers();
    const canvas = await chooseAndLeave(canvasElement);
    answerChoice({ data: { ...linkedToSteam, progress: null } });
    await canvas.findByText(/Steam achievements are read in the background/);
    expect(timers.delays()).toEqual([3000]);
    await canvas.findByText('10 h', { selector: 'dd' });
  },
};

export const SteamChoiceFailsAfterLeavingTheTab: StoryObj = {
  render: () => {
    firstLink(slowChoice());
    return { components: { GamePage, Toaster }, template: '<GamePage :id="5" /><Toaster />' };
  },
  play: async ({ canvasElement }) => {
    await chooseAndLeave(canvasElement);
    answerChoice({ status: 503, data: { code: 'steam_unavailable' } });
    await within(document.body).findByText(/Steam did not answer/);
    expect(within(canvasElement).queryByText(/are read in the background/)).toBeNull();
  },
};

export const SteamChosenAfterLeavingThePage: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink(slowChoice()),
  play: async ({ canvasElement }) => {
    timers = fakeTimers();
    await chooseAndLeave(canvasElement);
    const before = reads();
    shown.isOpen = false;
    await waitFor(() => expect(within(canvasElement).queryByRole('tab')).toBeNull());
    answerChoice({ data: { ...linkedToSteam, progress: null } });
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(timers.delays()).toEqual([]);
    expect(reads()).toBe(before);
  },
};

export const SteamRetriesStopOnUnmount: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink(),
  play: async ({ canvasElement }) => {
    await chooseFirst(canvasElement);
    const before = reads();
    shown.isOpen = false;
    await waitFor(() => expect(timers.delays()).toEqual([]));
    await timers.run();
    expect(reads()).toBe(before);
  },
};

export const SteamRetryInFlightStartsNothingAfterUnmount: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink(),
  play: async ({ canvasElement }) => {
    await chooseFirst(canvasElement);
    const running = timers.run();
    shown.isOpen = false;
    await running;
    expect(timers.delays()).toEqual([]);
  },
};

export const SteamRetriesStopWhenTheGameChanges: StoryObj = {
  beforeEach: restoreTimers,
  render: () => firstLink(),
  play: async ({ canvasElement }) => {
    await chooseFirst(canvasElement);
    shown.id = 7;
    await waitFor(() => expect(timers.delays()).toEqual([]));
  },
};

export const BigTotalsAreGrouped: StoryObj = {
  render: page(onlySteam([
    ...Array.from({ length: 1001 }, (_, index) => achievement(1000 + index, 'mined', index + 1, index + 1, 'done', 'easy', 50)),
  ], 1001)),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('1,001 / 1,001', { selector: 'dd' });
    canvas.getByRole('button', { name: 'All 1,001' });
    canvas.getByRole('button', { name: 'Completed 1,001' });
    expect(canvas.getByRole('heading', { name: /Blocks mined/ })).toHaveTextContent('1,001 / 1,001');
  },
};
