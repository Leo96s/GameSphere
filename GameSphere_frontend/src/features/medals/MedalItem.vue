<script setup lang="ts">
import { computed } from "vue"
import ProgressCells from "@/components/game/ProgressCells.vue"
import { formatNumber, t } from "@/i18n"
import MedalChip from "./MedalChip.vue"
import { tierInSentence, tierName, type Goal, type Item } from "./medals"

const props = defineProps<{ item: Item }>()

const next = computed(() => props.item.goals.find((goal) => props.item.value < goal.target))
/** The next goal, or the last one when there is no next. */
const target = computed(() => (next.value ?? props.item.goals.at(-1)!).target)
const nextText = computed(() => {
  const goal = next.value
  if (!goal) return t('medals.complete')
  // With two goals in one tier, only the second one gives it.
  const givesTier = goal === props.item.goals.filter(({ tier }) => tier === goal.tier).at(-1)
  return t(givesTier ? 'medals.missing' : 'medals.missingStep', { tier: tierInSentence(goal.tier), goal: formatNumber(goal.target) })
})
const tiers = computed(() => {
  const byTier = new Map<number, Goal[]>()
  for (const goal of props.item.goals) byTier.set(goal.tier, [...(byTier.get(goal.tier) ?? []), goal])
  return [...byTier]
})
</script>

<template>
  <li class="grid grid-cols-[88px_minmax(0,1fr)] items-center gap-x-4 gap-y-1 sm:grid-cols-[104px_minmax(0,1fr)] sm:gap-x-6">
    <MedalChip :medal="item" class="sm:row-span-2" />
    <div class="grid gap-1">
      <h3 class="text-lg font-extrabold">{{ item.name }}</h3>
      <p>{{ tierName(item.tier) }}. {{ item.valueText }}</p>
      <ProgressCells class="my-1" :earned="!next" :ratio="item.value / target" />
      <p class="text-sm text-muted-foreground">{{ nextText }}</p>
      <p v-if="item.xp" class="text-sm font-semibold">{{ t('medals.xp', { earned: formatNumber(item.xp.earned), total: formatNumber(item.xp.total) }) }}</p>
    </div>
    <!-- Under the chip too on narrow screens, where one column beside it would be too tall. -->
    <ol class="col-span-2 flex flex-wrap gap-x-4 text-sm sm:col-span-1 sm:col-start-2" :aria-label="t('medals.goals')">
      <li v-for="[tier, goals] in tiers" :key="tier" :class="item.value < goals.at(-1)!.target && 'text-muted-foreground'">
        {{ tierName(tier) }}
        <template v-for="(goal, index) in goals" :key="goal.target">{{ index ? ` ${t('medals.and')} ` : ' ' }}<strong :class="item.value >= goal.target && 'text-foreground'">{{ formatNumber(goal.target) }}</strong></template>
      </li>
    </ol>
  </li>
</template>
