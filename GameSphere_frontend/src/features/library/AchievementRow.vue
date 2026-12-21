<script setup lang="ts">
import { CheckIcon } from "lucide-vue-next"
import ProgressCells from "@/components/game/ProgressCells.vue"
import { formatDate, formatNumber, t } from "@/i18n"
import { metricName } from "./achievements"

export type Achievement = {
  id: number; metric: string; tier: number; target: number; progress: number; xp: number
  difficulty: string; state: "locked" | "inProgress" | "done"; earnedAt: string | null
}
/** Inside a group the name of the metric is already in the heading. */
defineProps<{ achievement: Achievement; named?: boolean }>()
</script>

<template>
  <li class="grid gap-1.5 py-2.5">
    <div class="flex flex-wrap items-baseline justify-between gap-x-3">
      <span class="flex items-center gap-1.5">
        <CheckIcon v-if="achievement.state === 'done'" class="size-4 shrink-0 self-center text-success" aria-hidden="true" />
        <span><template v-if="named">{{ metricName(achievement.metric) }}: </template><strong>{{ formatNumber(achievement.target) }}</strong></span>
      </span>
      <span class="text-sm text-muted-foreground">{{ t(`difficulty.${achievement.difficulty}`) }}, {{ achievement.xp }} XP</span>
    </div>
    <p v-if="achievement.state === 'done'" class="text-sm text-muted-foreground">
      {{ achievement.earnedAt ? t('game.earnedOn', { date: formatDate(achievement.earnedAt) }) : t('game.earned') }}
    </p>
    <div v-else-if="achievement.state === 'inProgress'" class="flex items-center gap-3 text-sm">
      <ProgressCells class="max-w-56 flex-1" :earned="false" :ratio="achievement.progress / achievement.target" />
      <span class="whitespace-nowrap">{{ formatNumber(achievement.progress) }} / {{ formatNumber(achievement.target) }}</span>
    </div>
    <p v-else class="sr-only">{{ t('game.lockedRow') }}</p>
  </li>
</template>
