<script setup lang="ts">
import { computed, nextTick, onUnmounted, reactive, ref, watch } from "vue"
import { RouterLink } from "vue-router"
import { useDebounceFn } from "@vueuse/core"
import { PlusIcon, TriangleAlertIcon } from "lucide-vue-next"
import LevelBar from "@/components/game/LevelBar.vue"
import MemoryCard from "@/components/game/MemoryCard.vue"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Notice } from "@/components/ui/notice"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { formatNumber, formatAge, formatHours, t, tn } from "@/i18n"
import { coverSrc, errorMessage, getPlayerProgress, listGames } from "@/services/libraryService"
import CoverUpload from "./CoverUpload.vue"
import { GENRES, STATUSES } from "./options"

const NO_FILTERS = { search: "", status: "all", genre: "all" }
const filters = reactive({ ...NO_FILTERS, sort: "recent" })
const page = ref(1)

const games = useRequest(async (pageNumber: number, signal: AbortSignal) => {
  const answer = await listGames({ ...filters, page: pageNumber }, signal)
  const previous = pageNumber > 1 ? games.data.value?.items ?? [] : []
  return { total: answer.total, items: [...previous, ...answer.items] }
})
const player = useRequest((signal: AbortSignal) => getPlayerProgress(signal))

let askedPage = 1
const load = async (pageNumber = 1) => {
  askedPage = pageNumber
  await games.run(pageNumber)
  if (!games.error.value) page.value = pageNumber
}
const search = useDebounceFn(() => load(), 300)

load()
player.run()
watch(() => filters.search, search)
watch(() => [filters.status, filters.genre, filters.sort], () => load())
onUnmounted(() => {
  games.cancel()
  player.cancel()
})

const clearFilters = () => Object.assign(filters, NO_FILTERS)

/** The address of each image that did not load, by game. */
const failedCovers = reactive<Record<number, string>>({})
const needsCover = (game: any) => !game.coverUrl || failedCovers[game.id] === coverSrc(game)

const updateCover = async (answer: any) => {
  const data = games.data.value
  if (!data) return
  const item = document.getElementById(`game-${answer.id}`)
  const hadFocus = item?.parentElement?.contains(document.activeElement)
  games.data.value = {
    ...data,
    items: data.items.map((game: any) => (game.id === answer.id ? { ...game, coverUrl: answer.coverUrl, hasOwnCover: answer.hasOwnCover } : game)),
  }
  // A read that began before the change would bring the old value back, so it starts again.
  if (games.isPending.value) load(askedPage)
  await nextTick()
  // The button goes away with the image, so the focus moves to the card.
  if (hadFocus && item && !item.parentElement!.contains(document.activeElement)) item.focus()
}

const items = computed(() => games.data.value?.items ?? [])
const total = computed(() => games.data.value?.total ?? 0)
const isFiltered = computed(() => Boolean(filters.search.trim()) || filters.status !== "all" || filters.genre !== "all")
const isEmpty = computed(() => games.data.value && !items.value.length && !isFiltered.value && !games.isPending.value)
</script>

