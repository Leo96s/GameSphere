import { readFileSync } from 'node:fs';
import { describe, expect, it, vi } from 'vitest';

const read = (path) => readFileSync(new URL(path, import.meta.url), 'utf8');

// Run as the page runs it: a plain script, which only finds `fetch`.
const run = (fetch) => new Function('fetch', read('../public/warm-up.js'))(fetch);

describe('the script that wakes the server', () => {
  it('asks once, at the address of the API on the same origin, without credentials', () => {
    const fetch = vi.fn().mockResolvedValue({ status: 204 });

    run(fetch);

    expect(fetch).toHaveBeenCalledExactlyOnceWith('/api/warm-up', { credentials: 'omit', cache: 'no-store' });
  });

  it('ignores a failure', async () => {
    const failed = Promise.reject(new TypeError('offline'));
    const handled = vi.spyOn(failed, 'catch');

    expect(() => run(() => failed)).not.toThrow();

    expect(handled).toHaveBeenCalledOnce();
    await expect(handled.mock.results[0].value).resolves.toBeUndefined();
  });

  it('is the first thing of the head after the charset, and does not block the page', () => {
    const head = read('../index.html').match(/<head>([\s\S]*?)<\/head>/)[1].replace(/<!--[\s\S]*?-->/g, '');

    expect(head.trim()).toMatch(/^<meta charset="UTF-8"\s*\/?>\s*<script src="\/warm-up\.js" async><\/script>/);
  });
});
