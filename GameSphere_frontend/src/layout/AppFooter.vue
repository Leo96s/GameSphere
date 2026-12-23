<template>
  <footer class="mt-auto border-t text-sm text-muted-foreground">
    <div class="mx-auto flex max-w-[1200px] flex-wrap justify-between gap-x-8 gap-y-3 px-4 py-6 sm:px-8">
      <p class="max-w-[62ch]">{{ t('footer.about') }}</p>
      <!-- Required by the terms of the catalogue: visible, fixed, with a link. -->
      <p>{{ t('footer.credit') }} <a href="https://www.igdb.com" rel="noopener" class="text-foreground underline underline-offset-3">IGDB.com</a></p>
      <p v-if="isSignedIn"><router-link to="/contact" class="text-foreground underline underline-offset-3">{{ t('contact.title') }}</router-link></p>
      <p><router-link to="/privacy" class="text-foreground underline underline-offset-3">{{ t('privacy.title') }}</router-link></p>
    </div>
  </footer>
</template>

<script setup>
import { onMounted, onUnmounted, ref } from 'vue';
import { t } from '@/i18n';
import { getCurrentUser } from '@/services/authService';

const isSignedIn = ref(Boolean(getCurrentUser()));
const refresh = () => { isSignedIn.value = Boolean(getCurrentUser()); };
// "storage" covers sign in and sign out in another tab.
const events = ['user-logged-in', 'user-logged-out', 'storage'];
onMounted(() => events.forEach((name) => window.addEventListener(name, refresh)));
onUnmounted(() => events.forEach((name) => window.removeEventListener(name, refresh)));
</script>
