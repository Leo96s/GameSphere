import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import { reactive } from 'vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import LandingPage from '@/views/Landing/LandingPage.vue';
import LoginPage from '@/views/Login/LoginPage.vue';
import RequestCodePage from '@/views/Login/RequestCodePage.vue';
import UseCodePage from '@/views/Login/UseCodePage.vue';
import ProfilePage from '@/views/Profile/ProfilePage.vue';
import SteamLinkPage from '@/views/Profile/SteamLinkPage.vue';
import SteamSection from '@/views/Profile/SteamSection.vue';
import RegisterPage from '@/views/Register/RegisterPage.vue';
import { answerWith, requests, type Routes } from '../apiMock';
import { fakeTimers } from '../fakeTimers';

const user = { id: 9, firstName: 'Ana', lastName: 'Silva', email: 'ana@example.com', registrationDate: '2026-12-01T10:00:00Z' };
const achievement = { id: 1, metric: 'mined', tier: 2, target: 1000, progress: 1000, state: 'done', difficulty: 'medium', xp: 100, earnedAt: '2026-12-01T10:00:00Z' };
const profile: Routes = {
  'get /User/by-id/9': { data: user },
  'get /library/progress': { data: { xp: 1000, level: 4, xpInLevel: 250, xpForNextLevel: 350, completed: 13 } },
  'get /library/achievements/recent': { data: [{ gameId: 5, gameTitle: 'Minecraft', achievement }] },
  'get /library/medals': { data: [{ id: 'games', group: 'library', value: 6, tier: 1, goals: [5, 15, 40, 100, 250, 500, 1000, 2000] }, { id: 'rpg', group: 'genres', value: 0, tier: 0, goals: [3, 8, 20, 50, 120, 250, 500, 1000] }] },
  'get /steam': { data: { isAvailable: true, isLinked: false, syncedAt: null } },
  'get /library/storage': { data: { usedBytes: 2_097_152, quotaBytes: 1_073_741_824, games: [{ gameId: 5, title: 'Minecraft', bytes: 2_097_152 }] } },
};

const paths = ['/', '/login', '/register', '/library', '/library/add', '/library/:id', '/medals', '/profile', '/forgetPassword/sentCode', '/forgetPassword/resetPassword', '/recoverAccount/sentCode', '/recoverAccount/recover'];
const meta: Meta = {
  title: 'Views/Account',
  parameters: { layout: 'fullscreen' },
  decorators: [vueRouter(paths.map((path) => ({ path, component: { template: '<div />' } })))],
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

const page = (component: any, routes: Routes = {}, props = {}) => () => {
  answerWith(routes);
  return { components: { Page: component }, setup: () => ({ props }), template: '<Page v-bind="props" />' };
};
const profilePage = (routes: Routes) => () => {
  localStorage.setItem('user', JSON.stringify(user));
  return page(ProfilePage, routes)();
};
const dialog = async () => within(await within(document.body).findByRole('dialog'));

export const Landing: StoryObj = {
  render: page(LandingPage),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    expect(canvas.getByRole('link', { name: 'Create account' })).toHaveAttribute('href', expect.stringContaining('/register'));
    setLocale('pt');
    await canvas.findByRole('heading', { name: 'Cada jogo é um cartão de memória' });
    setLocale('en');
  },
};

