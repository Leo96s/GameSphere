// Holds the long waits of the page (3, 5 and 12 s), so that a story runs them without waiting.
const HELD = [3000, 5000, 12_000];

export const fakeTimers = () => {
  const { setTimeout: set, clearTimeout: clear } = window;
  const waiting = new Map<number, { delay: number; run: () => unknown }>();
  let last = 0;
  window.setTimeout = ((handler: any, delay?: number, ...args: any[]) => {
    if (!HELD.includes(delay!)) return set.call(window, handler, delay, ...args);
    last -= 1;
    waiting.set(last, { delay: delay!, run: () => handler(...args) });
    return last;
  }) as typeof window.setTimeout;
  window.clearTimeout = ((id?: number) => (waiting.delete(id!) ? undefined : clear.call(window, id))) as typeof window.clearTimeout;
  return {
    delays: () => [...waiting.values()].map(({ delay }) => delay),
    /** Runs what waits now, but not what that starts. */
    run: async () => {
      const due = [...waiting.values()];
      waiting.clear();
      await Promise.all(due.map(({ run }) => run()));
    },
    restore: () => Object.assign(window, { setTimeout: set, clearTimeout: clear }),
  };
};
