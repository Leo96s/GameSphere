import type { Meta, StoryObj } from '@storybook/vue3';
import { expect, fireEvent, userEvent, waitFor, within } from 'storybook/test';
import AchievementsTab from '@/features/library/AchievementsTab.vue';
import { setLocale } from '@/i18n';

const item = (id: number, state: string, extra: object = {}) => ({
  id, metric: 'rl:goals', tier: id, target: 25 * id, progress: state === 'done' ? 25 * id : state === 'inProgress' ? 12 * id : 0,
  state, difficulty: ['easy', 'medium', 'hard', 'epic', 'legendary', 'unique'][id % 6], xp: 100,
  earnedAt: state === 'done' ? `2026-12-${String(1 + (id % 28)).padStart(2, '0')}T21:40:00` : null, position: id, positions: 40, ...extra,
});
const official = (id: number, state: string, steam: object = {}) => item(id, state, {
  metric: 'steam', target: 1, progress: state === 'done' ? 1 : 0, position: 1, positions: 1,
  steam: { name: { pt: 'Sem tocar no chão', en: 'Off the Ground' }, description: { pt: 'Marca no ar', en: 'Score in the air' }, iconUrl: null, percent: 1.8, isHidden: false, ...steam },
});
const items = [
  ...Array.from({ length: 14 }, (_, index) => item(index + 1, 'done')),
  item(15, 'inProgress'), item(16, 'locked'),
  official(17, 'done', { iconUrl: '/missing-image.jpg' }), official(18, 'locked', { name: null, description: null, isHidden: true }),
];

const meta: Meta = {
  title: 'Features/Achievements',
  parameters: { layout: 'fullscreen' },
  beforeEach: () => { setLocale('en'); },
};
export default meta;

const list = (props: object) => () => ({
  components: { AchievementsTab }, setup: () => ({ props }), template: '<div style="padding: 1rem"><AchievementsTab v-bind="props" /></div>',
});

export const Ideal: StoryObj = {
  render: list({ items, reader: 'minecraft' }),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    canvas.getByRole('heading', { name: '15 of 18 (83%) achievements earned' });
    const earned = () => within(canvas.getByRole('list', { name: /^Unlocked/ }));
    expect(earned().getAllByRole('listitem')).toHaveLength(12);
    await userEvent.click(canvas.getByRole('button', { name: 'Show all 15' }));
    expect(earned().getAllByRole('listitem')).toHaveLength(15);
    await waitFor(() => expect(earned().getAllByRole('listitem')[12]).toHaveFocus());

    await userEvent.click(canvas.getByRole('button', { name: 'In progress 1' }));
    expect(canvas.getAllByRole('listitem')).toHaveLength(1);
    expect(canvas.queryByText('1 hidden achievement remaining')).toBeNull();
    await userEvent.click(canvas.getByRole('button', { name: 'Locked 2' }));
    canvas.getByText('1 hidden achievement remaining');
    await userEvent.click(canvas.getByRole('button', { name: '+10, see all unlocked' }));
    expect(canvas.getByRole('button', { name: 'Completed 15' })).toHaveAttribute('aria-pressed', 'true');
  },
};

export const ImageFails: StoryObj = {
  render: list({ items: [official(1, 'done', { iconUrl: '/missing-image.jpg' })], reader: null }),
  play: async ({ canvasElement }) => {
    const icon = () => canvasElement.querySelector('li .ic')!;
    const image = icon().querySelector('img');
    if (image) await fireEvent.error(image);
    await waitFor(() => expect(icon().querySelector('img')).toBeNull());
    const symbol = icon().querySelector('svg')!.getBoundingClientRect();
    expect(symbol.width).toBe(64);
    expect(symbol.height).toBe(64);
  },
};

export const Narrow: StoryObj = {
  render: () => ({ components: { AchievementsTab }, setup: () => ({ items }), template: '<div style="width: 480px"><AchievementsTab :items="items" reader="minecraft" /></div>' }),
  play: async ({ canvasElement }) => {
    const panel = canvasElement.querySelector('.ach')!;
    expect(panel.scrollWidth).toBeLessThanOrEqual(panel.clientWidth);
  },
};

export const Empty: StoryObj = { render: list({ items: [], reader: null }) };
export const Loading: StoryObj = { render: list({ items: null, reader: null }) };
export const Failed: StoryObj = { render: list({ items: null, reader: null, error: new Error('down') }) };
export const Offline: StoryObj = { render: list({ items, reader: null, error: { code: 'ERR_NETWORK' }, readAt: new Date(2026, 11, 31, 21, 52) }) };
