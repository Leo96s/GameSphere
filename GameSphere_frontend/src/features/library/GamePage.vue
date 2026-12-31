<script setup lang="ts">
import { computed, onUnmounted, ref, useId, watch } from "vue"
import { RouterLink } from "vue-router"
import { ArrowLeftIcon, UploadIcon } from "lucide-vue-next"
import LevelBar from "@/components/game/LevelBar.vue"
import MemoryCard from "@/components/game/MemoryCard.vue"
import ProgressCells from "@/components/game/ProgressCells.vue"
import { Button, buttonVariants } from "@/components/ui/button"
import { Dialog } from "@/components/ui/dialog"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { Tabs } from "@/components/ui/tabs"
import { useRequest } from "@/composables/useRequest"
import { formatAge, formatHours, formatNumber, t, tn } from "@/i18n"
import {
  MAX_SAVE_BYTES, coverSrc, errorMessage, getAchievements, getGame, getPlayerProgress, listSaves, uploadSave,
} from "@/services/libraryService"
import AchievementRow, { type Achievement } from "./AchievementRow.vue"
import AchievementsTab from "./AchievementsTab.vue"
import CoverUpload from "./CoverUpload.vue"
import DetailsTab from "./DetailsTab.vue"
import GameSwitcher from "./GameSwitcher.vue"
import HoursTab from "./HoursTab.vue"
import RocketLeagueTotals from "./RocketLeagueTotals.vue"
import SavesTab from "./SavesTab.vue"
import StatusSelect from "./StatusSelect.vue"

const props = defineProps<{ id: number }>()

const uploadId = useId()
const tab = ref("achievements")
const tabs = computed(() => ["achievements", "saves", "hours", "details"].map((value) => ({ value, label: t(`game.tabs.${value}`) })))

/* The parts load on their own, so a failure in one does not hide the others. */
const gameRequest = useRequest((signal: AbortSignal) => getGame(props.id, signal))
const achievementsRequest = useRequest((signal: AbortSignal) => getAchievements(props.id, signal))
const savesRequest = useRequest((signal: AbortSignal) => listSaves(props.id, signal))
const requests = [gameRequest, achievementsRequest, savesRequest]
const load = () => Promise.all(requests.map((request) => request.run()))
load()

const game = computed(() => gameRequest.data.value)
const achievements = computed(() => achievementsRequest.data.value)
const saves = computed(() => savesRequest.data.value)
const earnedXp = computed(() => (achievements.value?.items ?? [])
  .reduce((sum: number, item: Achievement) => sum + (item.state === "done" ? item.xp : 0), 0))
const reader = computed(() => saves.value?.find((save: { reader: string | null }) => save.reader)?.reader ?? null)
const partError = computed(() => achievementsRequest.error.value ?? savesRequest.error.value)
/** When the achievements on the page were read, which is what is said when a new read fails. */
const readAt = ref<Date | null>(null)
watch(() => achievementsRequest.data.value, () => { readAt.value = new Date() })
const fileInput = ref<HTMLInputElement | null>(null)
const hasSteam = computed(() => Boolean(achievements.value?.items.some((item: Achievement) => item.metric === "steam")))
/** What a save brings is said another way when the game already has the achievements of Steam. */
const saveText = (key: string) => t(hasSteam.value ? `${key}Steam` : key)
const isGone = computed(() => gameRequest.error.value?.response?.status === 404)

/**
 * Takes from the answer to a change only what that change wrote. Another change can be on its way,
 * and an answer made before it would bring the old value back.
 */
const apply = (answer: any, ...fields: string[]) => {
  // A choice can be answered after the person left the page.
  if (isUnmounted) return
  gameRequest.data.value = { ...game.value, ...Object.fromEntries(fields.map((field) => [field, answer[field]])) }
  // A read that began before the change would bring the old value back, so it starts again.
  if (gameRequest.isPending.value) gameRequest.run()
}
const updateStatus = (answer: unknown) => apply(answer, "status")
const updateColor = (answer: unknown) => apply(answer, "cardColor")
const updateReview = (answer: unknown) => apply(answer, "review")
const updateCover = (answer: unknown) => apply(answer, "coverUrl", "hasOwnCover")
/** Hours can earn achievements. */
const update = (answer: unknown) => {
  if (isUnmounted) return
  apply(answer, "playTime")
  achievementsRequest.run()
}

