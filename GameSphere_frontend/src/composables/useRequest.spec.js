import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useRequest } from './useRequest';

const deferred = () => {
  let resolve; let reject;
  const promise = new Promise((ok, fail) => { resolve = ok; reject = fail; });
  return { promise, resolve, reject };
};

describe('useRequest', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('só mostra a espera depois de 300 ms', async () => {
    const wait = deferred();
    const request = useRequest(() => wait.promise);
    const run = request.run();

    expect(request.isPending.value).toBe(true);
    vi.advanceTimersByTime(299);
    expect(request.isSlow.value).toBe(false);
    vi.advanceTimersByTime(1);
    expect(request.isSlow.value).toBe(true);

    wait.resolve('ok');
    await run;
    expect(request.data.value).toBe('ok');
    expect(request.isPending.value).toBe(false);
    expect(request.isSlow.value).toBe(false);
  });

  it('ignora a resposta de um pedido antigo e cancela-o', async () => {
    const waits = [deferred(), deferred()];
    const signals = [];
    const request = useRequest((index, signal) => { signals.push(signal); return waits[index].promise; });
    const first = request.run(0);
    const second = request.run(1);

    expect(signals[0].aborted).toBe(true);
    waits[1].resolve('novo');
    await second;
    waits[0].resolve('antigo');
    await first;
    expect(request.data.value).toBe('novo');
  });

  it('mantém os dados anteriores quando um pedido falha', async () => {
    const answers = [Promise.resolve('dados'), Promise.reject(new Error('falhou'))];
    const request = useRequest((index) => answers[index]);
    await request.run(0);
    await request.run(1);

    expect(request.data.value).toBe('dados');
    expect(request.error.value.message).toBe('falhou');
  });

  it('cancelar não conta como erro', async () => {
    const wait = deferred();
    const request = useRequest(() => wait.promise);
    const run = request.run();
    request.cancel();
    wait.reject(new Error('canceled'));
    await run;

    expect(request.error.value).toBe(null);
    expect(request.isPending.value).toBe(false);
  });
});
