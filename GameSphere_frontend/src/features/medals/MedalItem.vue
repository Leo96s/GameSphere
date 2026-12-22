<script setup lang="ts">
import { computed } from "vue"
import ProgressCells from "@/components/game/ProgressCells.vue"
import { formatNumber, t } from "@/i18n"
import MedalChip from "./MedalChip.vue"
import { medalName, medalValue, tierName, type Medal } from "./medals"

const props = defineProps<{ medal: Medal }>()

const isTop = computed(() => props.medal.tier >= props.medal.goals.length)
/** The goal of the next tier, or the last one when there is no next. */
const goal = computed(() => props.medal.goals[Math.min(props.medal.tier, props.medal.goals.length - 1)])
</script>

<template>
  <li class="grid grid-cols-[88px_minmax(0,1fr)] items-center gap-4 sm:grid-cols-[104px_minmax(0,1fr)] sm:gap-6">
    <MedalChip :medal="medal" />
    <div class="grid gap-1">
      <h3 class="text-lg font-extrabold">{{ medalName(medal.id) }}</h3>
      <p>{{ tierName(medal.tier) }}. {{ medalValue(medal) }}</p>
      <ProgressCells class="my-1" :earned="isTop" :ratio="medal.value / goal" />
      <p class="text-sm text-muted-foreground">
        {{ isTop ? t('medals.complete') : t('medals.missing', { tier: tierName(medal.tier + 1).toLowerCase(), goal: formatNumber(goal) }) }}
      </p>
      <ol class="flex flex-wrap gap-x-4 text-sm" :aria-label="t('medals.goals')">
        <li v-for="(step, index) in medal.goals" :key="step" :class="index >= medal.tier && 'text-muted-foreground'">{{ tierName(index + 1) }} <strong>{{ formatNumber(step) }}</strong></li>
      </ol>
    </div>
  </li>
</template>
