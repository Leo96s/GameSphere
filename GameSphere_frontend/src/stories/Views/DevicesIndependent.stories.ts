import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import LoginPage from '@/views/Login/LoginPage.vue';
import PcLinkPage from '@/views/Profile/PcLinkPage.vue';
import { answerWith, requests, type Routes } from '../apiMock';

/** Section 4 of the PC app plan, derived independently: nothing without a click, fixed return path. */
const user = { id: 9, firstName: 'Ana', lastName: 'Silva', email: 'ana@example.com' };
const CODE = 'BCDF-GHJK';
const pending = () => sessionStorage.getItem('pendingPcCode');
const found: Routes = {
  [`get /devices/pairings/${CODE}`]: { data: { name: 'Tower', platform: 'windows', createdAt: '2026-12-23T10:00:00Z' } },
};

const router = (initialRoute: string) => [vueRouter(
  ['/', '/login', '/register', '/library', '/profile', '/profile/pc', '/elsewhere'].map((path) => ({ path, component: { template: '<div />' } })),
  { initialRoute },
)];

const meta: Meta = {
  title: 'Views/DevicesIndependent',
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

const show = (component: any, routes: Routes, { signedIn = true, waiting = '' } = {}) => () => {
  if (signedIn) localStorage.setItem('user', JSON.stringify(user));
  if (waiting) sessionStorage.setItem('pendingPcCode', waiting);
  answerWith(routes);
  return { components: { Page: component }, template: '<div><Page /><output data-testid="address">{{ $route.fullPath }}</output></div>' };
};
const address = (canvas: ReturnType<typeof within>) => canvas.getByTestId('address').textContent;

export const HostileCode: StoryObj = {
  decorators: router('/profile/pc#code=../../User/9/deactivate'),
  render: show(PcLinkPage, {}),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await waitFor(() => expect(address(canvas)).toBe('/profile/pc'));
    canvas.getByLabelText('Code shown in the app');
    expect(requests.map(({ url }) => url)).toEqual([]);
    expect(pending()).toBeNull();
  },
};

export const ExtraParametersDecideNothing: StoryObj = {
  decorators: router(`/profile/pc#code=${CODE}&approve=1&next=/elsewhere`),
  render: show(PcLinkPage, found),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('button', { name: 'Connect this PC' });
    await new Promise((resolve) => setTimeout(resolve, 500));
    expect(address(canvas)).toBe('/profile/pc');
    expect(requests.filter(({ method }) => method !== 'get')).toEqual([]);
  },
};

export const SessionExpiresAtTheClick: StoryObj = {
  decorators: router(`/profile/pc#code=${CODE}`),
  render: show(PcLinkPage, { ...found, [`post /devices/pairings/${CODE}/approve`]: { status: 401 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('button', { name: 'Connect this PC' }));
    await canvas.findByText('Sign in to connect this PC.');
    expect(pending()).toBe(CODE);
  },
};

const signIn = async (canvas: ReturnType<typeof within>) => {
  await userEvent.type(canvas.getByLabelText('Email'), 'ana@example.com');
  await userEvent.type(canvas.getByLabelText('Password'), 'long-password-1');
  await userEvent.click(canvas.getByRole('button', { name: 'Sign in' }));
};

export const SignInIgnoresTheAddress: StoryObj = {
  decorators: router('/login?redirect=/elsewhere&next=//evil.example'),
  render: show(LoginPage, { 'post /User/login': { data: { user } } }, { signedIn: false, waiting: CODE }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await signIn(canvas);
    await waitFor(() => expect(address(canvas)).toBe('/profile/pc'));
  },
};

export const StoredTextIsNeverAPath: StoryObj = {
  decorators: router('/login'),
  render: show(LoginPage, { 'post /User/login': { data: { user } } }, { signedIn: false, waiting: '//evil.example/x' }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await signIn(canvas);
    await waitFor(() => expect(address(canvas)).toBe('/library'));
  },
};