export const SignIn: StoryObj = {
  render: page(LoginPage, { 'post /User/login': { status: 401, data: 'Something went wrong' } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const submit = canvas.getByRole('button', { name: 'Sign in' });
    await userEvent.click(submit);
    await canvas.findByText('Enter a valid email, like name@example.com.');
    const email = canvas.getByLabelText('Email');
    await waitFor(() => expect(email).toHaveFocus());

    await userEvent.type(email, 'a');
    await waitFor(() => expect(canvas.queryByText('Enter a valid email, like name@example.com.')).toBeNull());
    await userEvent.type(email, 'na@example.com');
    await userEvent.type(canvas.getByLabelText('Password'), 'wrong-password');
    await userEvent.click(submit);
    await canvas.findByText('The email or the password is not right.');
  },
};

export const Register: StoryObj = {
  render: page(RegisterPage, { 'post /User': { status: 400 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const submit = canvas.getByRole('button', { name: 'Create account' });
    await userEvent.click(submit);
    await canvas.findByText('You need to accept the policy to create an account.');
    expect(canvas.getAllByText('Fill in this field.')).toHaveLength(2);

    await userEvent.type(canvas.getByLabelText('First name'), 'Ana');
    await userEvent.type(canvas.getByLabelText('Last name'), 'Silva');
    await userEvent.type(canvas.getByLabelText('Email'), 'ana@example.com');
    await userEvent.type(canvas.getByLabelText('Password'), 'long-password-1');
    await canvas.findByText('Strong');
    await userEvent.click(canvas.getByLabelText('I have read and accept the privacy policy'));
    await userEvent.click(submit);
    await canvas.findByText(/This email may already have one/);
    expect(requests[0].body).toEqual({ firstName: 'Ana', lastName: 'Silva', email: 'ana@example.com', password: 'long-password-1' });
  },
};

export const RequestCode: StoryObj = {
  render: page(RequestCodePage, { 'post /User/request-account-recovery': { data: true } }, { kind: 'account' }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.type(canvas.getByLabelText('Email'), 'ana@example.com');
    await userEvent.click(canvas.getByRole('button', { name: 'Send code' }));
    await waitFor(() => expect(sessionStorage.getItem('accountRecoveryEmail')).toBe('ana@example.com'));
  },
};

export const ResetPassword: StoryObj = {
  render: () => {
    sessionStorage.setItem('passwordRecoveryEmail', 'ana@example.com');
    return page(UseCodePage, { 'post /User/reset-password': { status: 400 } }, { kind: 'password' })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.type(canvas.getByLabelText('Code'), '123456');
    await userEvent.type(canvas.getByLabelText('New password'), 'long-password-1');
    await userEvent.type(canvas.getByLabelText('Repeat the password'), 'other');
    await userEvent.click(canvas.getByRole('button', { name: 'Save password' }));
    await canvas.findByText('The passwords are not the same.');
    const repeat = canvas.getByLabelText('Repeat the password');
    await userEvent.clear(repeat);
    await userEvent.type(repeat, 'long-password-1');
    await userEvent.click(canvas.getByRole('button', { name: 'Save password' }));
    await canvas.findByText('The code is not right or has expired.');
    expect(requests[0].body).toEqual({ email: 'ana@example.com', resetCode: '123456', newPassword: 'long-password-1' });
  },
};

export const CodeWithoutEmail: StoryObj = {
  render: page(UseCodePage, {}, { kind: 'password' }),
  play: async ({ canvasElement }) => { await within(canvasElement).findByText('Ask for a code to your email first.'); },
};

export const Profile: StoryObj = {
  render: profilePage(profile),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: 'Recent achievements' });
    await canvas.findByText('2 MB of 1 GB used');
    await canvas.findByText('Shelf');
    expect(canvas.queryByText('RPG')).toBeNull();
    expect(canvas.getByRole('heading', { name: 'Ana Silva', level: 1 })).toBeInTheDocument();
  },
};

