import { renderToString } from '@vue/server-renderer';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { createSSRApp, h, ref } from 'vue';
import { setLocale } from '@/i18n';
import AppHeader from '@/layout/AppHeader.vue';
import { metricName } from '@/features/library/achievements';
import { uploadSave } from '@/services/libraryService';
import UnreadSavesPage from './UnreadSavesPage.vue';

const state = vi.hoisted(() => ({ user: null, page: null, posts: [] }));
vi.mock('@/services/authService', async (original) => ({
  ...(await original()), getCurrentUser: () => state.user, logout: () => {},
}));
vi.mock('@/services/api', () => ({ default: { post: async (url, body) => { state.posts.push(body); return { data: {} }; }, get: async () => ({ data: {} }) } }));
vi.mock('@/composables/useRequest', () => ({
  useRequest: () => ({ data: ref(state.page), error: ref(null), isSlow: ref(false), run: () => {}, cancel: () => {} }),
}));
vi.mock('vue-router', async (original) => ({
  ...(await original()), useRouter: () => ({ push: () => {} }), useRoute: () => ({ path: '/' }),
}));

const render = (component) => {
  const app = createSSRApp({ render: () => h(component) });
  app.component('RouterLink', { props: ['to'], render() { return h('a', { href: this.to }, this.$slots.default?.()); } });
  return renderToString(app);
};

describe('lista do dono e envio (contrato do PR 8B)', () => {
  beforeEach(() => { setLocale('pt'); state.posts.length = 0; });

  it('só a conta Admin vê a ligação no menu', async () => {
    state.user = { role: 1, firstName: 'Ana' };
    expect(await render(AppHeader)).toContain('/admin/unread-saves');
    state.user = { role: 0, firstName: 'Rui' };
    expect(await render(AppHeader)).not.toContain('/admin/unread-saves');
    state.user = null;
    expect(await render(AppHeader)).not.toContain('/admin/unread-saves');
  });

  it('mostra uma linha por jogo, o motivo por palavras e "Jogo sem catálogo"', async () => {
    const row = (catalogGameId, name, reason) => ({ catalogGameId, name, reason, saves: 2, averageBytes: 2048, lastAt: '2020-01-02T00:00:00Z' });
    state.page = {
      items: [row(null, null, 'unknown'), row(7, 'Invented', 'encrypted'), row(8, 'Other', 'nothing'), row(9, 'Third', 'limit')],
      page: 1, pageSize: 20, total: 4,
    };
    const html = await render(UnreadSavesPage);
    expect(html).toContain('Jogo sem catálogo');
    expect(html).not.toMatch(/unread\.|>\s*(unknown|encrypted|nothing|limit)\s*</);
    expect((html.match(/<th scope="row"/g) ?? []).length).toBe(4);
  });

  it('o envio leva a data do ficheiro, e nada quando não há', async () => {
    await uploadSave(1, new File(['a'], 'a.sav', { lastModified: Date.UTC(2020, 0, 2, 3, 4, 5) }));
    await uploadSave(1, new File(['a'], 'a.sav', { lastModified: 0 }));
    expect(state.posts[0].get('modifiedAt')).toBe('2020-01-02T03:04:05.000Z');
    expect(state.posts[1].has('modifiedAt')).toBe(false);
  });

  it('uma medida desconhecida tem um nome genérico', () => {
    for (const metric of ['brandNew', 'auto:brandNew:things']) expect(metricName(metric)).not.toContain('brandNew');
  });
});
