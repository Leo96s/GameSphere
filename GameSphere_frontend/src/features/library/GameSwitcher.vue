<script setup lang="ts">
import { onUnmounted, computed } from "vue"
import { RouterLink } from "vue-router"
import { useRequest } from "@/composables/useRequest"
import { t } from "@/i18n"
import { coverSrc, listGames } from "@/services/libraryService"

/** Shortcut to the other games, the last changed first. If it cannot load, the link to the library is still there. */
const props = defineProps<{ gameId: number }>()

const request = useRequest((signal: AbortSignal) => listGames({ sort: "recent" }, signal))
request.run()
onUnmounted(request.cancel)

type Game = { id: number; title: string; cardColor: string; coverUrl: string | null; hasOwnCover: boolean }
const others = computed<Game[]>(() => (request.data.value?.items ?? []).filter(({ id }: Game) => id !== props.gameId))
</script>

<template>
  <nav v-if="others.length" class="switcher rounded-md" :aria-label="t('game.switch')">
    <RouterLink v-for="game in others" :key="game.id" :to="`/library/${game.id}`" :aria-label="game.title" :title="game.title" class="group grid h-12 w-11 shrink-0 place-items-center">
      <span class="card transition-transform group-hover:-translate-y-0.5" :style="{ background: `var(--card-${game.cardColor})` }">
        <img v-if="game.coverUrl" :src="coverSrc(game)" alt="" loading="lazy">
        <span v-else>{{ game.title.charAt(0) }}</span>
      </span>
    </RouterLink>
  </nav>
</template>

<style scoped>
.switcher { display: flex; gap: 2px; min-width: 0; padding: 0 8px; overflow-x: auto; background: color-mix(in srgb, var(--face) 68%, black); }
.card { width: 27px; height: 35px; padding: 6px 3px 4px; border-radius: 3px 7px 3px 3px; box-shadow: 0 0 0 1px rgb(255 255 255 / 45%); }
.card img, .card span { display: grid; place-items: center; width: 100%; height: 100%; border-radius: 1px; object-fit: cover; object-position: top; background: white; color: #16191c; font-size: 13px; font-weight: 850; line-height: 1; text-transform: uppercase; }
</style>
