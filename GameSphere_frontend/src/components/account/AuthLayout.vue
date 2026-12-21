<script setup lang="ts">
import MemoryCard from "@/components/game/MemoryCard.vue"

defineProps<{ title: string; lede?: string; game: { title: string; color: string; cover: string } }>()
</script>

<template>
  <section class="grid min-h-[calc(100dvh-8rem)] lg:grid-cols-2">
    <div class="mx-auto w-full max-w-[472px] px-4 py-10 sm:px-5 lg:py-14">
      <h1 class="text-4xl font-black sm:text-5xl">{{ title }}</h1>
      <p v-if="lede" class="mt-3 text-lg text-muted-foreground">{{ lede }}</p>
      <div class="mt-7 grid gap-5"><slot /></div>
    </div>
    <div class="art hidden place-items-center lg:grid" :style="{ '--face': `var(--card-${game.color})` }" aria-hidden="true">
      <div class="slot w-[min(320px,70%)] rounded-xl p-6"><MemoryCard :title="game.title" :color="game.color" :cover-url="game.cover" /></div>
    </div>
  </section>
</template>

<style scoped>
.art { background: var(--face); }
.slot { background: color-mix(in srgb, var(--face) 68%, black); }
</style>
