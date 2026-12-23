import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import ContactPage from '@/features/contact/ContactPage.vue';
import { setLocale } from '@/i18n';
import api from '@/services/api';
import { answerWith, requests, type Request, type Routes } from '../apiMock';

const game = { id: 5, title: 'Minecraft' };
const save = { id: 12, version: 2, fileName: 'stats.json', sizeBytes: 51_200, uploadedAt: '2026-12-01T10:00:00Z', reader: null };
const loaded: Routes = {
  'get /library': { data: { items: [game], total: 1 } },
  'get /library/5/saves': { data: [save] },
  'post /contact': { status: 204 },
};

const router = (initialRoute = '/contact') => vueRouter(
  [
    { path: '/contact', component: { template: '<div />' } },
    { path: '/library/add', component: { template: '<div />' } },
  ],
  { initialRoute },
);

const meta: Meta = {
  title: 'Views/Contact',
  parameters: { layout: 'fullscreen' },
  beforeEach: () => {
    const { adapter, baseURL } = api.defaults;
    setLocale('en');
    return () => Object.assign(api.defaults, { adapter, baseURL });
  },
};
export default meta;

const page = (routes: Routes) => () => {
  answerWith(routes);
  return { components: { ContactPage }, template: '<ContactPage />' };
};
const sent = () => requests.filter(({ method }) => method === 'post').map(({ body }: Request) => body);
const fill = async (canvas: ReturnType<typeof within>, text = 'The reader does not open it.') =>
  userEvent.type(canvas.getByRole('textbox', { name: 'Message' }), text);
const send = (canvas: ReturnType<typeof within>) => userEvent.click(canvas.getByRole('button', { name: 'Send message' }));

export const Suggestion: StoryObj = {
  decorators: [router()],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(canvas.getByRole('radio', { name: 'Suggestion' }));
    expect(canvas.queryByRole('combobox', { name: 'Game' })).toBeNull();
    await fill(canvas);
    await send(canvas);
    const notice = await canvas.findByText(/Message sent/);
    await waitFor(() => expect(document.activeElement).toContainElement(notice));
    expect(sent()).toEqual([{ subject: 'suggestion', message: 'The reader does not open it.', includeSave: false }]);
    await userEvent.click(canvas.getByRole('button', { name: 'Write another message' }));
    expect(canvas.getByRole('textbox', { name: 'Message' })).toHaveValue('');
  },
};

export const FieldErrors: StoryObj = {
  decorators: [router()],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await fill(canvas, 'short');
    await send(canvas);
    const select = canvas.getByRole('combobox', { name: 'Game' });
    await waitFor(() => expect(select).toHaveFocus());
    expect(select).toHaveAccessibleDescription('Choose the game.');
    expect(canvas.getByRole('textbox', { name: 'Message' })).toHaveAccessibleDescription(/Write between 10 and 2000 characters\./);
    expect(sent()).toEqual([]);
  },
};

export const FromASave: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const consent = await canvas.findByRole('checkbox', { name: /Do you allow us to add this save/ });
    expect(canvas.getByRole('radio', { name: 'A save that does not work' })).toBeChecked();
    expect(canvas.getByRole('combobox', { name: 'Game' })).toHaveValue('5');
    expect(canvas.getByRole('combobox', { name: 'Save version' })).toHaveValue('12');
    expect(consent).not.toBeChecked();
    expect(consent).toHaveAccessibleDescription(/stats\.json, 50 KB/);
    await fill(canvas);
    await userEvent.click(consent);
    await send(canvas);
    await canvas.findByText(/Message sent/);
    expect(sent()).toEqual([{ subject: 'save', gameId: 5, saveId: 12, message: 'The reader does not open it.', includeSave: true }]);
  },
};

