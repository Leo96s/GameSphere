import { beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('./api', () => ({ default: { get: vi.fn(), post: vi.fn(), delete: vi.fn() } }));

import api from './api';
import {
  approvePairing, clearPendingCode, deleteDevice, denyPairing, getPairing, listDevices,
  normalizeUserCode, pathAfterSignIn, readPendingCode, savePendingCode,
} from './deviceService';

const storage = new Map();
Object.defineProperty(globalThis, 'sessionStorage', {
  configurable: true,
  value: {
    getItem: (key) => storage.get(key) ?? null,
    removeItem: (key) => storage.delete(key),
    setItem: (key, value) => storage.set(key, value),
  },
});

describe('normalizeUserCode', () => {
  it.each(['BCDF-GHJK', 'bcdfghjk', ' bcdf ghjk '])('aceita %j', (value) => {
    expect(normalizeUserCode(value)).toBe('BCDF-GHJK');
  });

  it.each([null, undefined, '', 'BCDF-GHJ', 'BCDF-GHJKL', 'ABCD-EFGH', '../../users', 'BCDF-GHJ1'])('recusa %j', (value) => {
    expect(normalizeUserCode(value)).toBeNull();
  });
});

describe('pending code', () => {
  beforeEach(() => storage.clear());

  it('volta sempre a um caminho fixo enquanto há um código por usar', () => {
    expect(pathAfterSignIn()).toBe('/library');
    savePendingCode('BCDF-GHJK');
    expect(readPendingCode()).toBe('BCDF-GHJK');
    expect(pathAfterSignIn()).toBe('/profile/pc');
    clearPendingCode();
    expect(readPendingCode()).toBeNull();
    expect(pathAfterSignIn()).toBe('/library');
  });

  it('ignora um valor guardado que não é um código', () => {
    storage.set('pendingPcCode', 'https://example.com');
    expect(readPendingCode()).toBeNull();
    expect(pathAfterSignIn()).toBe('/library');
  });
});

describe('device API', () => {
  beforeEach(() => vi.clearAllMocks());

  it('consulta e decide um pedido pelo código', async () => {
    api.get.mockResolvedValue({ data: { name: 'Torre' } });
    await expect(getPairing('BCDF-GHJK')).resolves.toEqual({ name: 'Torre' });
    await approvePairing('BCDF-GHJK');
    await denyPairing('BCDF-GHJK');
    expect(api.get.mock.calls[0][0]).toBe('/devices/pairings/BCDF-GHJK');
    expect(api.post.mock.calls.map(([url]) => url))
      .toEqual(['/devices/pairings/BCDF-GHJK/approve', '/devices/pairings/BCDF-GHJK/deny']);
  });

  it('lista e desliga PCs', async () => {
    api.get.mockResolvedValue({ data: [] });
    await expect(listDevices()).resolves.toEqual([]);
    await deleteDevice(3);
    expect(api.get.mock.calls[0][0]).toBe('/devices');
    expect(api.delete.mock.calls[0][0]).toBe('/devices/3');
  });
});
