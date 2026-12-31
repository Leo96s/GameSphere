<script setup lang="ts">
import { computed } from "vue"
import { formatDateTime, formatNumber, t } from "@/i18n"
import AchievementIcon from "./AchievementIcon.vue"
import { lookOf } from "./achievementLooks"
import { rarityText } from "./achievements"

type Text = { pt: string; en: string } | null
export type SteamDetails = { name: Text; description: Text; iconUrl: string | null; percent: number; isHidden: boolean }
export type Achievement = {
  id: number; metric: string; tier: number; target: number; progress: number; xp: number
  difficulty: string; state: "locked" | "inProgress" | "done"; earnedAt: string | null
  /** Where the goal is among those of its measure in the game. Not sent by an older server. */
  position?: number; positions?: number
  steam?: SteamDetails | null
  /** Who gave an earned official one. Not sent by an older server. */
  source?: "steam" | "app" | null
}
/** The slot is for what a list adds below the description, such as the game. */
const props = defineProps<{ achievement: Achievement }>()

const look = computed(() => lookOf(props.achievement))
</script>

<template>
  <li class="row" :class="{ todo: achievement.state !== 'done' }">
    <AchievementIcon :achievement="achievement" />
    <div class="min-w-0 wrap-anywhere">
      <p class="name"><strong>{{ look.title }}</strong></p>
      <p v-if="look.description" class="desc">{{ look.description }}</p>
      <p v-if="achievement.source === 'app'" class="desc">{{ t('game.detectedByApp') }}</p>
      <div v-if="achievement.state === 'inProgress'" class="prog">
        <span class="bar" aria-hidden="true"><i :style="{ width: `${(100 * achievement.progress) / achievement.target}%` }" /></span>
        <span class="whitespace-nowrap">{{ formatNumber(achievement.progress) }} / {{ formatNumber(achievement.target) }}</span>
      </div>
      <slot />
    </div>
    <div class="side">
      <span v-if="achievement.state === 'done'">{{ achievement.earnedAt ? t('achievementList.unlockedOn', { date: formatDateTime(achievement.earnedAt) }) : t('achievementList.unlocked') }}</span>
      <span v-else class="sr-only">{{ t('achievementList.todo') }}</span>
      <span class="meta">
        <span class="diff" :class="achievement.difficulty"><i aria-hidden="true" />{{ t(`difficulty.${achievement.difficulty}`) }}</span>
        <span>{{ formatNumber(achievement.xp) }} XP</span>
        <span v-if="achievement.steam">{{ rarityText(achievement.steam.percent) }}</span>
      </span>
    </div>
  </li>
</template>

<style scoped>
.row { display: grid; grid-template-columns: var(--ach-icon) minmax(0, 1fr) auto; gap: 16px; align-items: center; padding: 12px 16px; border-radius: var(--radius-sm); background: var(--ach-row); }
.name { font-size: 17px; line-height: 1.3; }
.name strong { font-weight: 700; }
.desc { font-size: 14px; line-height: 1.45; color: var(--ach-text-soft); }
.side { display: grid; gap: 4px; justify-items: end; font-size: 13px; color: var(--ach-text-soft); text-align: right; }
.meta { display: flex; flex-wrap: wrap; gap: 0 12px; justify-content: end; }
.todo { background: var(--ach-row-todo); }
.todo .name { color: var(--ach-text-todo); }
.todo .name strong { font-weight: 600; }
.todo .desc, .todo .side { color: var(--ach-text-todo-soft); }
.diff { display: inline-flex; align-items: center; gap: 6px; white-space: nowrap; }
.diff i { width: 10px; height: 10px; border-radius: 2px; background: var(--difficulty-easy); }
.diff.medium i { background: var(--difficulty-medium); }
.diff.hard i { background: var(--difficulty-hard); }
.diff.epic i { background: var(--difficulty-epic); }
.diff.legendary i { background: var(--difficulty-legendary); }
.diff.unique i { background: var(--difficulty-unique); }
/* Almost black, so it has an edge to show on the dark panel. */
.diff.godGamer i { border: 2px solid var(--ach-text); background: var(--difficulty-god-gamer); }
.prog { display: grid; grid-template-columns: minmax(0, 420px) auto; gap: 12px; align-items: center; justify-content: start; margin-top: 6px; font-size: 13px; color: var(--ach-text-todo); }
.bar { display: block; height: var(--ach-bar-sm); overflow: hidden; border-radius: 2px; background: var(--ach-bar-track); }
.bar i { display: block; height: 100%; min-width: 2px; background: var(--ach-bar); }
@container ach (max-width: 600px) {
  .row { grid-template-columns: var(--ach-icon) minmax(0, 1fr); gap: 8px 12px; align-items: start; padding: 12px; }
  .side { grid-column: 2; justify-items: start; text-align: left; }
  .meta { justify-content: start; }
}
</style>
