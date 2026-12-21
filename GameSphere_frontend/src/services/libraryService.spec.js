import { afterEach, describe, expect, it, vi } from 'vitest';
import api from './api';
import { setLocale } from '@/i18n';
import { errorMessage, listGames, searchCatalog, uploadSave } from './libraryService';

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
