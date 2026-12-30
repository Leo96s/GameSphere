import { afterEach, describe, expect, it, vi } from 'vitest';
import api from './api';
import { setLocale } from '@/i18n';
import {
  coverSrc, errorMessage, listGames, searchCatalog, setStatus, uploadCover, uploadSave,
} from './libraryService';

const problem = (status, code) => ({ response: { status, data: { code } } });

describe('libraryService', () => {
  afterEach(() => vi.restoreAllMocks());

  it('não envia filtros vazios', async () => {
    const get = vi.spyOn(api, 'get').mockResolvedValue({ data: { items: [] } });

    await listGames({ search: '  ', status: 'all', genre: 'rpg', sort: 'hours', page: 2 });

    expect(get.mock.calls[0][0]).toBe('/library');
    expect(get.mock.calls[0][1].params).toEqual({ genre: 'rpg', sort: 'hours', page: 2, pageSize: 48 });
  });

  it('pesquisa no catálogo com um limite de espera curto', async () => {
    const get = vi.spyOn(api, 'get').mockResolvedValue({ data: [] });

    await searchCatalog('Dave');

    expect(get.mock.calls[0][1]).toMatchObject({ params: { title: 'Dave' }, timeout: 10000 });
  });

  it('envia o ficheiro com progresso e sem o limite curto', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} });
    const onProgress = vi.fn();
    const file = new File(['x'], 'game.sav');

    await uploadSave(7, file, { onProgress });

    const [url, body, config] = post.mock.calls[0];
    expect(url).toBe('/library/7/saves');
    expect(body.get('file').name).toBe('game.sav');
    expect(config.timeout).toBe(60000);
    config.onUploadProgress({ loaded: 5, total: 10 });
    expect(onProgress).toHaveBeenCalledWith(0.5);
  });

  it('envia a data do ficheiro com o save', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} });
    const file = new File(['x'], 'game.sav', { lastModified: Date.UTC(2020, 0, 2) });

    await uploadSave(7, file);

    expect(post.mock.calls[0][1].get('modifiedAt')).toBe('2020-01-02T00:00:00.000Z');
  });

  it('junta a base da API só à imagem do próprio utilizador', () => {
    expect(coverSrc({ hasOwnCover: true, coverUrl: '/library/7/cover/abc' })).toBe(`${api.defaults.baseURL}/library/7/cover/abc`);
    expect(coverSrc({ hasOwnCover: false, coverUrl: 'https://images.example/a.jpg' })).toBe('https://images.example/a.jpg');
    expect(coverSrc({ hasOwnCover: false, coverUrl: null })).toBe(null);
  });

  it('muda o estado e envia a imagem, cada um no seu endereço', async () => {
    const put = vi.spyOn(api, 'put').mockResolvedValue({ data: {} });

    await setStatus(7, 'archived');
    await uploadCover(7, new File(['x'], 'a.png'));

    expect(put.mock.calls[0].slice(0, 2)).toEqual(['/library/7/status', { status: 'archived' }]);
    expect(put.mock.calls[1][0]).toBe('/library/7/cover');
    expect(put.mock.calls[1][1].get('file').name).toBe('a.png');
  });

  it('traduz os erros sem mostrar detalhes técnicos', () => {
    setLocale('pt');
    expect(errorMessage(problem(409, 'title_taken'))).toBe('Já tens um jogo com este título.');
    expect(errorMessage(problem(500, 'desconhecido'))).toBe('Algo falhou do nosso lado. Tenta de novo.');
    expect(errorMessage(problem(401))).toContain('sessão');
    expect(errorMessage(problem(429))).toContain('Espera');
    expect(errorMessage(problem(413))).toContain('50 MB');
    expect(errorMessage({ code: 'ECONNABORTED' })).toContain('demorou');
    expect(errorMessage({ code: 'ERR_NETWORK' })).toContain('ligação');
  });
});
