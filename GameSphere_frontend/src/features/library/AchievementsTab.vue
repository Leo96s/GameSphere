<script setup lang="ts">
import { computed, nextTick, ref } from "vue"
import { Button } from "@/components/ui/button"
import { formatNumber, t } from "@/i18n"
import AchievementRow, { type Achievement } from "./AchievementRow.vue"
import { closestToDone, groupByMetric, orderSteam } from "./achievements"

// A game can have thousands.
const FIRST_SHOWN = 24

const props = defineProps<{ items: Achievement[]; reader: string | null; outsideSteam?: boolean }>()

const filter = ref("all")
const filters = computed(() => ["all", "inProgress", "done", "locked"].map((value) => ({
  value, count: value === "all" ? props.items.length : props.items.filter(({ state }) => state === value).length,
})))
const matches = ({ state }: Achievement) => filter.value === "all" || state === filter.value
const groups = computed(() => groupByMetric(props.items.filter((item) => !item.steam && matches(item))))
const steam = computed(() => props.items.filter((item) => item.steam))
const steamDone = computed(() => steam.value.filter(({ state }) => state === "done").length)
const steamFound = computed<Achievement[]>(() => orderSteam(steam.value.filter(matches)))
const showAll = ref(false)
const steamShown = computed(() => (showAll.value ? steamFound.value : steamFound.value.slice(0, FIRST_SHOWN)))
const steamList = ref<HTMLElement | null>(null)
/** The button goes away, so the focus goes to the first row that it brought. */
const showRest = async () => {
  showAll.value = true
  await nextTick()
  ;(steamList.value?.children[FIRST_SHOWN] as HTMLElement | undefined)?.focus({ preventScroll: true })
}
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
        >{{ t(`game.filters.${option.value}`) }} {{ formatNumber(option.count) }}</button>
      </div>
      <p v-if="reader" class="text-sm text-muted-foreground">{{ t('game.source', { source: t(`readers.${reader}`) }) }}</p>
    </div>

    <p v-if="!groups.length && !steamFound.length">{{ t('game.noneInState') }}</p>
    <section v-if="steamFound.length" class="rounded-lg border bg-card px-5 py-4" aria-labelledby="steam-achievements">
      <div class="flex flex-wrap items-baseline justify-between gap-x-3">
        <h2 id="steam-achievements" class="text-xl font-extrabold">{{ t('game.steamTitle') }}</h2>
        <span class="text-sm font-semibold whitespace-nowrap">{{ formatNumber(steamDone) }} / {{ formatNumber(steam.length) }}</span>
      </div>
      <p v-if="outsideSteam" class="text-sm text-muted-foreground">{{ t('game.outsideSteam') }}</p>
      <!-- Rows off the screen are not drawn, so that thousands of chips do not animate. -->
      <ul ref="steamList" class="grid grid-cols-1 gap-x-8 md:grid-cols-2 lg:grid-cols-3">
        <AchievementRow
          v-for="(item, index) in steamShown" :key="item.id" :achievement="item"
          class="border-b [contain-intrinsic-size:auto_8rem] [content-visibility:auto]"
          :tabindex="index === FIRST_SHOWN ? -1 : undefined"
        />
      </ul>
      <Button v-if="steamShown.length < steamFound.length" variant="outline" size="lg" class="mt-4 h-11" @click="showRest">{{ t('game.steamShowAll') }}</Button>
    </section>
    <div v-if="groups.length" class="columns-1 gap-5 md:columns-2 lg:columns-3">
      <section v-for="group in groups" :key="group.metric" class="mb-5 break-inside-avoid rounded-lg border bg-card px-5 py-4">
        <h2 class="flex items-baseline justify-between gap-3 text-lg font-extrabold">
          {{ group.name }}<span v-if="filter === 'all'" class="text-sm font-semibold whitespace-nowrap">{{ formatNumber(group.completed) }} / {{ formatNumber(group.items.length) }}</span>
        </h2>
        <ul class="divide-y"><AchievementRow v-for="item in group.items" :key="item.id" :achievement="item" /></ul>
      </section>
    </div>
  </div>
</template>
