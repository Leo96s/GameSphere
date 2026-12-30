<script setup lang="ts">
import { computed, ref } from "vue"
import { CheckIcon, TrophyIcon } from "lucide-vue-next"
import DifficultyChip from "@/components/game/DifficultyChip.vue"
import ProgressCells from "@/components/game/ProgressCells.vue"
import { formatDate, formatNumber, locale, t } from "@/i18n"
import { metricName, rarityText } from "./achievements"

type Text = { pt: string; en: string } | null
export type SteamDetails = { name: Text; description: Text; iconUrl: string | null; percent: number; isHidden: boolean }
export type Achievement = {
  id: number; metric: string; tier: number; target: number; progress: number; xp: number
  difficulty: string; state: "locked" | "inProgress" | "done"; earnedAt: string | null
  steam?: SteamDetails | null
  /** Who gave an earned official one. Not sent by an older server. */
  source?: "steam" | "app" | null
}
/** Inside a group the name of the metric is already in the heading. */
const props = defineProps<{ achievement: Achievement; named?: boolean }>()

// The server sends no name for a hidden one that is still to reveal.
const isSecret = computed(() => !props.achievement.steam?.name)
const earnedText = computed(() => (props.achievement.earnedAt
  ? t("game.earnedOn", { date: formatDate(props.achievement.earnedAt) })
  : t("game.earned")))
// The address changes when it is earned, so only the one that failed stays out.
const failedIcon = ref<string | null>(null)
const icon = computed(() => {
  const url = props.achievement.steam?.iconUrl
  return url && url !== failedIcon.value ? url : null
})
</script>

<template>
  <li v-if="achievement.steam" class="flex gap-3 py-2.5">
    <img
      v-if="icon" :src="icon" alt="" width="40" height="40" loading="lazy" referrerpolicy="no-referrer"
      class="size-10 shrink-0 rounded-md" @error="failedIcon = icon"
    >
    <span v-else class="grid size-10 shrink-0 place-items-center rounded-md bg-muted text-muted-foreground" aria-hidden="true"><TrophyIcon class="size-5" /></span>
    <div class="grid min-w-0 content-start gap-1 wrap-anywhere">
      <p class="flex items-baseline gap-1.5">
        <CheckIcon v-if="achievement.state === 'done'" class="size-4 shrink-0 self-center text-success" aria-hidden="true" />
        <strong class="min-w-0">{{ isSecret ? t('game.steamHidden') : achievement.steam.name?.[locale] }}</strong>
      </p>
      <p v-if="isSecret" class="text-sm">{{ t('game.steamHiddenText') }}</p>
      <p v-else-if="achievement.steam.description" class="text-sm">{{ achievement.steam.description[locale] }}</p>
      <p v-if="achievement.source === 'app'" class="text-sm text-muted-foreground">{{ t('game.detectedByApp') }}</p>
      <p class="flex flex-wrap gap-x-3 text-sm text-muted-foreground">
        <DifficultyChip :difficulty="achievement.difficulty" :xp="achievement.xp" />
        <span>{{ rarityText(achievement.steam.percent) }}</span>
      </p>
      <p v-if="achievement.state === 'done'" class="text-sm text-muted-foreground">{{ earnedText }}</p>
      <p v-else class="sr-only">{{ t('game.steamMissing') }}</p>
    </div>
  </li>
  <li v-else class="grid gap-1.5 py-2.5">
    <div class="flex flex-wrap items-baseline justify-between gap-x-3">
      <span class="flex items-center gap-1.5">
        <CheckIcon v-if="achievement.state === 'done'" class="size-4 shrink-0 self-center text-success" aria-hidden="true" />
        <span><template v-if="named">{{ metricName(achievement.metric) }}: </template><strong>{{ formatNumber(achievement.target) }}</strong></span>
      </span>
      <DifficultyChip class="text-sm text-muted-foreground" :difficulty="achievement.difficulty" :xp="achievement.xp" />
    </div>
    <p v-if="achievement.state === 'done'" class="text-sm text-muted-foreground">
      {{ earnedText }}
    </p>
    <div v-else-if="achievement.state === 'inProgress'" class="flex items-center gap-3 text-sm">
      <ProgressCells class="max-w-56 flex-1" :earned="false" :ratio="achievement.progress / achievement.target" />
      <span class="whitespace-nowrap">{{ formatNumber(achievement.progress) }} / {{ formatNumber(achievement.target) }}</span>
    </div>
    <p v-else class="sr-only">{{ t('game.lockedRow') }}</p>
  </li>
</template>