export const ProfilePartFails: StoryObj = {
  render: profilePage({ ...profile, 'get /library/storage': { status: 500 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('alert');
    await canvas.findByRole('heading', { name: 'Recent achievements' });
  },
};

export const EditAccount: StoryObj = {
  render: profilePage({
    ...profile,
    'put /User/9': (request) => ({ data: { ...user, ...request.body } }),
    'post /User/9/password': { status: 401 },
    'post /User/9/email/request': { data: true },
    'post /User/9/deactivate': { status: 401 },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Account' }));
    const firstName = await canvas.findByLabelText('First name');
    expect(firstName).toHaveValue('Ana');
    expect(canvas.queryByLabelText('Gender')).toBeNull();
    await userEvent.clear(firstName);
    await userEvent.type(firstName, 'Rita');
    await userEvent.click(canvas.getByRole('button', { name: 'Save details' }));
    await canvas.findByRole('heading', { name: 'Rita Silva' });

    const password = within(canvas.getByRole('region', { name: 'Password' }));
    await userEvent.type(password.getByLabelText('Current password'), 'wrong');
    await userEvent.type(password.getByLabelText('New password'), 'long-password-1');
    await userEvent.click(password.getByRole('button', { name: 'Change password' }));
    await password.findByText('The current password is not right.');

    const email = within(canvas.getByRole('region', { name: 'Email' }));
    await userEvent.type(email.getByLabelText('New email'), 'rita@example.com');
    await userEvent.type(email.getByLabelText('Current password'), 'right');
    await userEvent.click(email.getByRole('button', { name: 'Send code' }));
    await email.findByText(/We sent a code to rita@example.com/);
    await userEvent.click(email.getByRole('button', { name: 'Confirm email' }));
    await email.findByText('The code has 6 characters.');

    await userEvent.click(canvas.getByRole('button', { name: 'Deactivate account' }));
    const ask = await dialog();
    await userEvent.click(ask.getByRole('button', { name: 'Deactivate account' }));
    await ask.findByText('Enter your password.');
    expect(requests.some(({ url }) => url.endsWith('/deactivate'))).toBe(false);
    await userEvent.type(ask.getByLabelText('Current password'), 'wrong');
    await userEvent.click(ask.getByRole('button', { name: 'Deactivate account' }));
    await ask.findByText('The current password is not right.');
  },
};

export const Steam: StoryObj = {
  render: () => {
    let isLinked = true;
    return profilePage({
      ...profile,
      'get /steam': () => ({ data: { isAvailable: true, isLinked, syncedAt: isLinked ? new Date().toISOString() : null } }),
      'post /steam/sync': { status: 503, data: { code: 'steam_unavailable' } },
      'post /steam/link': { status: 503, data: { code: 'steam_unavailable' } },
      'delete /steam': () => { isLinked = false; return { status: 204 }; },
    })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Account' }));
    const steam = within(await canvas.findByRole('region', { name: 'Steam' }));
    await steam.findByText(/Hours read: today/);
    await userEvent.click(steam.getByRole('button', { name: 'Update now' }));
    await steam.findByText('Steam did not answer. Your hours stayed as they were.');

    await userEvent.click(steam.getByRole('button', { name: 'Disconnect Steam' }));
    const ask = await dialog();
    ask.getByText(/The hours and achievements that came from Steam are deleted/);
    await userEvent.click(ask.getByRole('button', { name: 'Disconnect Steam' }));
    await steam.findByRole('button', { name: 'Connect Steam' });
  },
};

export const SteamIsOff: StoryObj = {
  render: profilePage({ ...profile, 'get /steam': { data: { isAvailable: false, isLinked: false, syncedAt: null } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Account' }));
    await canvas.findByRole('region', { name: 'Linked accounts' });
    await waitFor(() => expect(requests.some(({ url }) => url === '/steam')).toBe(true));
    expect(canvas.queryByRole('region', { name: 'Steam' })).toBeNull();
  },
};

export const SteamConnected: StoryObj = {
  render: page(SteamLinkPage, { 'post /steam/link/confirm': { status: 204 }, 'post /steam/sync': { data: { updated: 3 } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: 'Steam connected' });
    await canvas.findByText(/3 games with Steam hours/);
  },
};

export const SteamNotConfirmed: StoryObj = {
  render: page(SteamLinkPage, { 'post /steam/link/confirm': { status: 400, data: { code: 'steam_link_invalid' } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('heading', { name: 'Steam was not connected' });
    await canvas.findByText(/Start the connection again/);
    expect(requests).toHaveLength(1);
  },
};

export const SteamRecentAchievement: StoryObj = {
  render: profilePage({
    ...profile,
    'get /library/achievements/recent': { data: [{ gameId: 5, gameTitle: 'Hades', achievement: {
      ...achievement, metric: 'steam', target: 1,
      steam: { name: { pt: 'Fuga', en: 'Escape' }, description: null, iconUrl: null, percent: 7, isHidden: true },
    } }] },
  }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('Escape');
    await canvas.findByText(/7% of players/);
    expect(canvas.queryByText(/steam:/)).toBeNull();
  },
};

export const SteamReadingPending: StoryObj = {
  render: () => {
    let reads = 0;
    return profilePage({
      ...profile,
      'get /steam': () => ({ data: { isAvailable: true, isLinked: true, syncedAt: new Date().toISOString(), pendingGames: ++reads === 1 ? 3 : 0 } }),
    })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('tab', { name: 'Account' }));
    const steam = within(await canvas.findByRole('region', { name: 'Steam' }));
    await steam.findByText('3 games waiting for their achievements to be read.');
    steam.getByText(/achievements are read in the background/);
    const asked = () => requests.filter(({ url }) => url === '/steam').length;
    // Asks again while games wait, and once more after none does.
    await waitFor(() => expect(asked()).toBe(3), { timeout: 12_000 });
    expect(steam.queryByText(/waiting for their achievements/)).toBeNull();
  },
};

let timers: ReturnType<typeof fakeTimers>;
const section = reactive({ isOpen: true });
/** Games keep waiting for as long as the page asks. */
const alwaysPending = () => {
  section.isOpen = true;
  timers = fakeTimers();
  answerWith({ 'get /steam': { data: { isAvailable: true, isLinked: true, syncedAt: null, pendingGames: 1 } } });
  return { components: { SteamSection }, setup: () => ({ section }), template: '<SteamSection v-if="section.isOpen" />' };
};
const restoreTimers = () => () => timers?.restore();

export const SteamPollingStopsAfterTwoMinutes: StoryObj = {
  beforeEach: restoreTimers,
  render: alwaysPending,
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('1 game waiting for its achievements to be read.');
    let waited = 0;
    while (timers.delays().length && waited < 200_000) {
      expect(timers.delays()).toEqual([5000]);
      waited += 5000;
      await timers.run();
    }
    expect(waited).toBe(120_000);
    expect(requests).toHaveLength(25);
  },
};

export const SteamPollingStopsOnUnmount: StoryObj = {
  beforeEach: restoreTimers,
  render: alwaysPending,
  play: async ({ canvasElement }) => {
    await within(canvasElement).findByText('1 game waiting for its achievements to be read.');
    expect(timers.delays()).toEqual([5000]);
    section.isOpen = false;
    await waitFor(() => expect(timers.delays()).toEqual([]));
    expect(requests).toHaveLength(1);
  },
};

/** The first answer works and every one after it fails, until the story says otherwise. */
let isSteamDown = false;
const failingLater = () => {
  section.isOpen = true;
  isSteamDown = false;
  timers = fakeTimers();
  answerWith({
    'get /steam': () => (isSteamDown ? { status: 500 } : { data: { isAvailable: true, isLinked: true, syncedAt: null, pendingGames: 1 } }),
    'post /steam/sync': { data: { updated: 1 } },
  });
  return { components: { SteamSection }, setup: () => ({ section }), template: '<SteamSection v-if="section.isOpen" />' };
};

export const SteamAutomaticRefreshFailureKeepsData: StoryObj = {
  beforeEach: restoreTimers,
  render: failingLater,
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const waiting = '1 game waiting for its achievements to be read.';
    await canvas.findByText(waiting);
    isSteamDown = true;
    await timers.run();
    expect(canvas.queryByRole('alert')).toBeNull();
    canvas.getByText(waiting);
    expect(timers.delays()).toEqual([5000]);

    // It goes on after it works again.
    isSteamDown = false;
    await timers.run();
    expect(timers.delays()).toEqual([5000]);

    // Failures count in the same limit: the first visit and 24 more.
    isSteamDown = true;
    let turns = 0;
    while (timers.delays().length && turns++ < 40) await timers.run();
    expect(requests).toHaveLength(25);
    expect(canvas.queryByRole('alert')).toBeNull();
    canvas.getByText(waiting);

    // After an action the failure shows.
    await userEvent.click(canvas.getByRole('button', { name: 'Update now' }));
    await canvas.findByRole('alert');
    expect(timers.delays()).toEqual([]);

    // And also after trying again.
    await userEvent.click(canvas.getByRole('button', { name: 'Try again' }));
    await canvas.findByRole('alert');
    isSteamDown = false;
    await userEvent.click(canvas.getByRole('button', { name: 'Try again' }));
    await canvas.findByText(waiting);
    expect(canvas.queryByRole('alert')).toBeNull();
  },
};