export const SaveTooLarge: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page({ ...loaded, 'post /contact': ({ body }) => body.includeSave ? { status: 413, data: { code: 'contact_save_too_large' } } : { status: 204 } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await canvas.findByRole('checkbox'));
    await fill(canvas);
    await send(canvas);
    await canvas.findByText(/too large/);
    expect(canvas.getByRole('textbox', { name: 'Message' })).toHaveValue('The reader does not open it.');
    expect(sent()).toHaveLength(1);
    await userEvent.click(canvas.getByRole('button', { name: 'Send without the save' }));
    await canvas.findByText(/Message sent/);
    expect(sent()[1]).toMatchObject({ saveId: 12, includeSave: false });
  },
};

const failure = (status: number, code: string | undefined, text: RegExp): StoryObj => ({
  decorators: [router()],
  render: page({ ...loaded, 'post /contact': { status, data: { code } } }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(canvas.getByRole('radio', { name: 'Error' }));
    await fill(canvas);
    await send(canvas);
    const alert = await canvas.findByRole('alert');
    expect(alert).toHaveTextContent(/Your message was not sent/);
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(document.activeElement).toContainElement(alert));
    expect(canvas.getByRole('textbox', { name: 'Message' })).toHaveValue('The reader does not open it.');
  },
});

export const EmailFails: StoryObj = failure(503, 'contact_unavailable', /email service did not answer/);
export const DailyLimit: StoryObj = failure(429, 'contact_daily_limit', /limit of messages in 24 hours/);
export const MinuteLimit: StoryObj = failure(429, undefined, /Wait a minute/);

let release = () => {};
export const Sending: StoryObj = {
  decorators: [router()],
  render: page({ ...loaded, 'post /contact': () => new Promise((resolve) => { release = () => resolve({ status: 204 }); }) }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(canvas.getByRole('radio', { name: 'Error' }));
    await fill(canvas);
    await send(canvas);
    expect(await canvas.findByRole('button', { name: 'Sending' })).toBeDisabled();
    release();
    await canvas.findByText(/Message sent/);
  },
};

export const NarrowScreen: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: () => {
    answerWith(loaded);
    return { components: { ContactPage }, template: '<div style="width: 320px"><ContactPage /></div>' };
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const consent = await canvas.findByRole('checkbox');
    const box = canvasElement.querySelector<HTMLElement>('[style]')!;
    expect(box.scrollWidth).toBeLessThanOrEqual(320);
    expect(consent.closest('label')!.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    expect(canvas.getByRole('button', { name: 'Send message' }).getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
  },
};

const otherSave = { ...save, id: 13, version: 3 };
const twoSaves: Routes = { ...loaded, 'get /library/5/saves': { data: [otherSave, save] } };
const consentBox = (canvas: ReturnType<typeof within>) => canvas.findByRole('checkbox', { name: /Do you allow us to add this save/ });

export const PermissionResetsWithAnotherSave: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page(twoSaves),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await consentBox(canvas));
    const version = canvas.getByRole('combobox', { name: 'Save version' });
    await userEvent.selectOptions(version, '13');
    expect(await consentBox(canvas)).not.toBeChecked();
    await userEvent.selectOptions(version, '12');
    expect(await consentBox(canvas)).not.toBeChecked();
  },
};

export const PermissionResetsWithAnotherSubject: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await consentBox(canvas));
    await userEvent.click(canvas.getByRole('radio', { name: 'Error' }));
    await userEvent.click(canvas.getByRole('radio', { name: 'A save that does not work' }));
    expect(await consentBox(canvas)).not.toBeChecked();
  },
};

export const OtherSubjectSendsNoSave: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(await consentBox(canvas));
    await userEvent.click(canvas.getByRole('radio', { name: 'Error' }));
    await fill(canvas);
    await send(canvas);
    await canvas.findByText(/Message sent/);
    expect(sent()).toEqual([{ subject: 'bug', message: 'The reader does not open it.', includeSave: false }]);
  },
};

