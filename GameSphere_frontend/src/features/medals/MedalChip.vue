<script setup lang="ts">
import { computed } from "vue"
import { formatNumber } from "@/i18n"
import { genreMedal, TIERS, type Medal } from "./medals"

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
  finished: "M39 54V30M39 31h22l-5 7 5 7H39",
  years: "M37 33h26v20H37zM37 40h26M43 29v7M57 29v7",
  singleGame: "M61 42a11 11 0 1 1-4-8M57 27v8h-8",
  games10h: "M46 45V32a4 4 0 0 1 8 0v13a7 7 0 1 1-8 0zM50 38v12",
  games50h: "M38 39l12-9 12 9M38 47l12-9 12 9M38 55l12-9 12 9",
  games100h: "M50 29l4 8 9 1-7 7 2 9-8-5-8 5 2-9-7-7 9-1z",
  endlessHours: "M50 42c-4-5-6-7-9-7a7 7 0 0 0 0 14c3 0 5-2 9-7s6-7 9-7a7 7 0 0 1 0 14c-3 0-5-2-9-7z",
  story: "M50 35c-4-3-9-3-13-2v19c4-1 9-1 13 2 4-3 9-3 13-2V33c-4-1-9-1-13 2v19",
  complete: "M36 34l3 3 5-6M36 48l3 3 5-6M49 35h15M49 49h15",
  before2000: "M37 30h21l5 5v19H37zM43 30v8h13v-8M42 54v-9h16v9",
  years2000: "M62 42a12 12 0 1 1-24 0a12 12 0 1 1 24 0M53 42a3 3 0 1 1-6 0a3 3 0 1 1 6 0",
  years2010: "M41 35h18a9 9 0 0 1 6 16c-4 3-6-3-9-3H44c-3 0-5 6-9 3a9 9 0 0 1 6-16zM43 39v6M40 42h6M57 42h.1",
  years2020: "M42 53a8 8 0 0 1-1-16 11 11 0 0 1 21 2 7 7 0 0 1-2 14z",
  epic: "M37 50l-2-18 9 8 6-11 6 11 9-8-2 18zM37 55h26",
  fullCard: "M39 29h16l7 7v19H39zM44 43l5 5 8-9",
  level: "M39 41l11-11 11 11M39 53l11-11 11 11",
  saves: "M50 30v16M43 39l7 7 7-7M37 45v9h26v-9",
}
/** A medal that the site does not know yet gets a plain stone. */
const UNKNOWN = "M50 29l13 13-13 13-13-13z"
// The hours of a genre keep its motif, smaller and inside a stopwatch, to tell them apart from its games.
const WATCH = "M67 43a17 17 0 1 1-34 0a17 17 0 1 1 34 0M50 26v-4M45 22h10"

const about = computed(() => genreMedal(props.medal.id))
const motif = computed(() => MOTIFS[about.value?.genre ?? props.medal.id] ?? UNKNOWN)
const legs = computed(() => {
  const count = Math.max(2, props.medal.tier + 1)
  // Six legs need less room between them to stay beside the body.
  const step = count > 5 ? 17 : 19
  return Array.from({ length: count }, (_, index) => 55 - ((count - 1) * step) / 2 + index * step)
})
const grooves = computed(() => Array.from({ length: props.medal.tier }, (_, index) => 52 - props.medal.tier * 5 + index * 10))
const goal = computed(() => formatNumber(props.medal.goals[Math.max(0, props.medal.tier - 1)]))
// Counted without separators, which change with the language.
const digits = computed(() => goal.value.replace(/\D/g, "").length)
</script>

<template>
  <svg class="chip" :class="TIERS[medal.tier]" viewBox="0 0 100 124" aria-hidden="true">
    <path v-for="y in legs" :key="y" class="leg" :d="`M4 ${y}h14v10H4a2 2 0 0 1-2-2v-6a2 2 0 0 1 2-2zM82 ${y}h14a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H82z`" />
    <path class="depth" transform="translate(0 5)" d="M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v94a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z" />
    <path class="face" d="M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v88a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z" />
    <path class="lit" d="M18 102V17a5 5 0 0 1 5-5h16M61.5 12H77" />
    <template v-if="about?.hours">
      <path class="motif" :d="WATCH" />
      <path class="motif small" transform="translate(50 43) scale(0.6) translate(-50 -42)" :d="motif" />
    </template>
    <path v-else class="motif" :d="motif" />
    <text x="50" y="85" text-anchor="middle" :class="{ long: digits > 3, longest: digits > 4 }">{{ goal }}</text>
    <path v-for="x in grooves" :key="x" class="groove" :d="`M${x} 98h6`" />
  </svg>
</template>

<style scoped>
.chip { display: block; width: 100%; height: auto; }
.bronze { --face: var(--bronze); --lit: var(--bronze-lit); --edge: var(--bronze-edge); --ink: var(--bronze-ink); }
.silver { --face: var(--silver); --lit: var(--silver-lit); --edge: var(--silver-edge); --ink: var(--silver-ink); }
.gold { --face: var(--gold); --lit: var(--gold-lit); --edge: var(--gold-edge); --ink: var(--gold-ink); }
.platinum { --face: var(--platinum); --lit: var(--platinum-lit); --edge: var(--platinum-edge); --ink: var(--platinum-ink); }
.diamond { --face: var(--diamond); --lit: var(--diamond-lit); --edge: var(--diamond-edge); --ink: var(--diamond-ink); }
.face { fill: var(--face); }
.depth { fill: var(--edge); }
.lit { fill: none; stroke: var(--lit); stroke-width: 2.5; stroke-linecap: round; }
.leg { fill: var(--card-pin); stroke: var(--edge); stroke-width: 1.5; }
.motif { fill: none; stroke: var(--ink); stroke-width: 2.6; stroke-linecap: round; stroke-linejoin: round; }
.motif.small { stroke-width: 3.6; }
.groove { stroke: var(--ink); stroke-width: 3.5; }
text { fill: var(--ink); font-size: 22px; font-weight: 850; font-stretch: 112%; }
text.long { font-size: 17px; }
text.longest { font-size: 16px; font-stretch: 100%; }
.none { --ink: var(--muted-foreground); --edge: var(--input); }
.none .face { fill: var(--muted); stroke: var(--input); stroke-width: 2; stroke-dasharray: 5 4; }
.none .leg { fill: var(--muted); }
.none .depth, .none .lit { display: none; }
</style>
