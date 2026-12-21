<script setup lang="ts">
import { computed, onUnmounted } from "vue"
import { RouterLink } from "vue-router"
import ProgressCells from "@/components/game/ProgressCells.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { formatNumber, t } from "@/i18n"
import AchievementRow, { type Achievement } from "@/features/library/AchievementRow.vue"
import { groupByMetric } from "@/features/library/achievements"
import { errorMessage, getGeneralAchievements, getMedals } from "@/services/libraryService"
import MedalChip from "./MedalChip.vue"
import { groupMedals, medalName, medalValue, tierName, TOP_TIER, type Medal } from "./medals"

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
/** The goal of the next tier, or the last one when there is no next. */
const goalOf = ({ tier, goals }: Medal) => goals[Math.min(tier, goals.length - 1)]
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
      <section v-for="group in groupMedals(medals)" :key="group.id" class="mt-10" :aria-labelledby="`medals-${group.id}`">
        <h2 :id="`medals-${group.id}`" class="text-2xl font-extrabold">{{ t(`medals.families.${group.id}`) }}</h2>
        <ul class="mt-4 grid gap-x-12 gap-y-8 md:grid-cols-2">
          <li v-for="medal in group.medals" :key="medal.id" class="grid grid-cols-[88px_minmax(0,1fr)] items-center gap-4 sm:grid-cols-[104px_minmax(0,1fr)] sm:gap-6">
            <MedalChip :medal="medal" />
            <div class="grid gap-1">
              <h3 class="text-lg font-extrabold">{{ medalName(medal.id) }}</h3>
              <p>{{ tierName(medal.tier) }}. {{ medalValue(medal) }}</p>
              <ProgressCells class="my-1" :earned="medal.tier === TOP_TIER" :ratio="medal.value / goalOf(medal)" />
              <p class="text-sm text-muted-foreground">
                {{ medal.tier === TOP_TIER ? t('medals.complete') : t('medals.missing', { tier: tierName(medal.tier + 1).toLowerCase(), goal: formatNumber(goalOf(medal)) }) }}
              </p>
              <ol class="flex flex-wrap gap-x-4 text-sm" :aria-label="t('medals.goals')">
                <li v-for="(goal, index) in medal.goals" :key="goal" :class="index >= medal.tier && 'text-muted-foreground'">{{ tierName(index + 1) }} <strong>{{ formatNumber(goal) }}</strong></li>
              </ol>
            </div>
          </li>
        </ul>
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
