import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import AddGamePage from '@/features/library/AddGamePage.vue';
import SteamImportPage from '@/features/library/SteamImportPage.vue';
import LibraryPage from '@/features/library/LibraryPage.vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import { answerWith, requests, type Answer, type Routes } from '../apiMock';

const game = (id: number, title: string, cardColor: string, completed: number, total: number) => ({
  id, title, cardColor, status: 'playing', coverUrl: null, playTime: { minutes: 2868 },
  progress: { completed, total, lastSaveAt: total ? '2026-12-01T10:00:00Z' : null },
});
const games = [game(1, 'Dave the Diver', 'sea', 78, 93), game(2, 'Minecraft', 'green', 83, 220), game(3, 'Stardew Valley', 'orange', 0, 0)];
const player = { data: { xp: 18950, level: 25, xpInLevel: 350, xpForNextLevel: 1400, completed: 161 } };
const library = { 'get /library/progress': player, 'get /library': { data: { items: games, total: 3 } } };

const routes = [
  { path: '/', name: 'home', component: { template: '<div />' } },
  { path: '/library', name: 'library', component: { template: '<div />' } },
  { path: '/library/:id(\\d+)', name: 'game', component: { template: '<div />' } },
  { path: '/library/add', name: 'addGame', component: { template: '<div />' } },
  { path: '/library/import', name: 'importGames', component: { template: '<div />' } },
  { path: '/profile', name: 'profile', component: { template: '<div />' } },
  { path: '/login', name: 'login', component: { template: '<div />' } },
];

const meta: Meta = {
  title: 'Features/Library',
  parameters: { layout: 'fullscreen' },
  decorators: [vueRouter(routes)],
  beforeEach: () => {
    const { adapter, baseURL } = api.defaults;
    setLocale('en');
    return () => Object.assign(api.defaults, { adapter, baseURL });
  },
};
export default meta;

const page = (component: any, routesOfApi: Routes) => () => {
  answerWith(routesOfApi);
  return { components: { Page: component }, template: '<Page />' };
};

export const WithGames: StoryObj = {
  render: page(LibraryPage, library),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('78/93');
    expect(canvas.getByText('3 games, 161 achievements')).toBeInTheDocument();
    expect(canvas.getByText('not read yet')).toBeInTheDocument();
    expect(canvas.getByRole('link', { name: 'Dave the Diver' })).toHaveAttribute('href', expect.stringContaining('/library/1'));

    await userEvent.type(canvas.getByLabelText('Find a game'), 'mine');
    await waitFor(() => expect(requests.at(-1)?.params).toMatchObject({ search: 'mine', page: 1 }));
  },
};

// Images inside the story, so nothing goes to the network.
const icon = 'data:image/svg+xml,<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"/>';
const covers = [game(1, 'Dave the Diver', 'sea', 1, 2), { ...game(2, 'Minecraft', 'green', 1, 2), coverUrl: icon }, { ...game(3, 'Celeste', 'pink', 0, 0), coverUrl: 'data:image/png;base64,AAAA' }];

export const ImageButtonOnlyWhereItIsMissing: StoryObj = {
  render: () => {
    const view = page(LibraryPage, {
      ...library,
      'get /library': { data: { items: covers, total: 3 } },
      'put /library/1/cover': { data: { ...covers[0], progress: null, coverUrl: icon, hasOwnCover: true } },
    })();
    api.defaults.baseURL = '';
    return view;
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const input = await canvas.findByLabelText('Add image to Dave the Diver');
    await canvas.findByLabelText('Add image to Celeste');
    expect(canvas.queryByLabelText('Add image to Minecraft')).toBeNull();
    expect(input.closest('a')).toBeNull();

    // With the keyboard, right after the link of the card.
    canvas.getByRole('link', { name: 'Dave the Diver' }).focus();
    await userEvent.tab();
    expect(input).toHaveFocus();

    await userEvent.upload(input, new File(['x'], 'photo.png', { type: 'image/png' }));
    await waitFor(() => expect(canvas.queryByLabelText('Add image to Dave the Diver')).toBeNull());
    await waitFor(() => expect(canvas.getByRole('link', { name: 'Dave the Diver' })).toHaveFocus());
    // The answer has no progress, and the card keeps the one it had.
    expect(canvas.getAllByText('1/2')).toHaveLength(2);
  },
};

