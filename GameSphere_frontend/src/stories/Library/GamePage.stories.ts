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
  catalogId: 121, coverUrl: null, hasOwnCover: false, review: null, progress: { completed: 1, total: 4, lastSaveAt: '2026-12-01T10:00:00Z' },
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
    { path: '/contact', name: 'contact', component: { template: '<div />' } },
  ])],
  beforeEach: () => {
    const { adapter, baseURL } = api.defaults;
    setLocale('en');
    return () => Object.assign(api.defaults, { adapter, baseURL });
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

export const ReportOnlyWithoutReader: StoryObj = {
  render: page({ ...loaded, 'get /library/5/saves': { data: [save(12, 2, null), save(11, 1, 'minecraft')] } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Saves' }));
    const links = await canvas.findAllByRole('link', { name: /Report that it does not work/ });
    expect(links).toHaveLength(1);
    expect(links[0]).toHaveAccessibleName(/^Report that it does not work\s*, version 2$/);
    expect(links[0]).toHaveAttribute('href', expect.stringContaining('/contact?game=5&save=12'));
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

export const HoursFromEpic: StoryObj = {
  render: page({
    ...loaded,
    'get /library/5': { data: { ...game, playTime: { minutes: 9000, selectedSource: 'epic', sources: [
      { source: 'pc', minutes: 120, recordedAt: '2026-12-01T10:00:00Z' }, { source: 'epic', minutes: 9000, recordedAt: '2026-12-02T10:00:00Z' },
    ] } } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Hours' }));
    expect(canvas.getByRole('radio', { name: /Epic/ })).toBeChecked();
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

export const DetailsAreReadOnlyAndRemove: StoryObj = {
  render: page({ ...loaded, 'delete /library/5': { status: 204 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    const panel = within(canvas.getByRole('tabpanel'));
    for (const text of ['Minecraft', '18/11/2011', 'Survival', 'Blocks.']) panel.getByText(text, { selector: 'dd' });
    expect(panel.queryByLabelText('Title')).toBeNull();
    expect(panel.queryByLabelText('Description')).toBeNull();
    expect(panel.queryByRole('button', { name: 'Save details' })).toBeNull();

    await userEvent.click(canvas.getByRole('button', { name: 'Remove game' }));
    await userEvent.click((await dialog()).getByRole('button', { name: 'Remove game' }));
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ method: 'delete', url: '/library/5' }));
  },
};

export const DetailsSayWhatIsMissing: StoryObj = {
  render: page({ ...loaded, 'get /library/5': { data: { ...game, description: '', genres: [], releaseDate: null } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    for (const text of ['No date', 'No genres', 'No description']) canvas.getByText(text);
  },
};

const withToaster = (routes: Routes) => () => {
  answerWith(routes);
  return { components: { GamePage, Toaster }, template: '<GamePage :id="5" /><Toaster />' };
};
const chooseStatus = async (canvasElement: HTMLElement, name: string) => {
  const trigger = await within(canvasElement).findByRole('combobox', { name: 'Status' });
  await userEvent.click(trigger);
  await userEvent.click(await within(document.body).findByRole('option', { name }));
  return trigger;
};

export const StatusSavesWhenChosen: StoryObj = {
  render: page({ ...loaded, 'put /library/5/status': ({ body }) => ({ data: { ...game, progress: null, status: body.status } }) }),
  play: async ({ canvasElement }) => {
    const trigger = await chooseStatus(canvasElement, '100% completed');
    await waitFor(() => expect(requests.find(({ method }) => method === 'put')).toMatchObject({ url: '/library/5/status', body: { status: 'completed' } }));
    await waitFor(() => expect(trigger).toBeEnabled());
    expect(trigger).toHaveTextContent('100% completed');
    await waitFor(() => expect(trigger).toHaveFocus());
    // A change keeps what the page had counted.
    expect(within(canvasElement).getByText('1 / 4')).toBeInTheDocument();
  },
};

export const FailedStatusGoesBack: StoryObj = {
  render: withToaster({ ...loaded, 'put /library/5/status': { status: 500 } }),
  play: async ({ canvasElement }) => {
    const trigger = await chooseStatus(canvasElement, 'Archived');
    await within(document.body).findByText('Something failed on our side. Try again.');
    await waitFor(() => expect(trigger).toHaveTextContent('Playing'));
  },
};

let answerColor: (answer: Answer) => void;
export const QuickChangesKeepEachOther: StoryObj = {
  render: page({
    ...loaded,
    'put /library/5/color': () => new Promise<Answer>((resolve) => { answerColor = resolve; }),
    'put /library/5/status': { data: { ...game, progress: null, status: 'paused' } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    await userEvent.click(canvas.getByTitle('Red'));
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ url: '/library/5/color', body: { color: 'red' } }));
    const trigger = await chooseStatus(canvasElement, 'Paused');
    await waitFor(() => expect(trigger).toBeEnabled());
    // This answer was made before the status changed.
    answerColor({ data: { ...game, progress: null, cardColor: 'red' } });
    await waitFor(() => expect(canvas.getByRole('radio', { name: 'Red' })).toBeChecked());
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(trigger).toHaveTextContent('Paused');
  },
};

export const FailedColourGoesBack: StoryObj = {
  render: withToaster({ ...loaded, 'put /library/5/color': { status: 500 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    await userEvent.click(canvas.getByTitle('Red'));
    await within(document.body).findByText('Something failed on our side. Try again.');
    await waitFor(() => expect(canvas.getByRole('radio', { name: 'Green' })).toBeChecked());
  },
};

const review = (score: number, text: string) => ({ score, text, reviewedAt: '2026-12-01T10:00:00Z' });
export const ReviewSavedAndDeleted: StoryObj = {
  render: page({
    ...loaded,
    'put /library/5/review': ({ body }) => ({ data: { ...game, progress: null, review: review(body.score, body.text) } }),
    'delete /library/5/review': { data: { ...game, progress: null } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    const score = within(canvas.getByRole('group', { name: 'Score (0 to 10)' }));
    expect(score.getAllByRole('radio')).toHaveLength(11);
    for (const radio of score.getAllByRole('radio')) {
      const target = radio.closest('label')!.getBoundingClientRect();
      expect(Math.min(target.width, target.height)).toBeGreaterThanOrEqual(44);
    }
    expect(canvas.queryByRole('button', { name: 'Delete review' })).toBeNull();

    await userEvent.click(canvas.getByRole('button', { name: 'Save review' }));
    await canvas.findByText('Choose a score from 0 to 10.');
    expect(requests.some(({ method }) => method === 'put')).toBe(false);

    await userEvent.click(score.getByRole('radio', { name: '8' }));
    await userEvent.type(canvas.getByLabelText('Your text (optional)'), '<b>Great</b>');
    await userEvent.click(canvas.getByRole('button', { name: 'Save review' }));
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ url: '/library/5/review', body: { score: 8, text: '<b>Great</b>' } }));
    await userEvent.click(await canvas.findByRole('button', { name: 'Delete review' }));
    await waitFor(() => expect(score.getByRole('radio', { name: '0' })).toHaveFocus());
    expect(canvas.getByLabelText('Your text (optional)')).toHaveValue('');
    expect(score.queryByRole('radio', { checked: true })).toBeNull();
    expect(canvas.queryByRole('button', { name: 'Delete review' })).toBeNull();
  },
};

// Images inside the story, so nothing goes to the network.
const icon = 'data:image/svg+xml,<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"/>';
const brokenIcon = 'data:image/png;base64,AAAA';
const png = () => new File(['x'], 'photo.png', { type: 'image/png' });
/** An own address is relative to the API, so here the API has no base and the image stays in the story. */
const inStory = (routes: Routes) => () => {
  const view = withToaster(routes)();
  api.defaults.baseURL = '';
  return view;
};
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

const covered = { ...game, progress: null, coverUrl: icon, hasOwnCover: true };

export const AddAndChangeImage: StoryObj = {
  render: inStory({ ...loaded, 'put /library/5/cover': { data: covered } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const input = await canvas.findByLabelText('Add image to Minecraft');
    expect(input.closest('[aria-hidden="true"]')).toBeNull();
    await userEvent.upload(input, png());
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ method: 'put', url: '/library/5/cover' }));
    await canvas.findByLabelText('Change image of Minecraft');
    expect(canvas.queryByLabelText('Add image to Minecraft')).toBeNull();
    expect(canvasElement.querySelector('.memory-card img')).toHaveAttribute('src', icon);
  },
};

export const LargeImageIsNotSent: StoryObj = {
  render: inStory(loaded),
  play: async ({ canvasElement }) => {
    const input = await within(canvasElement).findByLabelText('Add image to Minecraft');
    await userEvent.upload(input, new File([new Uint8Array(5 * 1024 * 1024 + 1)], 'big.png', { type: 'image/png' }));
    await within(document.body).findByText('The image is over 5 MB.');
    expect(requests.some(({ method }) => method === 'put')).toBe(false);
  },
};

export const BrokenImageGetsTheButton: StoryObj = {
  render: page({ ...loaded, 'get /library/5': { data: { ...game, coverUrl: brokenIcon } } }),
  play: async ({ canvasElement }) => { await within(canvasElement).findByLabelText('Add image to Minecraft'); },
};

export const CatalogueImageHasNoButton: StoryObj = {
  render: page({ ...loaded, 'get /library/5': { data: { ...game, coverUrl: icon } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: 'Minecraft', level: 1 });
    await new Promise((resolve) => setTimeout(resolve, 100));
    expect(canvas.queryByLabelText(/image/)).toBeNull();
  },
};

const openDetails = async (canvasElement: HTMLElement) => {
  const canvas = within(canvasElement);
  await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
  return canvas;
};
const colorBodies = () => requests.filter(({ url }) => url === '/library/5/color').map(({ body }) => body.color);
const stored = (extra: Record<string, unknown>) => ({ data: { ...game, progress: null, ...extra } });

export const TwoQuickColoursKeepTheLast: StoryObj = {
  render: page({
    ...loaded,
    'put /library/5/color': ({ body }) => new Promise<Answer>((resolve) => { answerColor = resolve; }).then(() => stored({ cardColor: body.color })),
  }),
  play: async ({ canvasElement }) => {
    const canvas = await openDetails(canvasElement);
    await userEvent.click(canvas.getByTitle('Red'));
    await userEvent.click(canvas.getByTitle('Pink'));
    expect(colorBodies()).toEqual(['red']);
    answerColor({});
    await waitFor(() => expect(colorBodies()).toEqual(['red', 'pink']));
    answerColor({});
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(canvas.getByRole('radio', { name: 'Pink' })).toBeChecked();
  },
};

export const FailedSecondColourGoesBackToTheStoredOne: StoryObj = {
  render: withToaster({
    ...loaded,
    'put /library/5/color': ({ body }) => body.color === 'red'
      ? new Promise<Answer>((resolve) => { answerColor = resolve; })
      : { status: 500 },
  }),
  play: async ({ canvasElement }) => {
    const canvas = await openDetails(canvasElement);
    await userEvent.click(canvas.getByTitle('Red'));
    await userEvent.click(canvas.getByTitle('Pink'));
    answerColor(stored({ cardColor: 'red' }));
    await within(document.body).findByText('Something failed on our side. Try again.');
    await waitFor(() => expect(canvas.getByRole('radio', { name: 'Red' })).toBeChecked());
  },
};

let answerStatus: (answer: Answer) => void;
export const LateStatusKeepsTheColour: StoryObj = {
  render: page({
    ...loaded,
    'put /library/5/status': () => new Promise<Answer>((resolve) => { answerStatus = resolve; }),
    'put /library/5/color': stored({ cardColor: 'red' }),
  }),
  play: async ({ canvasElement }) => {
    const trigger = await chooseStatus(canvasElement, 'Paused');
    // Nothing else can be chosen while it is being saved.
    expect(trigger).toBeDisabled();
    const canvas = await openDetails(canvasElement);
    await userEvent.click(canvas.getByTitle('Red'));
    await waitFor(() => expect(canvasElement.querySelector('.hero')!.getAttribute('style')).toContain('--card-red'));
    // This answer was made before the colour changed.
    answerStatus(stored({ status: 'paused' }));
    await waitFor(() => expect(trigger).toBeEnabled());
    expect(trigger).toHaveTextContent('Paused');
    expect(canvasElement.querySelector('.hero')!.getAttribute('style')).toContain('--card-red');
    expect(canvas.getByRole('radio', { name: 'Red' })).toBeChecked();
  },
};

export const ReviewEditKeepsTheTextWhenItFails: StoryObj = {
  render: page({
    ...loaded,
    'get /library/5': { data: { ...game, review: review(6, 'Fine') } },
    'put /library/5/review': { status: 500 },
    'delete /library/5/review': { status: 500 },
    'put /library/5/status': stored({ status: 'paused' }),
  }),
  play: async ({ canvasElement }) => {
    const canvas = await openDetails(canvasElement);
    const text = canvas.getByLabelText('Your text (optional)');
    expect(text).toHaveValue('Fine');
    expect(canvas.getByRole('radio', { name: '6' })).toBeChecked();
    expect(text).toHaveAttribute('maxlength', '4000');
    await userEvent.type(text, ' indeed');
    await userEvent.click(canvas.getByRole('radio', { name: '9' }));

    // A change of another part does not wipe what is being written.
    const trigger = await chooseStatus(canvasElement, 'Paused');
    await waitFor(() => expect(trigger).toBeEnabled());
    expect(text).toHaveValue('Fine indeed');

    // The list of statuses hides the page until it closes.
    await userEvent.click(await canvas.findByRole('button', { name: 'Save review' }));
    await canvas.findByText('Something failed on our side. Try again.');
    expect(requests.at(-1)).toMatchObject({ url: '/library/5/review', body: { score: 9, text: 'Fine indeed' } });
    expect(text).toHaveValue('Fine indeed');
    expect(canvas.getByRole('radio', { name: '9' })).toBeChecked();

    await userEvent.click(canvas.getByRole('button', { name: 'Delete review' }));
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ method: 'delete' }));
    await waitFor(() => expect(canvas.getByRole('button', { name: 'Delete review' })).toBeEnabled());
    expect(text).toHaveValue('Fine indeed');
  },
};

export const RefusedImageKeepsTheButton: StoryObj = {
  render: inStory({ ...loaded, 'put /library/5/cover': { status: 400, data: { code: 'cover_type' } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.upload(await canvas.findByLabelText('Add image to Minecraft'), png());
    await within(document.body).findByText('Choose a JPG, PNG or WebP image.');
    expect(canvas.getByLabelText('Add image to Minecraft')).toHaveAttribute('aria-busy', 'false');
  },
};

export const ImageRefusedByTheProxy: StoryObj = {
  render: inStory({ ...loaded, 'put /library/5/cover': { status: 413 } }),
  play: async ({ canvasElement }) => {
    await userEvent.upload(await within(canvasElement).findByLabelText('Add image to Minecraft'), png());
    await within(document.body).findByText('The image is over 5 MB.');
  },
};

export const FocusStaysAfterAddingAnImage: StoryObj = {
  render: inStory({ ...loaded, 'put /library/5/cover': { data: covered } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const input = await canvas.findByLabelText('Add image to Minecraft');
    expect(input.closest('a')).toBeNull();
    input.focus();
    await userEvent.upload(input, png());
    await waitFor(() => expect(canvas.getByLabelText('Change image of Minecraft')).toHaveFocus());
  },
};

export const BrokenOwnImageAsksForANewOne: StoryObj = {
  render: inStory({ ...loaded, 'get /library/5': { data: { ...game, coverUrl: brokenIcon, hasOwnCover: true } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByLabelText('Add image to Minecraft');
    expect(canvas.queryByLabelText('Change image of Minecraft')).toBeNull();
  },
};

const reviewText = (canvas: ReturnType<typeof within>) => canvas.getByLabelText('Your text (optional)');
const scoreRadio = (canvas: ReturnType<typeof within>, name: string) =>
  within(canvas.getByRole('group', { name: 'Score (0 to 10)' })).getByRole('radio', { name });

export const ReviewReloadKeepsWhatWasEdited: StoryObj = {
  render: () => {
    let reads = 0;
    return page({
      ...loaded,
      // The second read has another review, written somewhere else.
      'get /library/5': () => ({ data: { ...game, review: ++reads === 1 ? review(6, 'Old') : review(9, 'Elsewhere') } }),
      'post /library/5/saves': { status: 201, data: { ...save(13, 3, 'minecraft'), unlocked: [] } },
    })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    await userEvent.type(reviewText(canvas), ' and mine');
    await userEvent.upload(canvas.getByLabelText('Upload save'), new File(['{}'], 'stats.json'));
    await userEvent.click((await dialog()).getByRole('button', { name: 'Close' }));
    // The score was not edited, so it follows the new review. The text was.
    await waitFor(() => expect(scoreRadio(canvas, '9')).toBeChecked());
    expect(reviewText(canvas)).toHaveValue('Old and mine');
  },
};

let answerReview: (answer: Answer) => void;
export const ReviewKeepsWhatIsTypedWhileSaving: StoryObj = {
  render: page({ ...loaded, 'put /library/5/review': () => new Promise<Answer>((resolve) => { answerReview = resolve; }) }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    await userEvent.click(scoreRadio(canvas, '7'));
    await userEvent.type(reviewText(canvas), 'First');
    await userEvent.click(canvas.getByRole('button', { name: 'Save review' }));
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ method: 'put', url: '/library/5/review' }));
    await userEvent.type(reviewText(canvas), ' and more');
    answerReview({ data: { ...game, progress: null, review: review(7, 'First') } });
    await canvas.findByRole('button', { name: 'Delete review' });
    await waitFor(() => expect(canvas.getByRole('button', { name: 'Save review' })).toBeEnabled());
    expect(reviewText(canvas)).toHaveValue('First and more');
    expect(scoreRadio(canvas, '7')).toBeChecked();
  },
};

export const ReviewDeletedWithUnsavedEdits: StoryObj = {
  render: page({
    ...loaded,
    'get /library/5': { data: { ...game, review: review(6, 'Old') } },
    'delete /library/5/review': { data: { ...game, progress: null } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Details' }));
    await userEvent.click(scoreRadio(canvas, '2'));
    await userEvent.type(reviewText(canvas), ' not saved');
    await userEvent.click(canvas.getByRole('button', { name: 'Delete review' }));
    await waitFor(() => expect(canvas.queryByRole('button', { name: 'Delete review' })).toBeNull());
    await waitFor(() => expect(reviewText(canvas)).toHaveValue(''));
    expect(within(canvas.getByRole('group', { name: 'Score (0 to 10)' })).queryByRole('radio', { checked: true })).toBeNull();
  },
};

let answerStale: (answer: Answer) => void;
export const StaleReadDoesNotUndoAChange: StoryObj = {
  render: () => {
    let reads = 0;
    let status = 'playing';
    return page({
      ...loaded,
      // The read after the upload is answered only after the status changed, with what there was before.
      'get /library/5': () => (++reads === 2
        ? new Promise<Answer>((resolve) => { answerStale = resolve; })
        : { data: { ...game, status } }),
      'put /library/5/status': ({ body }) => {
        status = body.status;
        return { data: { ...game, progress: null, status } };
      },
      'post /library/5/saves': { status: 201, data: { ...save(13, 3, 'minecraft'), unlocked: [] } },
    })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.upload(await canvas.findByLabelText('Upload save'), new File(['{}'], 'stats.json'));
    await userEvent.click((await dialog()).getByRole('button', { name: 'Close' }));
    await waitFor(() => expect(document.querySelector('[role=dialog]')).toBeNull());
    const trigger = await chooseStatus(canvasElement, 'Paused');
    await waitFor(() => expect(trigger).toHaveTextContent('Paused'));
    answerStale({ data: { ...game, status: 'playing' } });
    await new Promise((resolve) => setTimeout(resolve, 100));
    expect(trigger).toHaveTextContent('Paused');
  },
};

/** The colour that a CSS value gives inside an element, as the browser computes it. */
const colorIn = (parent: Element, value: string) => {
  const probe = parent.appendChild(document.createElement('span'));
  probe.style.color = value;
  const color = getComputedStyle(probe).color;
  probe.remove();
  return color;
};
const contrast = (first: string, second: string) => {
  const luminance = (color: string) => {
    const [r, g, b] = color.match(/[\d.]+/g)!.map(Number).map((part) => part / 255)
      .map((part) => (part <= 0.04045 ? part / 12.92 : ((part + 0.055) / 1.055) ** 2.4));
    return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!;
  };
  const [light, dark] = [luminance(first), luminance(second)].sort((a, b) => b - a);
  return (light! + 0.05) / (dark! + 0.05);
};

export const ImageButtonReadsInBothThemes: StoryObj = {
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const input = await within(canvasElement).findByLabelText('Add image to Minecraft');
    const label = canvasElement.querySelector<HTMLLabelElement>(`label[for="${input.id}"]`)!;
    const root = document.documentElement;
    try {
      for (const isDark of [false, true]) {
        root.classList.toggle('dark', isDark);
        input.focus();
        const card = colorIn(label, 'var(--card)');
        const ring = colorIn(label, 'var(--ring)');
        await waitFor(() => {
          const style = getComputedStyle(label);
          expect(style.backgroundColor).toBe(card);
          expect(style.opacity).toBe('1');
          expect([style.outlineStyle, style.outlineWidth, style.outlineOffset, style.outlineColor])
            .toEqual(['solid', '3px', '-3px', ring]);
          expect(contrast(style.color, style.backgroundColor)).toBeGreaterThanOrEqual(4.5);
          expect(contrast(style.outlineColor, style.backgroundColor)).toBeGreaterThanOrEqual(3);
        });
      }
    } finally {
      root.classList.remove('dark');
    }
  },
};

export const UploadSaveShowsItsFocus: StoryObj = {
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const input = await within(canvasElement).findByLabelText('Upload save');
    const label = canvasElement.querySelector<HTMLLabelElement>(`label[for="${input.id}"]`)!;
    const hero = canvasElement.querySelector('header')!;
    input.focus();
    // Outside the wait: the probe changes the document, and each change makes the wait try again at once.
    const inkOfHero = colorIn(hero, 'var(--ink)');
    await waitFor(() => {
      const style = getComputedStyle(label);
      expect([style.outlineStyle, style.outlineWidth, style.outlineColor]).toEqual(['solid', '3px', inkOfHero]);
    });
    for (const color of ['sea', 'green', 'red', 'slate', 'orange', 'pink']) {
      const ink = color === 'orange' ? 'var(--card-ink-dark)' : 'var(--card-ink)';
      expect(contrast(colorIn(hero, ink), colorIn(hero, `var(--card-${color})`))).toBeGreaterThanOrEqual(3);
    }
  },
};

export const ReportFitsNarrowScreen: StoryObj = {
  render: () => {
    answerWith({ ...loaded, 'get /library/5/saves': { data: [save(12, 2, null)] } });
    setLocale('pt');
    return { components: { GamePage }, template: '<div data-narrow style="width: 320px"><GamePage :id="5" /></div>' };
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Saves' }));
    const link = await canvas.findByRole('link', { name: /^Avisar que não funciona\s*, versão 2$/ });
    const right = canvasElement.querySelector('[data-narrow]')!.getBoundingClientRect().right;
    const row = link.parentElement!;
    for (const element of row.querySelectorAll('*')) expect(element.getBoundingClientRect().right).toBeLessThanOrEqual(right + 0.5);
    expect(link.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    link.focus();
    expect(link).toHaveFocus();
  },
};
