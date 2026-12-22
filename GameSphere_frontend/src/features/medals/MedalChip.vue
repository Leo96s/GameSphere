<script setup lang="ts">
import { computed, useId } from "vue"
import { formatNumber } from "@/i18n"
import { genreMedal, goalsOf, TIERS, type Goal } from "./medals"

/** A chip with legs. A higher tier has more legs and grooves, then stars, so the colour is not the only sign. */
const props = defineProps<{ medal: { id: string; tier: number; goals: (number | Goal)[] } }>()

const FACE = "M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v88a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z"
const STAR = "M0-5.5 1.4-1.8 5.2-1.7 2.2.7 3.2 4.5 0 2.3-3.2 4.5-2.2.7-5.2-1.7-1.4-1.8z"
// The outline of god gamer, with the colours of its difficulty chip.
const RAINBOW = ["#ff5a5f", "#ffb02e", "#3ddc84", "#3fa9ff", "#c56bff"]
// The last tier that shows grooves. The next ones keep its legs and count with stars.
const LAST_GROOVED = 5
const id = useId()

const MOTIFS: Record<string, string> = {
  games: "M37 34h12l4 4v14H37zM45 30h12l4 4v14",
  hours: "M60 42a10 10 0 1 1-20 0a10 10 0 1 1 20 0M50 36v6l4 3",
  achievements: "M37 45h6v7h-6zM47 38h6v14h-6zM57 31h6v21h-6z",
  hard: "M45 35l6-6 14 14-6 6zM49.5 39.5l-12 12a2.1 2.1 0 0 0 3 3l12-12",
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
  shooter: "M58 42a8 8 0 1 1-16 0a8 8 0 1 1 16 0M50 29v9M50 46v9M37 42h9M54 42h9",
  strategy: "M38 55h24M42 55l2-14h12l2 14M40 41V30h5v4h3v-4h4v4h3v-4h5v11z",
  indie: "M45 47c0-4-5-6-5-10a10 9 0 0 1 20 0c0 4-5 6-5 10zM45 51h10M47 55h6",
  racing: "M62 42a12 12 0 1 1-24 0a12 12 0 1 1 24 0M38 41h24M50 41v13M46 41a4 4 0 0 0 8 0",
  sport: "M63 42a13 13 0 1 1-26 0a13 13 0 1 1 26 0M50 36l6 4-2 7h-8l-2-7zM50 36v-7M56 40l6-2M54 47l4 6M46 47l-4 6M44 40l-6-2",
  fighting: "M44 48c0-3-7-3-7-9 0-4 4-5 6-2v-1c0-4 4-6 9-6 7 0 11 4 11 10 0 4-2 6-4 8zM43 37c0 5 3 7 9 6M44 48v7h15v-7",
  hackAndSlash: "M39 30l20 20M61 30L41 50M54 55l10-10M36 45l10 10M59 50l5 5M41 50l-5 5",
  cards: "M45 30h17v24H45zM45 33l-8 3 6 19 8-2M53.5 36l4 6-4 6-4-6z",
  narrative: "M37 31h26v18H49l-8 6v-6h-4zM43 37h14M43 43h9",
  arcade: "M37 55v-8h26v8zM48 47V38M53 33a5 5 0 1 1-10 0a5 5 0 1 1 10 0M55 43h4",
  openWorld: "M36 33l9-4 10 4 9-4v22l-9 4-10-4-9 4zM45 29v22M55 33v22",
  fantasy: "M36 55l17-17M59 29c1 5 2 6 6 7-4 1-5 2-6 7-1-5-2-6-6-7 4-1 5-2 6-7zM42 30v8M38 34h8M61 49v6M58 52h6",
  scienceFiction: "M50 29c6 4 8 10 8 19H42c0-9 2-15 8-19zM42 41l-5 7v7l5-7M58 41l5 7v7l-5-7M47 52v3M53 52v3M53 39a3 3 0 1 1-6 0a3 3 0 1 1 6 0",
  horror: "M39 55V40a11 11 0 0 1 22 0v15l-4-3-3 3-4-3-4 3-3-3zM45 39v3M55 39v3",
  sandbox: "M36 42h17l-2 13H38zM36 42c0-10 17-10 17 0M61 30v14M58 30h6M57 44h8v6a4 4 0 0 1-8 0z",
  historical: "M38 34l12-5 12 5zM43 39v11M50 39v11M57 39v11M38 55h24M40 50h20",
  stealth: "M36 36c6-4 22-4 28 0 0 9-4 14-9 12l-5-4-5 4c-5 2-9-3-9-12zM42 40h5M53 40h5",
  warfare: "M40 44h20a5.5 5.5 0 0 1 0 11H40a5.5 5.5 0 0 1 0-11zM42 44v-9h13v9M55 39h10M41 49.5h.1M50 49.5h.1M59 49.5h.1",
  drama: "M36 30h28M39 30v25c6-4 9-13 9-25M61 30v25c-6-4-9-13-9-25",
  comedy: "M63 42a13 13 0 1 1-26 0a13 13 0 1 1 26 0M42 43h16a8 8 0 0 1-16 0zM43 37l3-2 3 2M51 37l3-2 3 2",
  mystery: "M56 39a10 10 0 1 1-20 0a10 10 0 1 1 20 0M53 46l10 9M43 36a4 4 0 0 1 4-3",
  business: "M37 37h26v18H37zM44 37v-6h12v6M37 45h26M50 43v5",
  solo: "M56 35a6 6 0 1 1-12 0a6 6 0 1 1 12 0M39 55v-2a11 10 0 0 1 22 0v2",
  multiplayer: "M48 36a5 5 0 1 1-10 0a5 5 0 1 1 10 0M62 36a5 5 0 1 1-10 0a5 5 0 1 1 10 0M36 54v-2a7 7 0 0 1 14 0v2M50 54v-2a7 7 0 0 1 14 0v2",
  coop: "M55 42a9 9 0 1 1-18 0a9 9 0 1 1 18 0M63 42a9 9 0 1 1-18 0a9 9 0 1 1 18 0",
  splitScreen: "M36 31h28v19H36zM50 31v19M43 55h14",
  mmo: "M53.5 33a3.5 3.5 0 1 1-7 0a3.5 3.5 0 1 1 7 0M44 45a6 5 0 0 1 12 0M43.5 45.5a3.5 3.5 0 1 1-7 0a3.5 3.5 0 1 1 7 0M63.5 45.5a3.5 3.5 0 1 1-7 0a3.5 3.5 0 1 1 7 0M35 55a5 4 0 0 1 10 0M55 55a5 4 0 0 1 10 0",
  battleRoyale: "M37 41a13 12 0 0 1 26 0zM37 41l10 10M63 41L53 51M50 41v10M46 51h8v4h-8z",
  firstPerson: "M35 42c4-7 9-10 15-10s11 3 15 10c-4 7-9 10-15 10s-11-3-15-10zM55 42a5 5 0 1 1-10 0a5 5 0 1 1 10 0",
  thirdPerson: "M36 35h19v15H36zM55 40l9-5v15l-9-5M41 50l-3 5M50 50l3 5",
  topDown: "M50 29l12 7v13l-12 7-12-7V36zM38 36l12 7 12-7M50 43v13",
  sideView: "M37 40h26M43 34l-6 6 6 6M57 34l6 6-6 6M37 53h26",
  virtualReality: "M36 36h28v17h-8l-3-5h-6l-3 5h-8zM40 36c2-9 18-9 20 0M42 42h.1M58 42h.1",
  seriesFan: "M37 31h8v24h-8zM45 31h8v24h-8zM53 33l6-1 5 22-6 1zM37 37h16M37 49h16",
  seriesCollector: "M37 30h11v11H37zM52 30h11v11H52zM37 44h11v11H37zM52 44h11v11H52z",
  studios: "M37 55V39l9 6v-6l9 6V30h8v25zM43 50h3M52 50h3",
  favouriteStudio: "M35 42l15-13 15 13M40 39v16h20V39M50 51c-9-5-5-11 0-7 5-4 9 2 0 7z",
  countries: "M63 42a13 13 0 1 1-26 0a13 13 0 1 1 26 0M37 42h26M50 29c-8 7-8 19 0 26M50 29c8 7 8 19 0 26",
  rated80: "M37 42h6v13h-6zM43 43l6-13c4 0 6 2 5 7l-1 4h8c3 0 3 3 2 5l-3 7c-1 2-2 2-4 2H43",
  rated90: "M43 30h14v8a7 7 0 0 1-14 0zM43 33h-6c0 6 3 8 8 8M57 33h6c0 6-3 8-8 8M50 45v6M43 55h14l-2-4H45z",
}
/** A medal that the site does not know yet gets a plain stone. */
const UNKNOWN = "M50 29l13 13-13 13-13-13z"
// The hours of a genre keep its motif, smaller and inside a stopwatch, to tell them apart from its games.
const WATCH = "M67 43a17 17 0 1 1-34 0a17 17 0 1 1 34 0M50 26v-4M45 22h10"