let answerStale: (answer: Answer) => void;
export const StaleListDoesNotUndoAnImage: StoryObj = {
  render: () => {
    let reads = 0;
    let first = covers[0]!;
    const view = page(LibraryPage, {
      ...library,
      // The read after the search is answered only after the image was added, with what there was before.
      'get /library': () => (++reads === 2
        ? new Promise<Answer>((resolve) => { answerStale = resolve; })
        : { data: { items: [first], total: 1 } }),
      'put /library/1/cover': () => {
        first = { ...first, coverUrl: icon };
        return { data: { ...first, progress: null, hasOwnCover: true } };
      },
    })();
    api.defaults.baseURL = '';
    return view;
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const input = await canvas.findByLabelText('Add image to Dave the Diver');
    await userEvent.type(canvas.getByLabelText('Find a game'), 'dave');
    await waitFor(() => expect(requests.at(-1)?.params).toMatchObject({ search: 'dave' }));
    await userEvent.upload(input, new File(['x'], 'photo.png', { type: 'image/png' }));
    await waitFor(() => expect(canvas.queryByLabelText('Add image to Dave the Diver')).toBeNull());
    answerStale({ data: { items: [covers[0]], total: 1 } });
    await new Promise((resolve) => setTimeout(resolve, 100));
    expect(canvas.queryByLabelText('Add image to Dave the Diver')).toBeNull();
  },
};

export const FilterHasEveryStatus: StoryObj = {
  render: page(LibraryPage, library),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('78/93');
    await userEvent.click(canvas.getByRole('combobox', { name: 'Status' }));
    const options = await within(document.body).findAllByRole('option');
    expect(options.map((option) => option.textContent?.trim()))
      .toEqual(['All', 'Backlog', 'Playing', 'Paused', 'Finished', '100% completed', 'Abandoned', 'Archived']);
    await userEvent.click(options.at(-1)!);
    await waitFor(() => expect(requests.at(-1)?.params).toMatchObject({ status: 'archived' }));
  },
};

export const BigTotalsAreGrouped: StoryObj = {
  render: page(LibraryPage, { ...library, 'get /library': { data: { items: [game(1, 'Dave the Diver', 'sea', 1200, 1500)], total: 1 } } }),
  play: async ({ canvasElement }) => { await within(canvasElement).findByText('1,200/1,500'); },
};

export const Empty: StoryObj = {
  render: page(LibraryPage, { ...library, 'get /library': { data: { items: [], total: 0 } } }),
  play: async ({ canvasElement }) => {
    const link = await within(canvasElement).findByRole('link', { name: 'Add your first game' });
    expect(link).toHaveAttribute('href', expect.stringContaining('/library/add'));
  },
};

export const Loading: StoryObj = {
  render: page(LibraryPage, { 'get /library': () => new Promise(() => {}), 'get /library/progress': () => new Promise(() => {}) }),
  play: async ({ canvasElement }) => { await within(canvasElement).findByText('Loading'); },
};

let isDown = false;
export const ErrorThenRetry: StoryObj = {
  render: () => {
    isDown = true;
    return page(LibraryPage, { ...library, 'get /library': () => (isDown ? { status: 500 } : { data: { items: games, total: 3 } }) })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: 'We could not open your library' });
    isDown = false;
    await userEvent.click(canvas.getByRole('button', { name: 'Try again' }));
    await canvas.findByText('78/93');
  },
};

const found = { id: 7, title: 'Dave the Diver', description: 'Sushi and fish.', genres: ['rpg'], releaseDate: '2023-06-28', coverUrl: null };

