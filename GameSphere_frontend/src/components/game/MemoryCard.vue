<script setup lang="ts">
import { computed, ref, watch } from "vue"
import ProgressCells from "./ProgressCells.vue"

/** A game drawn as a memory card. Without a cover the label stays plain. */
const props = defineProps<{
  title: string
  color: string
  coverUrl?: string | null
  completed?: number
  total?: number
}>()
const emit = defineEmits<{ coverFailed: [] }>()

const coverFailed = ref(false)
watch(() => props.coverUrl, () => { coverFailed.value = false })
const failCover = () => {
  coverFailed.value = true
  emit("coverFailed")
}

const style = computed(() => ({
  "--face": `var(--card-${props.color})`,
  "--ink": props.color === "orange" ? "var(--card-ink-dark)" : "var(--card-ink)",
}))
</script>

<template>
  <span class="memory-card" :style="style">
    <svg class="body" viewBox="0 0 240 308" aria-hidden="true" focusable="false">
      <path class="depth" transform="translate(0 7)" d="M18 3H206L237 35V286a15 15 0 0 1-15 15H18A15 15 0 0 1 3 286V18A15 15 0 0 1 18 3Z" />
      <path class="face" d="M18 3H206L237 35V286a15 15 0 0 1-15 15H18A15 15 0 0 1 3 286V18A15 15 0 0 1 18 3Z" />
      <path class="lit" d="M8 284V20A12 12 0 0 1 20 8H203" />
      <path class="dark-part" d="M52 6h124v22a4 4 0 0 1-4 4H56a4 4 0 0 1-4-4z" />
      <rect v-for="pin in 7" :key="pin" class="pin" :x="44 + pin * 16" y="8" width="10" height="18" rx="1.5" />
      <path class="dark-part" d="M33 15l8 12H25z" />
      <rect class="dark-part" x="16" y="40" width="208" height="200" rx="9" />
    </svg>
    <span class="label">
      <span class="art">
        <img v-if="coverUrl && !coverFailed" :src="coverUrl" alt="" loading="lazy" decoding="async" referrerpolicy="no-referrer" @error="failCover">
      </span>
      <span class="title">{{ title }}</span>
    </span>
    <ProgressCells v-if="total" class="strip" :ratio="(completed ?? 0) / total" />
  </span>
</template>

<style scoped>
.memory-card { --cell-edge: var(--card-ink-dark); position: relative; display: block; width: 100%; aspect-ratio: 240 / 308; container-type: inline-size; color: var(--ink); }
.body { position: absolute; inset: 0; width: 100%; height: 100%; overflow: visible; }
.face { fill: var(--face); }
.depth { fill: color-mix(in srgb, var(--face) 58%, black); }
.dark-part { fill: color-mix(in srgb, var(--face) 52%, black); }
.lit { fill: none; stroke: color-mix(in srgb, var(--face) 62%, white); stroke-width: 3; stroke-linecap: round; }
.pin { fill: var(--card-pin); }
.label { position: absolute; left: 8.333%; top: 14.286%; width: 83.333%; height: 62.34%; display: flex; flex-direction: column; border-radius: 2.6cqw; overflow: hidden; background: white; }
.art { flex: 1; min-height: 0; background: repeating-linear-gradient(135deg, color-mix(in srgb, var(--face) 26%, white) 0 4cqw, color-mix(in srgb, var(--face) 18%, white) 4cqw 8cqw); }
.art img { display: block; width: 100%; height: 100%; object-fit: cover; object-position: top; }
.title { display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 2; overflow: hidden; margin: 2.8cqw 4cqw 3.4cqw; color: var(--card-ink-dark); font-weight: 850; font-stretch: 116%; font-size: max(13px, 7.8cqw); line-height: 1.08; overflow-wrap: anywhere; }
.strip { position: absolute; left: 8.333%; top: 82.5%; width: 83.333%; height: 7.5% !important; }
</style>
