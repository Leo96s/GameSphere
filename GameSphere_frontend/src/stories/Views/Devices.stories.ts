import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import LoginPage from '@/views/Login/LoginPage.vue';
import DevicesSection from '@/views/Profile/DevicesSection.vue';
import PcLinkPage from '@/views/Profile/PcLinkPage.vue';
import { answerWith, requests, type Routes } from '../apiMock';

const user = { id: 9, firstName: 'Ana', lastName: 'Silva', email: 'ana@example.com' };
const CODE = 'BCDF-GHJK';
const pending = () => sessionStorage.getItem('pendingPcCode');
const pairing = { name: '<b>Tower</b>', platform: 'linux', createdAt: '2026-12-23T10:00:00Z' };
const found: Routes = { [`get /devices/pairings/${CODE}`]: { data: pairing } };
const notFound = { status: 404, data: { code: 'pairing_not_found' } };

const router = (initialRoute = '/profile/pc') => [vueRouter(
  ['/', '/login', '/register', '/library', '/profile', '/profile/pc'].map((path) => ({ path, component: { template: '<div />' } })),
  { initialRoute },
)];
const opened = router(`/profile/pc#code=${CODE}`);

const meta: Meta = {
  title: 'Views/Devices',
  parameters: { layout: 'fullscreen' },
  beforeEach: () => {
    const { adapter } = api.defaults;
    setLocale('en');
    localStorage.removeItem('user');
    sessionStorage.clear();
    return () => {
      api.defaults.adapter = adapter;
      localStorage.removeItem('user');
      sessionStorage.clear();
    };
  },
};
export default meta;

const show = (component: any, routes: Routes, { signedIn = true } = {}) => () => {
  if (signedIn) localStorage.setItem('user', JSON.stringify(user));
  answerWith(routes);
  return { components: { Page: component }, template: '<div><Page /><output data-testid="address">{{ $route.fullPath }}</output></div>' };
};
const address = (canvas: ReturnType<typeof within>) => canvas.getByTestId('address').textContent;
const posts = () => requests.filter(({ method }) => method === 'post').map(({ url }) => url);
const dialog = async () => within(await within(document.body).findByRole('dialog'));

