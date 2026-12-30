<template>
  <header class="border-b bg-card">
    <a href="#main" class="sr-only focus:not-sr-only focus:absolute focus:left-4 focus:top-2 focus:z-50 focus:bg-card focus:px-4 focus:py-3">{{ t('nav.skip') }}</a>
    <div class="mx-auto flex max-w-[1200px] flex-wrap items-center gap-x-2 gap-y-1 sm:gap-x-4 px-4 py-2 sm:px-8">
      <router-link :to="user ? '/library' : '/'" class="flex min-h-11 items-center gap-2 font-black sm:text-lg [font-stretch:125%]">
        <svg viewBox="0 0 24 30" class="h-[30px] w-6" aria-hidden="true">
          <path fill="var(--primary)" d="M3 1h14l5 5v21a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V3a2 2 0 0 1 2-2z" />
          <path fill="var(--primary-edge)" d="M5 11h14v9H5zM6 1h8v5H6z" />
          <path fill="white" d="M5 23h3v3H5zM10 23h3v3h-3zM15 23h3v3h-3z" />
        </svg>
        GameSphere
      </router-link>

      <nav v-if="user" class="flex" :aria-label="t('nav.main')">
        <router-link
          v-for="page in ['library', 'medals']" :key="page" :to="`/${page}`"
          class="flex min-h-11 items-center rounded-t-md px-2 font-semibold sm:px-3 hover:bg-muted aria-[current=page]:shadow-[inset_0_-4px_0_var(--primary)]"
        >{{ t(`nav.${page}`) }}</router-link>
        <router-link
          v-if="user.role === 1" to="/admin/unread-saves"
          class="flex min-h-11 items-center rounded-t-md px-2 font-semibold sm:px-3 hover:bg-muted aria-[current=page]:shadow-[inset_0_-4px_0_var(--primary)]"
        >{{ t('nav.unread') }}</router-link>
      </nav>

      <div class="ml-auto flex items-center gap-1 sm:gap-2">
        <div role="group" :aria-label="t('nav.language')" class="flex">
          <button
            v-for="language in ['pt', 'en']" :key="language" type="button" :aria-pressed="locale === language"
            class="min-h-11 min-w-9 text-sm font-semibold text-muted-foreground aria-pressed:text-foreground aria-pressed:underline aria-pressed:decoration-3 aria-pressed:underline-offset-6"
            @click="setLocale(language)"
          >{{ language.toUpperCase() }}</button>
        </div>
        <Button variant="ghost" size="icon" class="size-11" :aria-label="themeLabel" :title="themeLabel" @click="toggleTheme">
          <SunIcon v-if="isDark" aria-hidden="true" /><MoonIcon v-else aria-hidden="true" />
        </Button>

        <template v-if="user">
          <Button as-child class="h-11 max-sm:w-11">
            <router-link to="/library/add" :aria-label="t('nav.addGame')">
              <PlusIcon aria-hidden="true" /><span class="max-sm:hidden">{{ t('nav.addGame') }}</span>
            </router-link>
          </Button>
          <DropdownMenu>
            <DropdownMenuTrigger class="flex min-h-11 items-center gap-1 rounded-md p-1 hover:bg-muted" :aria-label="t('nav.account')">
              <span class="grid size-9 place-items-center rounded-md bg-primary text-sm font-extrabold text-primary-foreground uppercase" aria-hidden="true">
                {{ user.firstName?.charAt(0) }}{{ user.lastName?.charAt(0) }}
              </span>
              <ChevronDownIcon class="size-4 max-sm:hidden" aria-hidden="true" />
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end" class="min-w-48">
              <DropdownMenuItem class="min-h-11" @select="router.push('/profile')"><UserIcon aria-hidden="true" />{{ t('nav.profile') }}</DropdownMenuItem>
              <DropdownMenuItem class="min-h-11" @select="handleLogout"><LogOutIcon aria-hidden="true" />{{ t('nav.signOut') }}</DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
        </template>
        <template v-else>
          <Button as-child variant="ghost" class="h-11"><router-link to="/login">{{ t('nav.signIn') }}</router-link></Button>
          <Button as-child variant="outline" class="h-11 max-sm:hidden"><router-link to="/register">{{ t('nav.signUp') }}</router-link></Button>
        </template>
      </div>
    </div>
  </header>
</template>

<script setup>
import { computed, onMounted, onUnmounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import { ChevronDownIcon, LogOutIcon, MoonIcon, PlusIcon, SunIcon, UserIcon } from 'lucide-vue-next';
import { Button } from '@/components/ui/button';
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from '@/components/ui/dropdown-menu';
import { useTheme } from '@/composables/useTheme';
import { locale, setLocale, t } from '@/i18n';
import { getCurrentUser, logout } from '@/services/authService';

const router = useRouter();
const { isDark, toggleTheme } = useTheme();
const themeLabel = computed(() => t(isDark.value ? 'nav.toLight' : 'nav.toDark'));

const user = ref(getCurrentUser());
const refreshUser = () => { user.value = getCurrentUser(); };
// "storage" covers sign in and sign out in another tab.
const events = ['user-logged-in', 'user-updated', 'user-logged-out', 'storage'];
onMounted(() => events.forEach((name) => window.addEventListener(name, refreshUser)));
onUnmounted(() => events.forEach((name) => window.removeEventListener(name, refreshUser)));

const handleLogout = () => {
  logout();
  router.push('/login');
};
</script>
