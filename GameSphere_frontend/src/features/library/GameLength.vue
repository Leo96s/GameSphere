<script setup lang="ts">
import { computed } from "vue"
import { formatHours, t } from "@/i18n"

export type Length = {
  storyMinutes: number | null; normalMinutes: number | null; completeMinutes: number | null
  isEndless: boolean; addOns: { name: string; minutes: number }[]
}
const props = defineProps<{ length: Length }>()

const times = computed(() => [
  { label: t("length.story"), minutes: props.length.storyMinutes },
  { label: t("length.normal"), minutes: props.length.normalMinutes },
  { label: t("length.complete"), minutes: props.length.completeMinutes },
].filter(({ minutes }) => minutes !== null))
</script>

<template>
  <section class="grid gap-3" aria-labelledby="game-length">
    <h2 id="game-length" class="text-xl font-extrabold">{{ t('length.title') }}</h2>
    <p v-if="length.isEndless">{{ t('length.endless') }}</p>
    <dl v-if="times.length" class="flex flex-wrap gap-x-10 gap-y-3">
      <div v-for="time in times" :key="time.label"><dt class="text-sm text-muted-foreground">{{ time.label }}</dt><dd class="text-xl font-extrabold">{{ formatHours(time.minutes) }}</dd></div>
    </dl>
    <template v-if="length.addOns.length">
      <h3 class="font-extrabold">{{ t('length.addOns') }}</h3>
      <ul class="divide-y rounded-lg border bg-card">
        <li v-for="addOn in length.addOns" :key="addOn.name" class="flex justify-between gap-4 px-4 py-2"><span class="min-w-0 wrap-anywhere">{{ addOn.name }}</span><span class="whitespace-nowrap">{{ formatHours(addOn.minutes) }}</span></li>
      </ul>
    </template>
    <p class="text-sm text-muted-foreground">{{ t('length.source') }}</p>
  </section>
</template>
