<script setup lang="ts">
import { computed, ref } from "vue"
import { t } from "@/i18n"
import AchievementRow, { type Achievement } from "./AchievementRow.vue"
import { closestToDone, groupByMetric } from "./achievements"

const props = defineProps<{ items: Achievement[]; reader: string | null }>()

const filter = ref("all")
const filters = computed(() => ["all", "inProgress", "done", "locked"].map((value) => ({
  value, count: value === "all" ? props.items.length : props.items.filter(({ state }) => state === value).length,
})))
const groups = computed(() => groupByMetric(props.items.filter(({ state }) => filter.value === "all" || state === filter.value)))
const closest = computed(() => closestToDone(props.items))
</script>

<template>
  <div class="grid gap-6">
    <section v-if="closest.length" class="rounded-lg bg-muted px-5 py-4" aria-labelledby="closest">
      <h2 id="closest" class="text-xl font-extrabold">{{ t('game.closest') }}</h2>
      <ul class="grid gap-x-8 md:grid-cols-3"><AchievementRow v-for="item in closest" :key="item.id" :achievement="item" named /></ul>
    </section>

    <div class="flex flex-wrap items-center justify-between gap-3">
      <div role="group" :aria-label="t('game.filter')" class="flex flex-wrap gap-2">
        <button
          v-for="option in filters" :key="option.value" type="button" :aria-pressed="filter === option.value"
          class="min-h-11 rounded-md border border-input px-3 text-sm font-semibold aria-pressed:border-foreground aria-pressed:bg-foreground aria-pressed:text-background"
          @click="filter = option.value"
        >{{ t(`game.filters.${option.value}`) }} {{ option.count }}</button>
      </div>
      <p v-if="reader" class="text-sm text-muted-foreground">{{ t('game.source', { source: t(`readers.${reader}`) }) }}</p>
    </div>

    <p v-if="!groups.length">{{ t('game.noneInState') }}</p>
    <div class="columns-1 gap-5 md:columns-2 lg:columns-3">
      <section v-for="group in groups" :key="group.metric" class="mb-5 break-inside-avoid rounded-lg border bg-card px-5 py-4">
        <h3 class="flex items-baseline justify-between gap-3 text-lg font-extrabold">
          {{ group.name }}<span v-if="filter === 'all'" class="text-sm font-semibold whitespace-nowrap">{{ group.completed }} / {{ group.items.length }}</span>
        </h3>
        <ul class="divide-y"><AchievementRow v-for="item in group.items" :key="item.id" :achievement="item" /></ul>
      </section>
    </div>
  </div>
</template>
