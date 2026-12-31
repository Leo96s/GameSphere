<script setup lang="ts">
import { RouterLink } from "vue-router"
import { FileIcon } from "lucide-vue-next"
import blocks from "@/assets/landing/blocks.svg"
import canyon from "@/assets/landing/canyon.svg"
import farm from "@/assets/landing/farm.svg"
import peak from "@/assets/landing/peak.svg"
import sea from "@/assets/landing/sea.svg"
import DifficultyChip from "@/components/game/DifficultyChip.vue"
import LevelBar from "@/components/game/LevelBar.vue"
import MemoryCard from "@/components/game/MemoryCard.vue"
import { Button } from "@/components/ui/button"
import AchievementRow, { type Achievement } from "@/features/library/AchievementRow.vue"
import { metricName } from "@/features/library/achievements"
import { formatNumber, t } from "@/i18n"
import { getCurrentUser } from "@/services/authService"

const isSignedIn = Boolean(getCurrentUser())

/* Invented numbers: they show how the site works and belong to nobody. */
const cards = [
  { title: "Minecraft", color: "green", cover: blocks, completed: 83, total: 220 },
  { title: "Celeste", color: "pink", cover: peak, completed: 6, total: 24 },
  { title: "Dave the Diver", color: "sea", cover: sea, completed: 78, total: 93 },
  { title: "Stardew Valley", color: "orange", cover: farm, completed: 11, total: 40 },
  { title: "Red Dead Redemption 2", color: "red", cover: canyon, completed: 30, total: 60 },
]
const reading = [["fish", 1860], ["depth", 412], ["recipes", 19], ["photos", 11]] as const
const example = (id: number, metric: string, target: number, progress: number, difficulty: string, xp: number, position: number): Achievement =>
  ({ id, metric, tier: position, target, progress, difficulty, xp, position, positions: 8, state: progress >= target ? "done" : "inProgress", earnedAt: null })
const examples = [example(1, "fish", 1500, 1860, "hard", 250, 5), example(2, "recipes", 22, 19, "hard", 250, 4), example(3, "depth", 700, 412, "epic", 600, 5)]
const difficulties = [["easy", 50], ["medium", 100], ["hard", 250], ["epic", 600], ["legendary", 1200], ["unique", 2500], ["godGamer", 5000]] as const
</script>

<template>
  <div>
    <section class="overflow-hidden pt-12 sm:pt-16">
      <div class="mx-auto grid max-w-[1200px] items-end gap-8 px-4 pb-12 sm:px-8 lg:grid-cols-[1.5fr_1fr] lg:gap-12">
        <h1 class="text-5xl leading-none font-black sm:text-7xl">{{ t('landing.title') }}</h1>
        <div class="grid justify-items-start gap-5 text-lg">
          <p>{{ t('landing.lede') }}</p>
          <Button as-child size="lg" class="h-12 text-base">
            <RouterLink :to="isSignedIn ? '/library' : '/register'">{{ t(isSignedIn ? 'landing.open' : 'nav.signUp') }}</RouterLink>
          </Button>
        </div>
      </div>
      <div class="tray">
        <ul class="mx-auto flex max-w-[1240px] justify-center gap-4 px-4 sm:gap-6 sm:px-8" :aria-label="t('landing.cards')">
          <li v-for="card in cards" :key="card.title" class="card w-[42%] max-w-[210px] shrink-0 sm:w-[28%] lg:w-auto lg:flex-1 lg:shrink">
            <MemoryCard :title="card.title" :color="card.color" :cover-url="card.cover" :completed="card.completed" :total="card.total" />
          </li>
        </ul>
        <div class="lip" />
      </div>
    </section>

    <section class="mx-auto max-w-[1200px] px-4 py-14 sm:px-8 sm:py-20" aria-labelledby="flow">
      <h2 id="flow" class="text-3xl font-extrabold sm:text-4xl">{{ t('landing.flow') }}</h2>
      <p class="mt-2 text-muted-foreground">{{ t('landing.example') }}</p>
      <div class="mt-6 grid items-start gap-6 md:grid-cols-[300px_minmax(0,1fr)] md:gap-12">
        <div class="rounded-md bg-foreground px-5 py-4 text-background">
          <p class="flex items-center gap-2 pb-3 font-mono text-xs break-all"><FileIcon class="size-4 shrink-0" aria-hidden="true" />GameSave_00_GD.sav</p>
          <dl class="divide-y divide-background/30">
            <div v-for="[metric, value] in reading" :key="metric" class="flex justify-between gap-3 py-2"><dt>{{ metricName(metric) }}</dt><dd class="font-bold">{{ formatNumber(value) }}</dd></div>
          </dl>
        </div>
        <div class="ach"><ul class="ach-rows p-2"><AchievementRow v-for="item in examples" :key="item.id" :achievement="item" /></ul></div>
        <LevelBar class="md:col-span-2" :level="25" :xp-in-level="350" :xp-for-next-level="1400" />
      </div>
    </section>

    <section class="bg-muted">
      <div class="mx-auto grid max-w-[1200px] gap-6 px-4 py-14 sm:px-8 md:grid-cols-2 md:gap-12">
        <div>
          <h2 class="text-3xl font-extrabold sm:text-4xl">{{ t('landing.difficulty') }}</h2>
          <p class="mt-4 max-w-prose">{{ t('landing.difficultyBody') }}</p>
        </div>
        <!-- One step in each line, because seven columns do not fit in a narrow screen. -->
        <dl class="grid content-end gap-3">
          <div v-for="([difficulty, xp], index) in difficulties" :key="difficulty" class="grid grid-cols-[6.5rem_4.5rem_minmax(0,1fr)] items-center gap-3">
            <dt><DifficultyChip :difficulty="difficulty" /></dt>
            <dd class="font-extrabold whitespace-nowrap">{{ xp }} XP</dd>
            <dd aria-hidden="true"><i class="step" :style="{ width: `${(100 * (index + 1)) / difficulties.length}%` }" /></dd>
          </div>
        </dl>
      </div>
    </section>

    <section class="mx-auto max-w-[1200px] px-4 py-14 sm:px-8 sm:py-20" aria-labelledby="facts">
      <h2 id="facts" class="text-3xl font-extrabold sm:text-4xl">{{ t('landing.facts') }}</h2>
      <dl class="mt-6 grid gap-x-12 gap-y-6 md:grid-cols-2">
        <div v-for="fact in ['saves', 'games', 'hours', 'privacy', 'notHere']" :key="fact">
          <dt class="text-lg font-extrabold">{{ t(`landing.factNames.${fact}`) }}</dt>
          <dd class="mt-1 max-w-prose text-muted-foreground">{{ t(`landing.factTexts.${fact}`) }}</dd>
        </div>
      </dl>
    </section>
  </div>
</template>

<style scoped>
.tray { padding-top: 64px; background: var(--tray); box-shadow: inset 0 5px 0 var(--tray-dark); }
.card:nth-child(odd) { translate: 0 -10px; }
.card:nth-child(3) { translate: 0 -18px; }
.lip { position: relative; height: 46px; margin-top: -14px; background: var(--tray); border-top: 4px solid var(--tray-lit); box-shadow: 0 -5px 0 var(--tray-dark), inset 0 -8px 0 var(--tray-dark); }
.step { display: block; height: 1.25rem; border: 2px solid var(--earned-edge); border-radius: 4px; background: var(--earned); }
</style>
