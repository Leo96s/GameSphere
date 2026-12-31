<script setup lang="ts">
import { computed, ref } from "vue"
import type { Achievement } from "./AchievementRow.vue"
import { lookOf } from "./achievementLooks"

/** Decorative: the text next to it says the name, the state and the difficulty. */
const props = defineProps<{ achievement: Achievement; small?: boolean }>()

const look = computed(() => lookOf(props.achievement))
const isDone = computed(() => props.achievement.state === "done")

// The symbol is always drawn, and the image of Steam covers it only once it has loaded.
// The address changes when it is earned, so both are kept by address.
const loaded = ref<string | null>(null)
const failed = ref<string | null>(null)
const image = computed(() => {
  const url = props.achievement.steam?.iconUrl
  return url && url !== failed.value ? url : null
})
</script>

<template>
  <span class="ic" :class="[{ sm: small, off: !isDone }, isDone && achievement.difficulty]" :style="{ '--tile': isDone ? look.color : 'var(--ach-tile-off)' }">
    <svg viewBox="0 0 64 64" aria-hidden="true" focusable="false">
      <path class="ground" d="M0 0H64V64H0Z" />
      <path class="glyph" transform="translate(13 13) scale(.1484375)" :d="look.path" />
    </svg>
    <img
      v-if="image" :key="image" :src="image" alt="" width="64" height="64" loading="lazy" referrerpolicy="no-referrer"
      :class="{ waiting: loaded !== image }" @load="loaded = image" @error="failed = image"
    >
  </span>
</template>

<style scoped>
.ic { position: relative; display: block; flex: none; width: var(--ach-icon); height: var(--ach-icon); border-radius: var(--radius-sm); }
.ic.sm { width: var(--ach-icon-sm); height: var(--ach-icon-sm); }
svg, img { display: block; width: 100%; height: 100%; border-radius: inherit; }
.ground { fill: var(--tile); }
.glyph { fill: var(--ach-glyph); }
.off .glyph { fill: var(--ach-glyph-off); }
img { position: absolute; inset: 0; object-fit: cover; }
img.waiting { opacity: 0; }
.off img { filter: grayscale(1) brightness(0.6); }
.legendary { box-shadow: var(--ach-glow-legendary); }
.unique { box-shadow: var(--ach-glow-unique); }
.godGamer { box-shadow: var(--ach-glow-god); }
.off { box-shadow: 0 0 0 1px var(--ach-line); }
</style>