export const AddFromCatalogue: StoryObj = {
  render: page(AddGamePage, {
    'get /catalog/games': { data: [found] },
    'post /library': { status: 201, data: { id: 5 } },
    'put /library/5/hours': { data: { id: 5 } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.type(canvas.getByLabelText('Game title'), 'dave{Enter}');
    await userEvent.click(await canvas.findByRole('button', { name: /Dave the Diver/ }));
    expect(canvas.getByLabelText('Title')).toHaveValue('Dave the Diver');
    expect(canvas.getByLabelText('RPG')).toBeChecked();

    await userEvent.type(canvas.getByLabelText('Hours'), '47');
    await userEvent.click(canvas.getByRole('button', { name: 'Save to library' }));
    await waitFor(() => expect(requests.at(-1)).toMatchObject({ url: '/library/5/hours', body: { minutes: 2820 } }));
    expect(requests.find(({ url, method }) => url === '/library' && method === 'post')?.body)
      .toMatchObject({ title: 'Dave the Diver', catalogId: 7, genres: ['rpg'], releaseDate: '2023-06-28' });
  },
};

export const AddByHandWhenCatalogueFails: StoryObj = {
  render: page(AddGamePage, {
    'get /catalog/games': { status: 503, data: { code: 'catalog_unavailable' } },
    'post /library': { status: 409, data: { code: 'title_taken' } },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(canvas.getByRole('button', { name: 'Save to library' }));
    await canvas.findByText('Enter the title of the game.');
    await waitFor(() => expect(canvas.getByLabelText('Title')).toHaveFocus());

    await userEvent.type(canvas.getByLabelText('Game title'), 'dave{Enter}');
    await canvas.findByText(/The game catalogue did not answer/);
    await userEvent.type(canvas.getByLabelText('Title'), 'Dave');
    await userEvent.click(canvas.getByRole('button', { name: 'Save to library' }));
    await canvas.findByText('You already have a game with this title.');
  },
};

let uploads = 0;
export const FailedSaveCanBeSentAgain: StoryObj = {
  render: () => {
    uploads = 0;
    return page(AddGamePage, {
      'post /library/identify-save': { data: { gameTitle: 'Minecraft', reader: 'minecraft', metrics: {} } },
      'get /catalog/games': { data: [] },
      'post /library': { status: 201, data: { id: 5 } },
      'post /library/5/saves': () => (++uploads === 1 ? { status: 500 } : { status: 201, data: { unlocked: [{}] } }),
    })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.upload(canvas.getByLabelText('Choose file'), new File(['{}'], 'stats.json'));
    await canvas.findByText(/This save is from Minecraft/);
    expect(canvas.getByLabelText('Title')).toHaveValue('Minecraft');

    await userEvent.click(canvas.getByRole('button', { name: 'Save to library' }));
    await canvas.findByText(/one part is missing/);
    await userEvent.click(canvas.getByRole('button', { name: 'Try the missing part' }));
    await waitFor(() => expect(uploads).toBe(2));
    expect(requests.filter(({ url, method }) => url === '/library' && method === 'post')).toHaveLength(1);
  },
};

const steamGame = (appId: number, name: string, minutes: number, isInLibrary = false) => ({ appId, name, minutes, isInLibrary });
const steamGames = { data: [steamGame(1, 'Celeste', 90), steamGame(2, 'Hades', 1200), steamGame(3, 'Portal', 60, true), steamGame(4, 'Portal 2', 30)] };

export const ImportSeveralGames: StoryObj = {
  render: page(SteamImportPage, { 'get /steam/games': steamGames, 'post /steam/import': { status: 503, data: { code: 'catalog_unavailable' } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const boxes = await canvas.findAllByRole('checkbox');
    expect(boxes.map((box) => box.closest('label')?.textContent)).toEqual(['Hades20 h', 'Celeste1.5 h', 'Portal 20.5 h']);
    canvas.getByText('1 game is already in your library and is not shown here.');
    expect(canvas.getByRole('button', { name: 'Add to library' })).toBeDisabled();

    await userEvent.type(canvas.getByLabelText('Search your Steam games'), 'portal');
    await userEvent.click(canvas.getByRole('button', { name: 'Choose the 1 shown' }));
    await userEvent.clear(canvas.getByLabelText('Search your Steam games'));
    await userEvent.click(canvas.getByRole('checkbox', { name: /Hades/ }));
    canvas.getByText('2 games chosen');
    await userEvent.click(canvas.getByRole('button', { name: 'Add to library' }));

    await canvas.findByRole('alert');
    expect(requests.at(-1)?.body).toEqual({ appIds: [4, 2] });
    // Nothing was added, so the choice stays for another try.
    canvas.getByText('2 games chosen');
  },
};

export const ImportInBatches: StoryObj = {
  render: page(SteamImportPage, {
    'get /steam/games': { data: Array.from({ length: 130 }, (_, index) => steamGame(index + 1, `Game ${index + 1}`, 0)) },
    'post /steam/import': ({ body }) => ({ data: { added: body.appIds.length, skipped: 0 } }),
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('button', { name: 'Choose the 130 shown' }));
    await userEvent.click(canvas.getByRole('button', { name: 'Add to library' }));
    await waitFor(() => expect(requests.filter(({ method }) => method === 'post').map(({ body }) => body.appIds.length)).toEqual([100, 30]));
  },
};

export const ImportWithoutSteam: StoryObj = {
  render: page(SteamImportPage, { 'get /steam/games': { status: 409, data: { code: 'steam_not_linked' } } }),
  play: async ({ canvasElement }) => {
    const link = await within(canvasElement).findByRole('link', { name: 'Go to linked accounts' });
    expect(link).toHaveAttribute('href', expect.stringContaining('/profile'));
  },
};
