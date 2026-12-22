<script setup lang="ts">
import { computed, onUnmounted, ref } from "vue"
import { RouterLink } from "vue-router"
import { Button } from "@/components/ui/button"
import { Label } from "@/components/ui/label"
import { Notice } from "@/components/ui/notice"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { t } from "@/i18n"
import AchievementRow, { type Achievement } from "@/features/library/AchievementRow.vue"
import { groupByMetric } from "@/features/library/achievements"
import { errorMessage, getGeneralAchievements, getMedals } from "@/services/libraryService"
import MedalItem from "./MedalItem.vue"
import { closestMedals, groupMedals, type Medal } from "./medals"

const request = useRequest((signal: AbortSignal) => getMedals(signal))
const general = useRequest((signal: AbortSignal) => getGeneralAchievements(signal))
request.run()
general.run()
onUnmounted(() => {
  request.cancel()
  general.cancel()
})
const generalGroups = computed(() => groupByMetric((general.data.value ?? []) as Achievement[]))

const medals = computed<Medal[] | null>(() => request.data.value)
const earned = computed(() => medals.value?.filter(({ tier }) => tier > 0).length ?? 0)
const closest = computed(() => closestMedals(medals.value ?? []))
// The groups with something to explain.
const HINTED = ["dedication", "acclaimed"]
const closestHints = computed(() => HINTED.filter((id) => closest.value.some((medal) => medal.group === id)))

const group = ref("all")
const state = ref("all")
const STATES: Record<string, (medal: Medal) => boolean> = {
  all: () => true,
  earned: ({ tier }) => tier > 0,
  missing: ({ tier }) => tier === 0,
}
const groups = computed(() => groupMedals(medals.value ?? []))
const inGroup = computed(() => groups.value.filter(({ id }) => group.value === "all" || id === group.value))
// The counts are of the chosen group, so each button says what it will show.
const states = computed(() => Object.entries(STATES).map(([value, matches]) => ({
  value, count: inGroup.value.flatMap((item) => item.medals).filter(matches).length,
})))
const shown = computed(() => inGroup.value
  .map(({ id, medals: list }) => ({ id, medals: list.filter(STATES[state.value]) }))
  .filter((item) => item.medals.length))
</script>

<template>
  <section class="mx-auto w-full max-w-[1200px] px-4 py-8 sm:px-8">
    <h1 class="text-4xl font-black sm:text-5xl">{{ t('medals.title') }}</h1>
    <p class="mt-2 text-lg text-muted-foreground">
      {{ medals && earned ? t('medals.earned', { done: earned, total: medals.length }) : '' }} {{ t('medals.intro') }}
    </p>

    <Notice v-if="request.error.value" variant="error" class="mt-6">
      {{ errorMessage(request.error.value) }}
      <template #action>
        <Button v-if="request.error.value.response?.status === 401" as-child variant="outline"><RouterLink to="/login">{{ t('nav.signIn') }}</RouterLink></Button>
        <Button v-else variant="outline" @click="request.run()">{{ t('actions.retry') }}</Button>
      </template>
    </Notice>

    <template v-if="medals">
      <div v-if="!earned" class="mt-6 grid justify-items-start gap-4 rounded-lg bg-muted p-6">
        <p>{{ t('medals.none') }}</p>
        <Button as-child size="lg"><RouterLink to="/library/add">{{ t('nav.addGame') }}</RouterLink></Button>
      </div>

      <section v-if="closest.length" class="mt-8" aria-labelledby="closest">
        <h2 id="closest" class="text-2xl font-extrabold">{{ t('medals.closest') }}</h2>
        <ul class="mt-4 grid gap-8 md:grid-cols-2 lg:grid-cols-3"><MedalItem v-for="medal in closest" :key="medal.id" :medal="medal" /></ul>
        <p v-for="id in closestHints" :key="id" class="mt-4 text-muted-foreground">{{ t(`medals.families.${id}`) }}: {{ t(`medals.${id}Hint`) }}</p>
      </section>

      <div class="mt-10 flex flex-wrap items-end justify-between gap-4 border-t pt-6">
        <div class="grid min-w-48 gap-1.5">
          <Label id="medals-group">{{ t('medals.group') }}</Label>
          <Select v-model="group">
            <SelectTrigger class="!h-11 w-full bg-card" aria-labelledby="medals-group"><SelectValue /></SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{{ t('common.all') }}</SelectItem>
              <SelectItem v-for="item in groups" :key="item.id" :value="item.id">{{ t(`medals.families.${item.id}`) }}</SelectItem>
            </SelectContent>
          </Select>
        </div>
        <div role="group" :aria-label="t('medals.filter')" class="flex flex-wrap gap-2">
          <button
            v-for="option in states" :key="option.value" type="button" :aria-pressed="state === option.value"
            class="min-h-11 rounded-md border border-input px-3 text-sm font-semibold aria-pressed:border-foreground aria-pressed:bg-foreground aria-pressed:text-background"
            @click="state = option.value"
          >{{ t(`medals.filters.${option.value}`) }} {{ option.count }}</button>
        </div>
      </div>

      <p v-if="!shown.length" class="mt-8">{{ t('medals.noneInFilter') }}</p>
      <section v-for="item in shown" :key="item.id" class="mt-10" :aria-labelledby="`medals-${item.id}`">
        <h2 :id="`medals-${item.id}`" class="text-2xl font-extrabold">{{ t(`medals.families.${item.id}`) }}</h2>
        <p v-if="HINTED.includes(item.id)" class="mt-1 text-muted-foreground">{{ t(`medals.${item.id}Hint`) }}</p>
        <ul class="mt-4 grid gap-x-12 gap-y-8 md:grid-cols-2"><MedalItem v-for="medal in item.medals" :key="medal.id" :medal="medal" /></ul>
      </section>
    </template>
    <div v-else-if="request.isSlow.value" class="mt-10 grid gap-8 md:grid-cols-2" aria-busy="true">
      <p class="sr-only" role="status">{{ t('common.loading') }}</p>
      <Skeleton v-for="slot in 6" :key="slot" class="h-32" />
    </div>

    <section class="mt-12" aria-labelledby="general">
      <h2 id="general" class="text-2xl font-extrabold">{{ t('medals.general') }}</h2>
      <p class="mt-1 text-muted-foreground">{{ t('medals.generalHint') }}</p>
      <Notice v-if="general.error.value" variant="error" class="mt-4">
        {{ errorMessage(general.error.value) }}
        <template #action><Button variant="outline" @click="general.run()">{{ t('actions.retry') }}</Button></template>
      </Notice>
      <div v-if="generalGroups.length" class="mt-4 grid items-start gap-5 md:grid-cols-2">
        <section v-for="group in generalGroups" :key="group.metric" class="rounded-lg border bg-card px-5 py-4">
          <h3 class="flex items-baseline justify-between gap-3 text-lg font-extrabold">{{ group.name }}<span class="text-sm font-semibold whitespace-nowrap">{{ group.completed }} / {{ group.items.length }}</span></h3>
          <ul class="divide-y"><AchievementRow v-for="item in group.items" :key="item.id" :achievement="item" /></ul>
        </section>
      </div>
      <div v-else-if="general.isSlow.value" class="mt-4" aria-busy="true">
        <p class="sr-only" role="status">{{ t('common.loading') }}</p>
        <Skeleton class="h-60" />
      </div>
    </section>
  </section>
</template>
