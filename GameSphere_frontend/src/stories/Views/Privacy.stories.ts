import type { Meta, StoryObj } from '@storybook/vue3';
import { expect, within } from 'storybook/test';
import { setLocale } from '@/i18n';
import { POLICY } from '@/views/Privacy/policy';
import PrivacyPage from '@/views/Privacy/PrivacyPage.vue';

const meta: Meta<typeof PrivacyPage> = { title: 'Views/Privacy', component: PrivacyPage, parameters: { layout: 'fullscreen' }, beforeEach: () => setLocale('en') };
export default meta;

export const WithContact: StoryObj<typeof PrivacyPage> = {
  args: { owner: 'Ana Silva', email: 'privacy@example.com' },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement);
    expect(canvas.getByRole('link', { name: 'privacy@example.com' })).toHaveAttribute('href', 'mailto:privacy@example.com');
    for (const { title } of POLICY.en) canvas.getByRole('heading', { name: title });
    // Both languages say the same: as many sections, paragraphs and items.
    const shape = (language: 'pt' | 'en') => POLICY[language].map(({ text, items }) => [text?.length, items?.length]);
    expect(shape('pt')).toEqual(shape('en'));
  },
};

export const WithoutContact: StoryObj<typeof PrivacyPage> = {
  args: { owner: '', email: '' },
  play: async ({ canvasElement }) => { await within(canvasElement).findByText(/This site has no contact yet/); },
};