const about = computed(() => genreMedal(props.medal.id))
const motif = computed(() => MOTIFS[about.value?.genre ?? props.medal.id] ?? UNKNOWN)
const legs = computed(() => {
  const count = Math.min(LAST_GROOVED + 1, Math.max(2, props.medal.tier + 1))
  // Six legs need less room between them to stay beside the body.
  const step = count > 5 ? 17 : 19
  return Array.from({ length: count }, (_, index) => 55 - ((count - 1) * step) / 2 + index * step)
})
const grooves = computed(() => {
  const count = props.medal.tier > LAST_GROOVED ? 0 : props.medal.tier
  return Array.from({ length: count }, (_, index) => 52 - count * 5 + index * 10)
})
const stars = computed(() => {
  const count = Math.max(0, props.medal.tier - LAST_GROOVED)
  return Array.from({ length: count }, (_, index) => 50 - (count - 1) * 6.5 + index * 13)
})
/** The goal that gave the tier, the last one when it has two. Without a tier, the one that gives the first. */
const goal = computed(() => {
  const goals = goalsOf(props.medal.goals)
  const tier = props.medal.tier || goals[0].tier
  return formatNumber(goals.filter((step) => step.tier === tier).at(-1)!.target)
})
// Counted without separators, which change with the language.
const digits = computed(() => goal.value.replace(/\D/g, "").length)
</script>

