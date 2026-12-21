import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import AddGamePage from '@/features/library/AddGamePage.vue';
import LibraryPage from '@/features/library/LibraryPage.vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';

type Answer = { status?: number; data?: unknown };
type Request = { method: string; url: string; body: any; params: any };
const requests: Request[] = [];

/** Answers the API calls of a story. A missing route behaves like a server error. */
const answerWith = (routes: Record<string, Answer | ((request: Request) => Answer | Promise<Answer>)>) => {
  requests.length = 0;
  api.defaults.adapter = async (config) => {
    const isForm = config.data instanceof FormData;
    const request = { method: config.method!, url: config.url!, params: config.params, body: config.data && !isForm ? JSON.parse(config.data) : config.data };
    requests.push(request);
    const route = routes[`${request.method} ${request.url}`];
    const { status = 200, data } = (typeof route === 'function' ? await route(request) : route) ?? { status: 500 };
    const response = { status, data, statusText: '', headers: {}, config };
    if (status >= 400) throw Object.assign(new Error('failed'), { response });
    return response as any;
  };
};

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
  { path: '/library/add', name: 'addGame', component: { template: '<div />' } },
  { path: '/login', name: 'login', component: { template: '<div />' } },
];

const meta: Meta = {
  title: 'Features/Library',
  parameters: { layout: 'fullscreen' },
  decorators: [vueRouter(routes)],
  beforeEach: () => {
    const { adapter } = api.defaults;
    setLocale('en');
    return () => { api.defaults.adapter = adapter; };
  },
};
export default meta;

const page = (component: any, routesOfApi: Parameters<typeof answerWith>[0]) => () => {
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

    await userEvent.type(canvas.getByLabelText('Find a game'), 'mine');
    await waitFor(() => expect(requests.at(-1)?.params).toMatchObject({ search: 'mine', page: 1 }));
  },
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