export const Confirm: StoryObj = {
  decorators: opened,
  render: show(PcLinkPage, { ...found, [`post /devices/pairings/${CODE}/approve`]: { status: 204 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    // The name is text, never markup.
    await canvas.findByText('<b>Tower</b>');
    canvas.getByText('Linux');
    canvas.getByText(CODE);
    canvas.getByText(/Only confirm if you have just opened the app/);
    await waitFor(() => expect(address(canvas)).toBe('/profile/pc'));
    expect(posts()).toEqual([]);
    expect(pending()).toBeNull();
    await userEvent.dblClick(canvas.getByRole('button', { name: 'Connect this PC' }));
    await canvas.findByText('PC connected. You can go back to the app.');
    expect(posts()).toEqual([`/devices/pairings/${CODE}/approve`]);
  },
};

export const SlowDoubleClick: StoryObj = {
  decorators: opened,
  render: show(PcLinkPage, {
    ...found,
    [`post /devices/pairings/${CODE}/deny`]: () => new Promise((resolve) => setTimeout(resolve, 400, { status: 204 })),
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const deny = await canvas.findByRole('button', { name: 'Do not connect' });
    deny.click();
    deny.click();
    canvas.getByRole('button', { name: 'Connect this PC' }).click();
    await canvas.findByText('You did not connect this PC.');
    expect(posts()).toEqual([`/devices/pairings/${CODE}/deny`]);
  },
};

export const SignedOut: StoryObj = {
  decorators: opened,
  render: show(PcLinkPage, {}, { signedIn: false }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('Sign in to connect this PC.');
    await waitFor(() => expect(address(canvas)).toBe('/profile/pc'));
    expect(pending()).toBe(CODE);
    expect(requests).toHaveLength(0);
    expect(canvas.getByRole('link', { name: 'Sign in' })).toHaveAttribute('href', expect.stringContaining('/login'));
  },
};

export const SessionExpired: StoryObj = {
  decorators: opened,
  render: show(PcLinkPage, { [`get /devices/pairings/${CODE}`]: { status: 401 } }),
  play: async ({ canvasElement }) => {
    await within(canvasElement).findByText('Sign in to connect this PC.');
    expect(pending()).toBe(CODE);
  },
};

export const BackFromSignIn: StoryObj = {
  decorators: router(),
  render: () => {
    sessionStorage.setItem('pendingPcCode', CODE);
    return show(PcLinkPage, { ...found, [`post /devices/pairings/${CODE}/approve`]: { status: 204 } })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('<b>Tower</b>');
    expect(pending()).toBe(CODE);
    expect(posts()).toEqual([]);
    await userEvent.click(canvas.getByRole('button', { name: 'Connect this PC' }));
    await canvas.findByText('PC connected. You can go back to the app.');
    expect(pending()).toBeNull();
  },
};

export const SignInReturns: StoryObj = {
  decorators: router('/login'),
  render: () => {
    sessionStorage.setItem('pendingPcCode', CODE);
    return show(LoginPage, { 'post /User/login': { data: { user } } }, { signedIn: false })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.type(canvas.getByLabelText('Email'), 'ana@example.com');
    await userEvent.type(canvas.getByLabelText('Password'), 'long-password-1');
    await userEvent.click(canvas.getByRole('button', { name: 'Sign in' }));
    await waitFor(() => expect(address(canvas)).toBe('/profile/pc'));
  },
};

export const TypedByHand: StoryObj = {
  decorators: router(),
  render: show(PcLinkPage, found),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const input = await canvas.findByLabelText('Code shown in the app');
    await userEvent.type(input, 'abc');
    await userEvent.click(canvas.getByRole('button', { name: 'Continue' }));
    await canvas.findByText('The code has 8 letters, like BCDF-GHJK.');
    expect(requests).toHaveLength(0);
    await userEvent.clear(input);
    await userEvent.type(input, 'bcdfghjk{Enter}');
    await canvas.findByText('<b>Tower</b>');
    canvas.getByText(CODE);
  },
};

export const ExpiredWhileOpen: StoryObj = {
  decorators: opened,
  render: show(PcLinkPage, { ...found, [`post /devices/pairings/${CODE}/approve`]: notFound }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('button', { name: 'Connect this PC' }));
    await canvas.findByText(/This code is not valid or has expired/);
    canvas.getByLabelText('Code shown in the app');
    expect(canvas.queryByRole('button', { name: 'Connect this PC' })).toBeNull();
  },
};

export const UnknownCode: StoryObj = {
  decorators: router(),
  render: () => {
    sessionStorage.setItem('pendingPcCode', CODE);
    return show(PcLinkPage, { [`get /devices/pairings/${CODE}`]: notFound })();
  },
  play: async ({ canvasElement }) => {
    await within(canvasElement).findByText(/This code is not valid or has expired/);
    expect(pending()).toBeNull();
  },
};

export const TooManyPcs: StoryObj = {
  decorators: opened,
  render: show(PcLinkPage, { ...found, [`post /devices/pairings/${CODE}/approve`]: { status: 409, data: { code: 'device_limit' } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('button', { name: 'Connect this PC' }));
    await canvas.findByText(/You already have 10 connected PCs/);
    expect(canvas.getByRole('link', { name: 'See your PCs' })).toHaveAttribute('href', expect.stringContaining('tab=account'));
  },
};

/** The first approval gets no clear answer, and the code is gone at the next attempt. */
const unanswered = (first: () => { status: number }, next: 'approve' | 'deny', button: string): StoryObj => {
  let approvals = 0;
  return {
    decorators: opened,
    render: () => {
      approvals = 0;
      return show(PcLinkPage, {
        ...found,
        [`post /devices/pairings/${CODE}/deny`]: notFound,
        [`post /devices/pairings/${CODE}/approve`]: () => (approvals++ ? notFound : first()),
      })();
    },
    play: async ({ canvasElement }) => {
      const canvas = within(canvasElement);
      await userEvent.click(await canvas.findByRole('button', { name: 'Connect this PC' }));
      await canvas.findByRole('alert');
      await userEvent.click(canvas.getByRole('button', { name: button }));
      await canvas.findByText(/This PC may already be connected/);
      expect(posts().at(-1)).toBe(`/devices/pairings/${CODE}/${next}`);
      expect(canvas.getByRole('link', { name: 'See your PCs' })).toHaveAttribute('href', expect.stringContaining('tab=account'));
      expect(canvas.queryByText(/PC connected\./)).toBeNull();
      expect(canvas.queryByText(/not valid or has expired/)).toBeNull();
    },
  };
};

export const NoAnswerThenGone: StoryObj = unanswered(() => { throw new Error('network'); }, 'approve', 'Connect this PC');

export const ServerErrorThenGone: StoryObj = unanswered(() => ({ status: 500 }), 'deny', 'Do not connect');

let isDown = true;
export const LoadFails: StoryObj = {
  decorators: opened,
  render: () => {
    isDown = true;
    return show(PcLinkPage, { [`get /devices/pairings/${CODE}`]: () => (isDown ? { status: 500 } : { data: pairing }) })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('alert');
    isDown = false;
    await userEvent.click(canvas.getByRole('button', { name: 'Try again' }));
    await canvas.findByText('<b>Tower</b>');
  },
};

export const ReadsInBothThemes: StoryObj = {
  decorators: opened,
  render: show(PcLinkPage, found),
  play: async ({ canvasElement }) => {
    const warning = (await within(canvasElement).findByText(/Only confirm if/)).parentElement!;
    const root = document.documentElement;
    const luminance = (color: string) => {
      const [r, g, b] = color.match(/[\d.]+/g)!.map(Number).map((part) => part / 255)
        .map((part) => (part <= 0.04045 ? part / 12.92 : ((part + 0.055) / 1.055) ** 2.4));
      return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!;
    };
    /** The computed colours as sRGB, whatever way the tokens are written. */
    const rgb = (value: string) => {
      const context = document.createElement('canvas').getContext('2d')!;
      context.fillStyle = value;
      context.fillRect(0, 0, 1, 1);
      return `${context.getImageData(0, 0, 1, 1).data.slice(0, 3)}`;
    };
    try {
      for (const isDark of [false, true]) {
        root.classList.toggle('dark', isDark);
        await waitFor(() => {
          const [light, dark] = [getComputedStyle(warning).color, getComputedStyle(warning).backgroundColor]
            .map((value) => luminance(rgb(value))).sort((a, b) => b - a);
          expect((light! + 0.05) / (dark! + 0.05)).toBeGreaterThanOrEqual(4.5);
        });
      }
    } finally {
      root.classList.remove('dark');
    }
  },
};

const tower = { id: 3, name: 'Tower', platform: 'windows', createdAt: '2026-12-01T10:00:00Z', lastUsedAt: null };
const laptop = { id: 4, name: 'Laptop', platform: 'linux', createdAt: '2026-12-01T10:00:00Z', lastUsedAt: new Date().toISOString() };

export const YourPcs: StoryObj = {
  decorators: router('/profile'),
  render: show(DevicesSection, {
    'get /devices': { data: [tower, laptop] },
    'delete /devices/3': { status: 500 },
    'delete /devices/4': { status: 204 },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const section = within(await canvas.findByRole('region', { name: 'Your PCs' }));
    section.getByText('Windows. Not used yet.');
    section.getByText('Linux. Last used: today.');

    await userEvent.click(section.getByRole('button', { name: 'Disconnect Tower' }));
    let ask = await dialog();
    ask.getByText(/Your games and hours stay/);
    await userEvent.click(ask.getByRole('button', { name: 'Disconnect' }));
    await section.findByRole('alert');
    section.getByText('Tower', { selector: 'bdi' });

    await waitFor(() => expect(within(document.body).queryByRole('dialog')).toBeNull());
    await userEvent.click(section.getByRole('button', { name: 'Disconnect Laptop' }));
    ask = await dialog();
    await userEvent.click(ask.getByRole('button', { name: 'Disconnect' }));
    await waitFor(() => expect(section.queryByText('Laptop')).toBeNull());
    expect(section.queryByRole('alert')).toBeNull();
  },
};

export const NoPcs: StoryObj = {
  decorators: router('/profile'),
  render: show(DevicesSection, { 'get /devices': { data: [] } }),
  play: async ({ canvasElement }) => {
    await waitFor(() => expect(requests).toHaveLength(1));
    expect(within(canvasElement).queryByRole('heading')).toBeNull();
  },
};

export const PcsFailToLoad: StoryObj = {
  decorators: router('/profile'),
  render: show(DevicesSection, { 'get /devices': { status: 500 } }),
  play: async ({ canvasElement }) => {
    await waitFor(() => expect(requests).toHaveLength(1));
    const canvas = within(canvasElement);
    expect(canvas.queryByRole('heading')).toBeNull();
    expect(canvas.queryByRole('alert')).toBeNull();
  },
};
