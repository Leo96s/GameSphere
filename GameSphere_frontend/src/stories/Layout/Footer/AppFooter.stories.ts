import type { Meta, StoryObj } from '@storybook/vue3';
import { vueRouter } from 'storybook-vue3-router';
import { expect, waitFor, within } from 'storybook/test';
import AppFooter from '../../../layout/AppFooter.vue';

const meta: Meta<typeof AppFooter> = {
  title: 'Layout/Footer',
  component: AppFooter,
  decorators: [vueRouter(['/', '/privacy', '/contact'].map((path) => ({ path, component: { template: '<div />' } })))],
  parameters: {
    layout: 'fullscreen',
  },
};

export default meta;
type Story = StoryObj<typeof AppFooter>;

/**
 * Standard view of the footer.
 * Note: FontAwesome icons must be loaded in the project for social icons to appear.
 */
export const Default: Story = {
  render: () => ({
    components: { AppFooter },
    template: `
      <div class="min-h-screen flex flex-col">
        <div class="flex-grow p-10 bg-gray-100">
          <p class="text-gray-500">Page Content Area</p>
        </div>
        <AppFooter />
      </div>
    `,
  }),
};

export const ContactOnlyWhenSignedIn: Story = {
  beforeEach: () => () => localStorage.removeItem('user'),
  render: () => {
    localStorage.removeItem('user');
    return { components: { AppFooter }, template: '<AppFooter />' };
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    expect(canvas.queryByRole('link', { name: /Contact|Contacto/ })).toBeNull();
    localStorage.setItem('user', JSON.stringify({ id: 1 }));
    window.dispatchEvent(new Event('user-logged-in'));
    const link = await canvas.findByRole('link', { name: /Contact|Contacto/ });
    expect(link).toHaveAttribute('href', expect.stringContaining('/contact'));
  },
};

export const ContactLinkLeavesOnSignOut: Story = {
  beforeEach: () => () => localStorage.removeItem('user'),
  render: () => {
    localStorage.setItem('user', JSON.stringify({ id: 1 }));
    return { components: { AppFooter }, template: '<AppFooter />' };
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    await canvas.findByRole('link', { name: /Contact|Contacto/ });
    localStorage.removeItem('user');
    window.dispatchEvent(new Event('user-logged-out'));
    await waitFor(() => expect(canvas.queryByRole('link', { name: /Contact|Contacto/ })).toBeNull());
  },
};