<template>
  <svg class="chip" :class="TIERS[medal.tier]" viewBox="0 0 100 124" aria-hidden="true">
    <path v-for="y in legs" :key="y" class="leg" :d="`M4 ${y}h14v10H4a2 2 0 0 1-2-2v-6a2 2 0 0 1 2-2zM82 ${y}h14a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H82z`" />
    <path class="depth" transform="translate(0 5)" d="M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v94a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z" />
    <path class="face" :d="FACE" :style="TIERS[medal.tier] === 'godGamer' ? { stroke: `url(#${id})` } : undefined" />
    <linearGradient v-if="TIERS[medal.tier] === 'godGamer'" :id="id" gradientUnits="userSpaceOnUse" x1="16" y1="10" x2="84" y2="110">
      <stop v-for="(colour, index) in RAINBOW" :key="colour" :offset="index / (RAINBOW.length - 1)" :stop-color="colour" />
    </linearGradient>
    <template v-if="TIERS[medal.tier] === 'legendary'">
      <clipPath :id="id"><path :d="FACE" /></clipPath>
      <!-- It rests outside the face, also when motion is reduced. -->
      <g :clip-path="`url(#${id})`"><path class="shine" d="M-18 6H2L-14 118h-20z" /></g>
    </template>
    <path class="lit" d="M18 102V17a5 5 0 0 1 5-5h16M61.5 12H77" />
    <template v-if="about?.hours">
      <path class="motif" :d="WATCH" />
      <path class="motif small" transform="translate(50 43) scale(0.6) translate(-50 -42)" :d="motif" />
    </template>
    <path v-else class="motif" :d="motif" />
    <text x="50" y="85" text-anchor="middle" :class="{ long: digits > 3, longest: digits > 4, huge: digits > 5 }">{{ goal }}</text>
    <path v-for="x in grooves" :key="x" class="groove" :d="`M${x} 98h6`" />
    <path v-for="x in stars" :key="x" class="star" :d="STAR" :transform="`translate(${x} 99)`" />
  </svg>
