<script setup lang="ts">
import { computed } from "vue"
import { formatNumber } from "@/i18n"
import type { Medal } from "./medals"

/** A chip with legs. A higher tier has more legs and more grooves, so the colour is not the only sign. */
const props = defineProps<{ medal: Medal }>()

const MOTIFS: Record<string, string> = {
  games: "M37 34h12l4 4v14H37zM45 30h12l4 4v14",
  hours: "M60 42a10 10 0 1 1-20 0a10 10 0 1 1 20 0M50 36v6l4 3",
  achievements: "M37 45h6v7h-6zM47 38h6v14h-6zM57 31h6v21h-6z",
  hard: "M37 45h6v7h-6zM47 38h6v14h-6zM57 31h6v21h-6z",
  adventure: "M36 52l10-18 6 10 4-6 8 14z",
  action: "M38 52l18-20M56 32l5-1-1 5M42 44l6 7",
  simulation: "M50 53V38M50 44c-9 0-11-5-11-10 8 0 11 4 11 10zM50 40c0-6 3-9 10-9 0 6-3 9-10 9z",
  platformer: "M35 51h10v-7h10v-7h10",
  rpg: "M50 30l10 4v8c0 6-4 9-10 12-6-3-10-6-10-12v-8z",
  puzzle: "M38 32h9v4a3 3 0 0 0 6 0v-4h9v20H38z",
  survival: "M50 30c1 7 9 9 9 16a9 8 0 0 1-18 0c0-4 3-5 4-9 2 2 3 3 3 5 2-3 3-7 2-12z",
}
const legs = computed(() => {
  const count = Math.max(2, props.medal.tier + 1)
  return Array.from({ length: count }, (_, index) => 55 - (count - 1) * 9.5 + index * 19)
})
const grooves = computed(() => Array.from({ length: props.medal.tier }, (_, index) => 52 - props.medal.tier * 5 + index * 10))
const goal = computed(() => props.medal.goals[Math.max(0, props.medal.tier - 1)])
</script>

<template>
  <svg class="chip" :class="['none', 'bronze', 'silver', 'gold'][medal.tier]" viewBox="0 0 100 124" aria-hidden="true">
    <path v-for="y in legs" :key="y" class="leg" :d="`M4 ${y}h14v10H4a2 2 0 0 1-2-2v-6a2 2 0 0 1 2-2zM82 ${y}h14a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H82z`" />
    <path class="depth" transform="translate(0 5)" d="M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v94a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z" />
    <path class="face" d="M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v88a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z" />
    <path class="lit" d="M18 102V17a5 5 0 0 1 5-5h16M61.5 12H77" />
    <path class="motif" :d="MOTIFS[medal.id]" />
    <text x="50" y="85" text-anchor="middle">{{ formatNumber(goal) }}</text>
    <path v-for="x in grooves" :key="x" class="groove" :d="`M${x} 98h6`" />
  </svg>
</template>

<style scoped>
.chip { display: block; width: 100%; height: auto; }
.bronze { --face: var(--bronze); --lit: var(--bronze-lit); --edge: var(--bronze-edge); --ink: var(--bronze-ink); }
.silver { --face: var(--silver); --lit: var(--silver-lit); --edge: var(--silver-edge); --ink: var(--silver-ink); }
.gold { --face: var(--gold); --lit: var(--gold-lit); --edge: var(--gold-edge); --ink: var(--gold-ink); }
.face { fill: var(--face); }
.depth { fill: var(--edge); }
.lit { fill: none; stroke: var(--lit); stroke-width: 2.5; stroke-linecap: round; }
.leg { fill: var(--card-pin); stroke: var(--edge); stroke-width: 1.5; }
.motif { fill: none; stroke: var(--ink); stroke-width: 2.6; stroke-linecap: round; stroke-linejoin: round; }
.groove { stroke: var(--ink); stroke-width: 3.5; }
text { fill: var(--ink); font-size: 22px; font-weight: 850; font-stretch: 112%; }
.none { --ink: var(--muted-foreground); --edge: var(--input); }
.none .face { fill: var(--muted); stroke: var(--input); stroke-width: 2; stroke-dasharray: 5 4; }
.none .leg { fill: var(--muted); }
.none .depth, .none .lit { display: none; }
</style>