const failedCover = ref("")
const needsCover = computed(() => !game.value.coverUrl || failedCover.value === coverSrc(game.value))

// Steam achievements are read in the background after a game is chosen, so the page asks again about 3, 8 and 20 s later.
// Every time: achievements on the page only prove that the shared set exists, not that the ones of this person were read.
const STEAM_WAITS = [3000, 5000, 12_000]
const isReadingSteam = ref(false)
let steamTimer: ReturnType<typeof setTimeout> | undefined
const stopWaitingSteam = () => {
  clearTimeout(steamTimer)
  steamTimer = undefined
  isReadingSteam.value = false
}
const waitForSteam = (attempt = 0) => {
  if (isUnmounted) return
  stopWaitingSteam()
  isReadingSteam.value = true
  const timer = setTimeout(async () => {
    await achievementsRequest.run()
    // Stopped or started again while the answer was on its way.
    if (steamTimer !== timer) return
    if (attempt + 1 === STEAM_WAITS.length) stopWaitingSteam()
    else waitForSteam(attempt + 1)
  }, STEAM_WAITS[attempt])
  steamTimer = timer
}
watch(() => props.id, stopWaitingSteam)

const uploaded = ref<number | null>(null)
const uploadError = ref("")
const result = ref<{ unlocked: Achievement[]; reader: string | null } | null>(null)
const player = ref<{ level: number; xpInLevel: number; xpForNextLevel: number } | null>(null)
let upload: AbortController | null = null

const isResultOpen = computed({ get: () => result.value !== null, set: (open) => { if (!open) result.value = null } })
const resultTitle = computed(() => (result.value?.unlocked.length ? tn("game.newAchievements", result.value.unlocked.length) : t("game.saveStored")))
const levelledUp = computed(() => {
  const gained = result.value?.unlocked.reduce((sum, item) => sum + item.xp, 0) ?? 0
  return Boolean(player.value && gained > player.value.xpInLevel)
})

const send = async (event: Event) => {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ""
  if (!file) return
  uploadError.value = ""
  if (!file.size) return void (uploadError.value = t("add.emptyFile"))
  if (file.size > MAX_SAVE_BYTES) return void (uploadError.value = t("add.tooLarge"))

  upload = new AbortController()
  const { signal } = upload
  uploaded.value = 0
  try {
    const stored = await uploadSave(props.id, file, { signal, onProgress: (ratio: number) => { uploaded.value = ratio } })
    // Only for the level in the result. Without it the result still shows.
    player.value = await getPlayerProgress(signal).catch(() => null)
    result.value = stored
  } catch (error) {
    if (!signal.aborted) uploadError.value = errorMessage(error)
  } finally {
    uploaded.value = null
    upload = null
    // Also after a failure: the server can have stored the save before the connection was lost.
    if (!isUnmounted) load()
  }
}

let isUnmounted = false
onUnmounted(() => {
  isUnmounted = true
  stopWaitingSteam()
  requests.forEach((request) => request.cancel())
  upload?.abort()
})
</script>