</template>

<style scoped>
.chip { display: block; width: 100%; height: auto; }
.bronze { --face: var(--bronze); --lit: var(--bronze-lit); --edge: var(--bronze-edge); --ink: var(--bronze-ink); }
.silver { --face: var(--silver); --lit: var(--silver-lit); --edge: var(--silver-edge); --ink: var(--silver-ink); }
.gold { --face: var(--gold); --lit: var(--gold-lit); --edge: var(--gold-edge); --ink: var(--gold-ink); }
.platinum { --face: var(--platinum); --lit: var(--platinum-lit); --edge: var(--platinum-edge); --ink: var(--platinum-ink); }
.diamond { --face: var(--diamond); --lit: var(--diamond-lit); --edge: var(--diamond-edge); --ink: var(--diamond-ink); }
.epic { --face: var(--epic); --lit: var(--epic-lit); --edge: var(--epic-edge); --ink: var(--epic-ink); }
.legendary { --face: var(--legendary); --lit: var(--legendary-lit); --edge: var(--legendary-edge); --ink: var(--legendary-ink); }
.unique { --face: var(--unique); --lit: var(--unique-lit); --edge: var(--unique-edge); --ink: var(--unique-ink); }
.godGamer { --face: var(--god-gamer); --lit: var(--god-gamer-lit); --edge: var(--god-gamer-edge); --ink: var(--god-gamer-ink); }
.face { fill: var(--face); }
.epic .face, .legendary .face, .unique .face { stroke: var(--edge); stroke-width: 1.5; }
.godGamer .face { stroke-width: 3; }
/* The animation stops while the chip is off the screen. */
.legendary { aspect-ratio: 100 / 124; content-visibility: auto; }
.shine { fill: var(--lit); fill-opacity: 0.7; animation: shine 5s ease-in-out infinite; }
.star { fill: var(--ink); }
.depth { fill: var(--edge); }
.lit { fill: none; stroke: var(--lit); stroke-width: 2.5; stroke-linecap: round; }
.leg { fill: var(--card-pin); stroke: var(--edge); stroke-width: 1.5; }
.motif { fill: none; stroke: var(--ink); stroke-width: 2.6; stroke-linecap: round; stroke-linejoin: round; }
.motif.small { stroke-width: 3.6; }
.groove { stroke: var(--ink); stroke-width: 3.5; }
text { fill: var(--ink); font-size: 22px; font-weight: 850; font-stretch: 112%; }
text.long { font-size: 17px; }
text.longest { font-size: 16px; font-stretch: 100%; }
text.huge { font-size: 15px; font-stretch: 90%; }
.none { --ink: var(--muted-foreground); --edge: var(--input); }
.none .face { fill: var(--muted); stroke: var(--input); stroke-width: 2; stroke-dasharray: 5 4; }
.none .leg { fill: var(--muted); }
.none .depth, .none .lit { display: none; }
@keyframes shine {
  0% { transform: translateX(0); }
  40%, 100% { transform: translateX(130px); }
}
</style>
