import { beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('./api', () => ({ default: { get: vi.fn(), post: vi.fn(), defaults: {} } }));

import api from './api';
import { listAllGames, sendMessage } from './contactService';

describe('contactService', () => {
  beforeEach(() => vi.clearAllMocks());

  it('envia a mensagem com um prazo de 60 s', async () => {
    const message = { subject: 'bug', message: 'A message long enough', includeSave: false };
    await sendMessage(message);
    expect(api.post).toHaveBeenCalledWith('/contact', message, { timeout: 60_000 });
  });

  it('lê todas as páginas da biblioteca', async () => {
    api.get.mockImplementation(async (url, { params }) => ({ data: { items: [{ id: params.page }], total: 2 } }));
    expect(await listAllGames()).toEqual([{ id: 1 }, { id: 2 }]);
    expect(api.get).toHaveBeenCalledTimes(2);
  });
});