const notPrefilled = (route: string): StoryObj => ({
  decorators: [router(route)],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('option', { name: 'Minecraft' });
    const select = canvas.getByRole<HTMLSelectElement>('combobox', { name: 'Game' });
    expect(select.selectedOptions[0]).toHaveTextContent('Choose a game');
    expect(canvas.queryByRole('checkbox')).toBeNull();
    expect(requests.filter(({ url }) => url.includes('/saves'))).toEqual([]);
  },
});
export const UnknownGameInAddress: StoryObj = notPrefilled('/contact?game=999&save=12');
export const NonsenseInAddress: StoryObj = notPrefilled('/contact?game=abc&save=-1');

export const SaveOfAnotherGameInAddress: StoryObj = {
  decorators: [router('/contact?game=5&save=999')],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('combobox', { name: 'Save version' });
    expect(canvas.getByRole('combobox', { name: 'Game' })).toHaveValue('5');
    expect(canvas.queryByRole('checkbox')).toBeNull();
    await fill(canvas);
    await send(canvas);
    await canvas.findByText(/Message sent/);
    expect(sent()).toEqual([{ subject: 'save', gameId: 5, message: 'The reader does not open it.', includeSave: false }]);
  },
};

export const DoubleClickSendsOnce: StoryObj = {
  decorators: [router()],
  render: page({ ...loaded, 'post /contact': () => new Promise((resolve) => { release = () => resolve({ status: 204 }); }) }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(canvas.getByRole('radio', { name: 'Error' }));
    await fill(canvas);
    const form = canvasElement.querySelector('form')!;
    // Before the screen updates, so the disabled button cannot help.
    form.requestSubmit();
    form.requestSubmit();
    await canvas.findByRole('button', { name: 'Sending' });
    expect(sent()).toHaveLength(1);
    release();
    await canvas.findByText(/Message sent/);
    expect(sent()).toHaveLength(1);
  },
};

export const KeyboardOnly: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page(loaded),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const consent = await consentBox(canvas);
    canvas.getByRole('radio', { name: 'A save that does not work' }).focus();
    await userEvent.tab();
    expect(canvas.getByRole('combobox', { name: 'Game' })).toHaveFocus();
    await userEvent.tab();
    expect(canvas.getByRole('combobox', { name: 'Save version' })).toHaveFocus();
    await userEvent.tab();
    expect(consent).toHaveFocus();
    await userEvent.keyboard(' ');
    expect(consent).toBeChecked();
    await userEvent.tab();
    await userEvent.keyboard('The reader does not open it.');
    await userEvent.tab();
    expect(canvas.getByRole('link', { name: /Privacy/ })).toHaveFocus();
    await userEvent.tab();
    await userEvent.keyboard('{Enter}');
    await canvas.findByText(/Message sent/);
    expect(sent()).toMatchObject([{ includeSave: true }]);
  },
};

const long = 'W'.repeat(120);
const narrowInPortuguese: Routes = {
  'get /library': { data: { items: [{ id: 5, title: long }], total: 1 } },
  'get /library/5/saves': { data: [{ ...save, fileName: `${long}.sav` }] },
  'post /contact': ({ body }) => body.includeSave ? { status: 413, data: { code: 'contact_save_too_large' } } : { status: 503, data: { code: 'contact_unavailable' } },
};
const fits = (box: HTMLElement) => {
  const limit = box.getBoundingClientRect().right + 0.5;
  const outside = [...box.querySelectorAll<HTMLElement>('*:not(option)')]
    .filter((element) => element.getBoundingClientRect().right > limit)
    .map((element) => element.outerHTML.slice(0, 80));
  expect(outside).toEqual([]);
};

