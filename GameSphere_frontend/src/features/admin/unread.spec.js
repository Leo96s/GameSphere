import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { markUnreadSeen } from '@/services/libraryService';
import { useSeen } from './unread';

vi.mock('@/services/libraryService', () => ({ markUnreadSeen: vi.fn() }));

const listOf = (...pages) => {
  const data = ref({ items: [{}] });
  return { data, run: vi.fn(async () => { data.value = pages.shift(); }) };
};
const row = { id: 'abc', reason: 'unknown' };

describe('página dos saves por ler: já vi', () => {
  beforeEach(() => vi.mocked(markUnreadSeen).mockReset());

  it('volta uma página quando a atual fica vazia', async () => {
    const page = ref(2);
    const list = listOf({ items: [] }, { items: [{}] });

    await useSeen(list, page).seen(row);

    expect(markUnreadSeen).toHaveBeenCalledWith('abc', 'unknown');
    expect(page.value).toBe(1);
    expect(list.run).toHaveBeenCalledTimes(2);
  });

  it('diz que falhou e deixa tentar outra vez', async () => {
    vi.mocked(markUnreadSeen).mockRejectedValueOnce(new Error('down'));
    const list = listOf({ items: [{}] });
    const { failed, seen } = useSeen(list, ref(1));

    await seen(row);
    expect(failed.value).toBe(true);
    expect(list.run).not.toHaveBeenCalled();

    await seen(row);
    expect(failed.value).toBe(false);
    expect(list.run).toHaveBeenCalledTimes(1);
  });
});
