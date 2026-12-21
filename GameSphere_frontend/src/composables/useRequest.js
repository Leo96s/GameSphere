import { ref, shallowRef } from 'vue';

// A faster answer never shows a loading state, which would only flicker.
const SLOW_AFTER = 300;

/**
 * State of one remote read. A new run cancels the previous one, and the last good data stays
 * available while a new answer is on its way or after a failure.
 * @param {(...args: any[]) => Promise<any>} load Receives the arguments of run() and an AbortSignal.
 */
export function useRequest(load) {
  const data = shallowRef(null);
  const error = shallowRef(null);
  const isPending = ref(false);
  const isSlow = ref(false);
  let current = null;
  let timer;

  const finish = () => {
    clearTimeout(timer);
    isPending.value = false;
    isSlow.value = false;
    current = null;
  };

  const cancel = () => {
    current?.abort();
    finish();
  };

  const run = async (...args) => {
    cancel();
    const controller = new AbortController();
    current = controller;
    isPending.value = true;
    timer = setTimeout(() => { isSlow.value = true; }, SLOW_AFTER);
    try {
      const answer = await load(...args, controller.signal);
      if (current !== controller) return;
      data.value = answer;
      error.value = null;
      finish();
    } catch (failure) {
      if (current !== controller) return;
      error.value = failure;
      finish();
    }
  };

  return { data, error, isPending, isSlow, run, cancel };
}