<template>
  <div v-if="gameRequest.error.value && !game" class="mx-auto w-full max-w-[1200px] px-4 py-8 sm:px-8">
    <div role="alert" class="grid justify-items-start gap-4 rounded-lg bg-muted p-6">
      <h1 class="text-2xl font-extrabold">{{ t('game.errorTitle') }}</h1>
      <p>{{ errorMessage(gameRequest.error.value) }}</p>
      <div class="flex flex-wrap gap-3">
        <Button v-if="gameRequest.error.value.response?.status === 401" as-child size="lg"><RouterLink to="/login">{{ t('nav.signIn') }}</RouterLink></Button>
        <Button v-else-if="!isGone" size="lg" @click="load">{{ t('actions.retry') }}</Button>
        <Button as-child variant="outline" size="lg"><RouterLink to="/library">{{ t('game.back') }}</RouterLink></Button>
      </div>
    </div>
  </div>

  <div v-else-if="!game" aria-busy="true">
    <template v-if="gameRequest.isSlow.value">
      <p class="sr-only" role="status">{{ t('common.loading') }}</p>
      <Skeleton class="h-96 rounded-none" />
      <div class="mx-auto grid max-w-[1200px] gap-4 px-4 py-8 sm:px-8"><Skeleton v-for="slot in 3" :key="slot" class="h-24" /></div>
    </template>
  </div>

  <article v-else>
    <header class="hero" :style="{ '--face': `var(--card-${game.cardColor})`, '--ink': game.cardColor === 'orange' ? 'var(--card-ink-dark)' : 'var(--card-ink)' }">
      <div class="mx-auto max-w-[1200px] px-4 pt-3 pb-8 sm:px-8">
        <div class="mb-3 flex min-h-12 flex-wrap items-center justify-between gap-x-6 gap-y-1">
          <RouterLink to="/library" class="inline-flex min-h-11 items-center gap-2 font-semibold hover:underline"><ArrowLeftIcon class="size-5" aria-hidden="true" />{{ t('library.title') }}</RouterLink>
          <GameSwitcher :game-id="id" />
        </div>
        <div class="grid items-center gap-6 md:grid-cols-[250px_minmax(0,1fr)] md:gap-12">
          <div class="relative w-[170px] md:w-auto">
            <div class="slot rounded-xl p-4" aria-hidden="true">
              <MemoryCard :title="game.title" :color="game.cardColor" :cover-url="coverSrc(game)" :completed="achievements?.completed" :total="achievements?.total" @cover-failed="failedCover = coverSrc(game)" />
            </div>
            <CoverUpload
              v-if="needsCover || game.hasOwnCover" :game-id="id" :title="game.title" :is-change="!needsCover" :update="updateCover"
              :class="['flex justify-center', needsCover ? 'pointer-events-none absolute inset-x-3 top-[36%]' : 'mt-2']"
            />
          </div>
          <div class="grid min-w-0 gap-5">
            <div>
              <h1 class="text-4xl leading-none font-black wrap-anywhere sm:text-6xl">{{ game.title }}</h1>
              <p class="mt-3">{{ game.genres.map((genre: string) => t(`genres.${genre}`)).join(', ') }}</p>
            </div>
            <dl class="grid grid-cols-2 gap-x-10 gap-y-3 sm:flex sm:flex-wrap">
              <div><dt>{{ t('library.hours') }}</dt><dd>{{ formatHours(game.playTime.minutes) }}</dd></div>
              <div>
                <dt>{{ t('library.achievements') }}</dt>
                <dd>{{ achievements ? (achievements.total ? `${formatNumber(achievements.completed)} / ${formatNumber(achievements.total)}` : t('library.noAchievements')) : '-' }}</dd>
              </div>
              <div><dt>{{ t('game.xp') }}</dt><dd>{{ achievements ? formatNumber(earnedXp) : '-' }}</dd></div>
              <div><dt>{{ t('library.lastSave') }}</dt><dd>{{ saves ? (saves.length ? formatAge(saves[0].uploadedAt) : t('library.none')) : '-' }}</dd></div>
            </dl>
            <ProgressCells v-if="achievements?.total" class="!h-7 max-w-xl" :ratio="achievements.completed / achievements.total" />
            <div class="flex flex-wrap items-center gap-3">
              <div>
                <input :id="uploadId" ref="fileInput" type="file" class="peer sr-only" :disabled="uploaded !== null" @change="send">
                <label :for="uploadId" :class="[buttonVariants({ size: 'lg' }), 'upload h-11 cursor-pointer peer-focus-visible:outline-solid peer-focus-visible:outline-3 peer-focus-visible:outline-offset-3 peer-disabled:opacity-60']">
                  <UploadIcon aria-hidden="true" />{{ t('game.upload') }}
                </label>
              </div>
              <StatusSelect :game-id="id" :status="game.status" :update="updateStatus" />
            </div>
          </div>
        </div>
      </div>
    </header>

    <div class="mx-auto max-w-[1200px] px-4 pb-10 sm:px-8">
      <Notice v-if="uploaded !== null" class="mt-5">
        {{ t('add.uploading', { percent: Math.round(uploaded * 100) }) }}
        <template #action><Button variant="outline" @click="upload?.abort()">{{ t('actions.cancel') }}</Button></template>
      </Notice>
      <Notice v-else-if="uploadError" variant="error" class="mt-5">{{ uploadError }}</Notice>
      <Notice v-if="gameRequest.error.value" variant="warning" class="mt-5">
        {{ t('game.staleError') }}
        <template #action><Button variant="outline" @click="load">{{ t('actions.retry') }}</Button></template>
      </Notice>

      <Notice v-if="isReadingSteam" class="mt-5 mb-3">{{ t('game.steamReading') }}</Notice>

      <Tabs v-model="tab" :tabs="tabs" :label="t('game.sections')">
        <template #achievements>
          <Notice v-if="savesRequest.error.value" variant="error" class="mb-5">
            {{ t('game.progressError') }} {{ errorMessage(savesRequest.error.value) }}
            <template #action><Button variant="outline" @click="load">{{ t('actions.retry') }}</Button></template>
          </Notice>
          <!-- Rocket League counts from its matches and typed totals, so no save is asked for here. -->
          <RocketLeagueTotals v-if="game.rocketLeague" :game-id="id" :rocket-league="game.rocketLeague" @changed="load" />
          <template v-if="achievements && (saves || savesRequest.error.value)">
            <Notice v-if="achievements.items.length && saves && !reader && !game.rocketLeague" class="mb-5">{{ saveText(saves.length ? 'game.missingBody' : 'game.emptyBody') }}</Notice>
            <AchievementsTab
              :items="achievements.items" :reader="reader" :outside-steam="achievements.isOutsideSteamAccount"
              :error="achievementsRequest.error.value" :read-at="readAt" :missing-reader="Boolean(saves?.length)" :can-upload="!game.rocketLeague"
              @retry="load" @upload="fileInput?.click()"
            />
          </template>
          <AchievementsTab
            v-else-if="achievementsRequest.error.value || achievementsRequest.isSlow.value || savesRequest.isSlow.value"
            :items="null" :reader="null" :error="achievementsRequest.error.value" @retry="load"
          />
        </template>
        <template #saves>
          <Notice v-if="partError" variant="error" class="mb-5">
            {{ t('game.progressError') }} {{ errorMessage(partError) }}
            <template #action><Button variant="outline" @click="load">{{ t('actions.retry') }}</Button></template>
          </Notice>
          <template v-if="achievements && saves">
            <SavesTab v-if="saves.length" :game-id="id" :saves="saves" @changed="load" />
            <div v-else class="grid max-w-2xl gap-3">
              <h2 class="text-2xl font-extrabold">{{ t('game.emptyTitle') }}</h2>
              <p>{{ saveText('game.emptyBody') }}</p>
              <p class="text-sm text-muted-foreground">{{ t('add.limit') }}</p>
            </div>
          </template>
          <div v-else-if="achievementsRequest.isSlow.value || savesRequest.isSlow.value" class="grid gap-4" aria-busy="true">
            <p class="sr-only" role="status">{{ t('common.loading') }}</p>
            <Skeleton v-for="slot in 3" :key="slot" class="h-24" />
          </div>
        </template>
        <template #hours><HoursTab :game-id="id" :play-time="game.playTime" :update="update" :steam-chosen="() => waitForSteam()" /></template>
        <template #details><DetailsTab :game="game" :update-color="updateColor" :update-review="updateReview" /></template>
      </Tabs>
    </div>

    <Dialog v-model:open="isResultOpen" :title="resultTitle">
      <template v-if="result">
        <div v-if="result.unlocked.length" class="ach">
          <ul class="ach-rows max-h-72 overflow-y-auto p-2" :aria-label="resultTitle">
            <AchievementRow v-for="item in result.unlocked" :key="item.id" :achievement="item" />
          </ul>
        </div>
        <p v-else>{{ result.reader ? t('game.nothingNew') : saveText('game.missingBody') }}</p>
        <p v-if="levelledUp && player" class="text-lg font-extrabold">{{ t('game.levelUp', { level: player.level }) }}</p>
        <LevelBar v-if="player" :level="player.level" :xp-in-level="player.xpInLevel" :xp-for-next-level="player.xpForNextLevel" />
      </template>
      <template #footer><Button size="lg" @click="isResultOpen = false">{{ t('actions.close') }}</Button></template>
    </Dialog>
  </article>
</template>

<style scoped>
.hero { --cell-edge: var(--card-ink-dark); background: var(--face); color: var(--ink); border-bottom: 8px solid color-mix(in srgb, var(--face) 68%, black); }
.hero :focus-visible, .hero :deep(:focus-visible) { outline-color: var(--ink); }
.slot { background: color-mix(in srgb, var(--face) 66%, black); }
.hero dt { font-size: 14px; }
.hero dd { font-size: 25px; font-weight: 780; font-stretch: 116%; line-height: 1.2; }
.upload { outline-color: var(--ink); background: var(--ink); color: color-mix(in srgb, var(--face) 60%, black); }
.upload:hover { background: color-mix(in srgb, var(--ink) 90%, var(--face)); }
</style>