<template>
  <section class="mx-auto w-full max-w-[1200px] px-4 py-8 sm:px-8">
    <header class="mb-6 flex flex-wrap items-end justify-between gap-4">
      <div>
        <h1 class="text-4xl font-black sm:text-5xl">{{ t('library.title') }}</h1>
        <p v-if="games.data.value && !isEmpty" class="mt-2 text-lg text-muted-foreground" role="status">
          {{ tn('library.games', total) }}<template v-if="player.data.value">, {{ tn('library.achievements', player.data.value.completed) }}</template>
        </p>
      </div>
    </header>

    <div v-if="isEmpty" class="rack">
      <div class="hole col-span-2 grid content-center justify-items-start gap-4 p-6">
        <h2 class="text-2xl font-extrabold">{{ t('library.emptyTitle') }}</h2>
        <p>{{ t('library.emptyBody') }}</p>
        <Button as-child size="lg">
          <RouterLink :to="{ name: 'addGame' }"><PlusIcon aria-hidden="true" />{{ t('library.emptyAction') }}</RouterLink>
        </Button>
        <RouterLink to="/library/import" class="link">{{ t('import.link') }}</RouterLink>
      </div>
      <div v-for="hole in 2" :key="hole" class="hole hidden aspect-[240/308] sm:block" aria-hidden="true" />
    </div>

    <template v-else>
      <LevelBar
        v-if="player.data.value"
        class="mb-6 max-w-2xl"
        :level="player.data.value.level"
        :xp-in-level="player.data.value.xpInLevel"
        :xp-for-next-level="player.data.value.xpForNextLevel"
      />
      <Skeleton v-else-if="player.isSlow.value" class="mb-6 h-[84px] max-w-2xl" />

      <div class="mb-5 flex flex-wrap items-end gap-4">
        <div class="grid min-w-52 flex-1 gap-1.5">
          <Label for="library-search">{{ t('library.search') }}</Label>
          <Input id="library-search" v-model="filters.search" type="search" maxlength="200" class="h-11 bg-card" />
        </div>
        <div class="grid min-w-36 flex-1 gap-1.5 sm:flex-none">
          <Label id="library-status">{{ t('library.status') }}</Label>
          <Select v-model="filters.status">
            <SelectTrigger class="!h-11 w-full bg-card" aria-labelledby="library-status"><SelectValue /></SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{{ t('common.all') }}</SelectItem>
              <SelectItem v-for="status in STATUSES" :key="status" :value="status">{{ t(`status.${status}`) }}</SelectItem>
            </SelectContent>
          </Select>
        </div>
        <div class="grid min-w-36 flex-1 gap-1.5 sm:flex-none">
          <Label id="library-genre">{{ t('library.genre') }}</Label>
          <Select v-model="filters.genre">
            <SelectTrigger class="!h-11 w-full bg-card" aria-labelledby="library-genre"><SelectValue /></SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{{ t('common.all') }}</SelectItem>
              <SelectItem v-for="genre in GENRES" :key="genre" :value="genre">{{ t(`genres.${genre}`) }}</SelectItem>
            </SelectContent>
          </Select>
        </div>
        <div class="grid min-w-44 flex-1 gap-1.5 sm:flex-none">
          <Label id="library-sort">{{ t('library.sort') }}</Label>
          <Select v-model="filters.sort">
            <SelectTrigger class="!h-11 w-full bg-card" aria-labelledby="library-sort"><SelectValue /></SelectTrigger>
            <SelectContent>
              <SelectItem value="recent">{{ t('library.sortRecent') }}</SelectItem>
              <SelectItem value="hours">{{ t('library.sortHours') }}</SelectItem>
              <SelectItem value="title">{{ t('library.sortTitle') }}</SelectItem>
            </SelectContent>
          </Select>
        </div>
      </div>

      <div v-if="games.error.value && !games.data.value" role="alert" class="flex gap-4 rounded-lg bg-muted p-6">
        <TriangleAlertIcon class="size-9 shrink-0 text-destructive" aria-hidden="true" />
        <div class="grid justify-items-start gap-3">
          <h2 class="text-2xl font-extrabold">{{ t('library.errorTitle') }}</h2>
          <p>{{ errorMessage(games.error.value) }} {{ t('library.errorBody') }}</p>
          <Button v-if="games.error.value.response?.status === 401" as-child size="lg">
            <RouterLink to="/login">{{ t('nav.signIn') }}</RouterLink>
          </Button>
          <Button v-else size="lg" @click="load()">{{ t('actions.retry') }}</Button>
        </div>
      </div>

      <template v-else>
        <Notice v-if="games.error.value" variant="warning" class="mb-4">
          {{ t('library.staleError') }}
          <template #action><Button variant="outline" @click="load(1)">{{ t('actions.retry') }}</Button></template>
        </Notice>

        <div v-if="games.data.value && !items.length" class="grid justify-items-start gap-3 rounded-lg bg-muted p-6">
          <h2 class="text-2xl font-extrabold">{{ t('library.noMatchTitle') }}</h2>
          <p>{{ t('library.noMatchBody') }}</p>
          <Button size="lg" @click="clearFilters">{{ t('actions.clearFilters') }}</Button>
        </div>

        <ul v-else-if="items.length" class="rack" :aria-busy="games.isSlow.value">
          <li v-for="game in items" :key="game.id" class="grid min-w-0 content-start gap-3">
            <div class="hole relative p-[7%]">
              <RouterLink :id="`game-${game.id}`" :to="`/library/${game.id}`" class="block rounded-lg outline-offset-4 transition-transform hover:-translate-y-1 motion-reduce:transition-none">
                <MemoryCard
                  :title="game.title"
                  :color="game.cardColor"
                  :cover-url="coverSrc(game)"
                  @cover-failed="failedCovers[game.id] = coverSrc(game)"
                  :completed="game.progress.completed"
                  :total="game.progress.total"
                />
              </RouterLink>
              <CoverUpload
                v-if="needsCover(game)" :game-id="game.id" :title="game.title" :update="updateCover"
                class="pointer-events-none absolute inset-x-[10%] top-[36%] flex justify-center"
              />
            </div>
            <dl class="facts">
              <div><dt>{{ t('library.status') }}</dt><dd>{{ t(`status.${game.status}`) }}</dd></div>
              <div><dt>{{ t('library.hours') }}</dt><dd>{{ formatHours(game.playTime.minutes) }}</dd></div>
              <div>
                <dt>{{ t('library.achievements') }}</dt>
                <dd>{{ game.progress.total ? `${formatNumber(game.progress.completed)}/${formatNumber(game.progress.total)}` : t('library.noAchievements') }}</dd>
              </div>
              <div><dt>{{ t('library.lastSave') }}</dt><dd>{{ game.progress.lastSaveAt ? formatAge(game.progress.lastSaveAt) : t('library.none') }}</dd></div>
            </dl>
          </li>
        </ul>

        <div v-else-if="games.isSlow.value" aria-busy="true">
          <p class="sr-only" role="status">{{ t('common.loading') }}</p>
          <div class="rack">
            <div v-for="slot in 8" :key="slot" class="grid content-start gap-3">
              <div class="hole p-[7%]"><Skeleton class="aspect-[240/308]" /></div>
              <Skeleton class="h-[86px]" />
            </div>
          </div>
        </div>

        <div v-if="items.length < total" class="mt-6 flex justify-center">
          <Button variant="outline" size="lg" :disabled="games.isPending.value" @click="load(page + 1)">{{ t('actions.loadMore') }}</Button>
        </div>
      </template>
    </template>
  </section>
</template>

<style scoped>
.rack { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 1rem 0.75rem; padding: 0.75rem; border-radius: 14px; background: var(--tray); box-shadow: inset 0 5px 0 var(--tray-dark), inset 0 -3px 0 var(--tray-lit); }
.hole { border-radius: 14px; background: var(--tray-hole); box-shadow: inset 0 4px 0 var(--tray-dark), inset 0 -2px 0 var(--tray-lit); }
.facts { display: grid; gap: 2px; padding-inline: 4px; font-size: 13px; }
.facts > div { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 0 8px; }
.facts dd { font-weight: 700; text-align: right; }
@media (min-width: 700px) {
  .rack { grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 1.5rem; padding: 1.5rem; }
  .facts { font-size: 14px; }
}
@media (min-width: 1000px) { .rack { grid-template-columns: repeat(4, minmax(0, 1fr)); } }
</style>
