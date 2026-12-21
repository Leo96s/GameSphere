<script setup lang="ts">
import { computed } from "vue"
import { Notice } from "@/components/ui/notice"
import { formatDate, locale, t } from "@/i18n"
import { POLICY, UPDATED_AT } from "./policy"

/** The contact comes from the configuration of each site, so it is never in the repository. */
const props = withDefaults(defineProps<{ owner?: string; email?: string }>(), {
  owner: import.meta.env.VITE_PRIVACY_OWNER,
  email: import.meta.env.VITE_PRIVACY_EMAIL,
})
const hasContact = computed(() => Boolean(props.owner && props.email))
const sections = computed(() => POLICY[locale.value as keyof typeof POLICY])
</script>

<template>
  <article class="mx-auto w-full max-w-[1200px] px-4 py-8 sm:px-8 sm:py-12">
    <h1 class="text-4xl font-black sm:text-5xl">{{ t('privacy.title') }}</h1>
    <p class="mt-2 text-muted-foreground">{{ t('privacy.updated', { date: formatDate(UPDATED_AT) }) }}</p>

    <div class="mt-8 divide-y">
      <section class="grid gap-3 py-8 md:grid-cols-[1fr_2fr] md:gap-12">
        <h2 class="text-xl font-extrabold">{{ t('privacy.owner') }}</h2>
        <p v-if="hasContact">{{ t('privacy.contact', { owner }) }} <a :href="`mailto:${email}`" class="underline underline-offset-3">{{ email }}</a></p>
        <Notice v-else variant="warning">{{ t('privacy.noContact') }}</Notice>
      </section>
      <section v-for="section in sections" :key="section.title" class="grid gap-3 py-8 md:grid-cols-[1fr_2fr] md:gap-12">
        <h2 class="text-xl font-extrabold">{{ section.title }}</h2>
        <div class="grid max-w-prose gap-4">
          <p v-for="paragraph in section.text" :key="paragraph">{{ paragraph }}</p>
          <dl v-if="section.items" class="grid gap-4">
            <div v-for="item in section.items" :key="item.name">
              <dt class="font-extrabold">{{ item.name }}</dt>
              <dd class="text-muted-foreground">{{ item.text }}</dd>
            </div>
          </dl>
        </div>
      </section>
    </div>
  </article>
</template>