export const NarrowPortugueseWithLongNames: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: () => {
    setLocale('pt');
    answerWith(narrowInPortuguese);
    return { components: { ContactPage }, template: '<div data-narrow style="width: 320px"><ContactPage /></div>' };
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const box = canvasElement.querySelector<HTMLElement>('[data-narrow]')!;
    await userEvent.click(await canvas.findByRole('checkbox', { name: /Autorizas juntar este save/ }));
    await userEvent.type(canvas.getByRole('textbox', { name: 'Mensagem' }), 'O leitor não abre este save.');
    fits(box);
    await userEvent.click(canvas.getByRole('button', { name: 'Enviar mensagem' }));
    await canvas.findByText(/grande demais/);
    fits(box);
    await userEvent.click(canvas.getByRole('button', { name: 'Enviar sem o save' }));
    expect(await canvas.findByRole('alert')).toHaveTextContent('A mensagem não foi enviada. O serviço de email não respondeu.');
    expect(canvas.getByRole('textbox', { name: 'Mensagem' })).toHaveValue('O leitor não abre este save.');
    fits(box);
  },
};

const uncertain = (answer: Routes[string]): StoryObj => ({
  decorators: [router()],
  render: page({ ...loaded, 'post /contact': answer }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(canvas.getByRole('radio', { name: 'Error' }));
    await fill(canvas);
    await send(canvas);
    const alert = await canvas.findByRole('alert');
    expect(alert).toHaveTextContent('We could not confirm that it was sent. Your message may already be on its way.');
    expect(alert).not.toHaveTextContent(/was not sent/);
    expect(canvas.getByRole('textbox', { name: 'Message' })).toHaveValue('The reader does not open it.');
  },
});

export const NoAnswerFromTheServer: StoryObj = uncertain(() => { throw new Error('Network Error'); });
export const BadGateway: StoryObj = uncertain({ status: 502 });
export const GatewayTimeout: StoryObj = uncertain({ status: 504 });
export const EmailDeadline: StoryObj = uncertain({ status: 503, data: { code: 'contact_unconfirmed' } });
export const ServerBusy: StoryObj = failure(503, 'contact_busy', /sending other messages/);

let answerSaves = (_answer: { status?: number; data?: unknown }) => {};
const heldSaves: Routes = { ...loaded, 'get /library/5/saves': () => new Promise((resolve) => { answerSaves = resolve; }) };

export const SendWaitsForTheVersions: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page(heldSaves),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByText('Loading the versions');
    await fill(canvas);
    const button = canvas.getByRole('button', { name: 'Send message' });
    expect(button).toBeDisabled();
    canvasElement.querySelector('form')!.requestSubmit();
    expect(sent()).toEqual([]);
    answerSaves({ data: [save] });
    await waitFor(() => expect(button).toBeEnabled());
    expect(canvas.queryByText('Loading the versions')).toBeNull();
    await send(canvas);
    await canvas.findByText(/Message sent/);
    expect(sent()).toMatchObject([{ saveId: 12 }]);
  },
};

let savesDown = false;
export const RetryKeepsTheVersion: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: () => {
    savesDown = true;
    return page({ ...loaded, 'get /library/5/saves': () => savesDown ? { status: 500 } : { data: [otherSave, save] } })();
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    const retry = await canvas.findByRole('button', { name: 'Try again' });
    savesDown = false;
    await userEvent.click(retry);
    expect(await canvas.findByRole('combobox', { name: 'Save version' })).toHaveValue('12');
  },
};

let answerGames = () => {};
export const ChosenSubjectStays: StoryObj = {
  decorators: [router('/contact?game=5&save=12')],
  render: page({ ...loaded, 'get /library': () => new Promise((resolve) => { answerGames = () => resolve({ data: { items: [game], total: 1 } }); }) }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await userEvent.click(canvas.getByRole('radio', { name: 'Suggestion' }));
    await waitFor(() => expect(requests.some(({ url }) => url === '/library')).toBe(true));
    answerGames();
    await waitFor(() => expect(requests.some(({ url }) => url.includes('/saves'))).toBe(true));
    expect(canvas.getByRole('radio', { name: 'Suggestion' })).toBeChecked();
  },
};
