<script setup lang="ts">
import { t } from "@/i18n"

/** The colour never goes alone: the name of the difficulty is always written. */
defineProps<{ difficulty: string; xp?: number }>()
</script>

<template>
  <span class="inline-flex items-center gap-1.5 whitespace-nowrap">
    <span class="chip" :class="difficulty">{{ t(`difficulty.${difficulty}`) }}</span>
    <span v-if="xp !== undefined">{{ xp }} XP</span>
  </span>
</template>

<style scoped>
.chip { display: inline-block; border: 2px solid transparent; border-radius: 999px; padding: 0 0.5rem; font-size: 0.75rem; font-weight: 700; line-height: 1.125rem; }
.easy { background: var(--difficulty-easy); color: var(--difficulty-easy-ink); }
.medium { background: var(--difficulty-medium); color: var(--difficulty-medium-ink); }
.hard { background: var(--difficulty-hard); color: var(--difficulty-hard-ink); }
.epic { background: var(--difficulty-epic); color: var(--difficulty-epic-ink); }
.legendary { position: relative; isolation: isolate; overflow: hidden; background: var(--difficulty-legendary); color: var(--difficulty-legendary-ink); }
/* Behind the name and decorative. Only the transform moves, because a list can have thousands of chips. */
.legendary::before {
  content: "";
  position: absolute;
  inset: 0;
  z-index: -1;
  background: linear-gradient(105deg, transparent 30%, var(--difficulty-legendary-shine) 50%, transparent 70%);
  /* Outside the chip, which is also where it rests when motion is reduced. */
  transform: translateX(-100%);
  animation: shine 5s ease-in-out infinite;
}
.unique { background: var(--difficulty-unique); color: var(--difficulty-unique-ink); }
.godGamer {
  background: linear-gradient(var(--difficulty-god-gamer), var(--difficulty-god-gamer)) padding-box,
    linear-gradient(90deg, #ff5a5f, #ffb02e, #3ddc84, #3fa9ff, #c56bff) border-box;
  color: var(--difficulty-god-gamer-ink);
}
@keyframes shine {
  0% { transform: translateX(-100%); }
  40%, 100% { transform: translateX(100%); }
}
</style>
