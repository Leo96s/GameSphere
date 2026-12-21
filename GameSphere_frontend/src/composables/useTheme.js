import { ref } from 'vue';

const storageKey = 'gamesphere-theme';
const system = typeof window === 'undefined' ? null : window.matchMedia?.('(prefers-color-scheme: dark)');
const stored = () => (typeof window === 'undefined' ? null : window.localStorage?.getItem(storageKey));

const isDark = ref(false);

const apply = () => {
  const choice = stored();
  isDark.value = choice ? choice === 'dark' : Boolean(system?.matches);
  document.documentElement.classList.toggle('dark', isDark.value);
};

/** Follows the system until the user chooses a theme. */
export const startTheme = () => {
  apply();
  system?.addEventListener('change', apply);
};

export const useTheme = () => ({
  isDark,
  toggleTheme: () => {
    window.localStorage.setItem(storageKey, isDark.value ? 'light' : 'dark');
    apply();
  },
});
