<script setup lang="ts">
import { computed, onUnmounted, ref } from "vue"
import { RouterLink, useRouter } from "vue-router"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { formatHours, t, tn } from "@/i18n"
import { errorCode, errorMessage } from "@/services/libraryService"
import { importSteamGames, listSteamGames } from "@/services/steamService"

type SteamGame = { appId: number; name: string; minutes: number; isInLibrary: boolean }
// The most that the API takes in one request.
const BATCH = 100

const router = useRouter()
const games = useRequest((signal: AbortSignal) => listSteamGames(signal))
games.run()
onUnmounted(games.cancel)

const search = ref("")
const chosen = ref<number[]>([])
const isImporting = ref(false)
const done = ref(0)
const failure = ref("")

const available = computed(() => (games.data.value as SteamGame[] | null)
  ?.filter(({ isInLibrary }) => !isInLibrary).sort((one, other) => other.minutes - one.minutes))
const alreadyThere = computed(() => (games.data.value?.length ?? 0) - (available.value?.length ?? 0))
const shown = computed(() => available.value?.filter(({ name }) => name.toLowerCase().includes(search.value.trim().toLowerCase())))
const areAllChosen = computed(() => Boolean(shown.value?.length) && shown.value!.every(({ appId }) => chosen.value.includes(appId)))

const toggleAll = () => {
  const ids = shown.value!.map(({ appId }) => appId)
  chosen.value = areAllChosen.value
    ? chosen.value.filter((id) => !ids.includes(id))
    : [...new Set([...chosen.value, ...ids])]
}

const submit = async () => {
  isImporting.value = true
  failure.value = ""
  done.value = 0
  let added = 0
  try {
    while (chosen.value.length) {
      const batch = chosen.value.slice(0, BATCH)
      added += (await importSteamGames(batch)).added
      // Finished games leave the choice, so trying again sends only what is missing.
      chosen.value = chosen.value.slice(BATCH)
      done.value += batch.length
    }
    toast.success(tn("import.added", added))
    await router.push("/library")
  } catch (error) {
    failure.value = errorMessage(error)
    if (added) await games.run()
  } finally {
    isImporting.value = false
  }
}
</script>

<template>
  <section class="mx-auto w-full max-w-[1000px] px-4 py-8 sm:px-8">
    <h1 class="text-4xl font-black sm:text-5xl">{{ t('import.title') }}</h1>
    <p class="mt-2 mb-8 max-w-prose text-lg text-muted-foreground">{{ t('import.lede') }}</p>

    <Notice v-if="games.error.value" variant="error" class="mb-6">
      {{ errorMessage(games.error.value) }}
      <template #action>
        <Button v-if="errorCode(games.error.value) === 'steam_not_linked'" as-child variant="outline"><RouterLink to="/profile?tab=account">{{ t('steam.toAccount') }}</RouterLink></Button>
        <Button v-else-if="games.error.value.response?.status === 401" as-child variant="outline"><RouterLink to="/login">{{ t('nav.signIn') }}</RouterLink></Button>
        <Button v-else variant="outline" @click="games.run()">{{ t('actions.retry') }}</Button>
      </template>
    </Notice>

    <div v-if="!available && games.isSlow.value" class="grid gap-3" aria-busy="true">
      <p class="sr-only" role="status">{{ t('common.loading') }}</p>
      <Skeleton v-for="slot in 6" :key="slot" class="h-14" />
    </div>
    <div v-else-if="available && !available.length" class="grid justify-items-start gap-4">
      <p>{{ t(alreadyThere ? 'import.allThere' : 'import.none') }}</p>
      <Button as-child size="lg"><RouterLink to="/library">{{ t('steam.toLibrary') }}</RouterLink></Button>
    </div>

    <form v-else-if="available" class="grid gap-4" @submit.prevent="submit">
      <div class="flex flex-wrap items-end gap-3">
        <div class="grid min-w-52 flex-1 gap-1.5">
          <Label for="import-search">{{ t('steam.search') }}</Label>
          <Input id="import-search" v-model="search" type="search" autocomplete="off" class="h-11 bg-card" @keydown.enter.prevent />
        </div>
        <Button type="button" variant="outline" size="lg" class="h-11" :disabled="isImporting || !shown?.length" @click="toggleAll">{{ areAllChosen ? t('import.clearShown') : tn('import.chooseShown', shown?.length ?? 0) }}</Button>
      </div>
      <p v-if="alreadyThere" class="text-sm text-muted-foreground">{{ tn('import.hidden', alreadyThere) }}</p>

      <fieldset v-if="shown?.length" :disabled="isImporting">
        <legend class="sr-only">{{ t('import.title') }}</legend>
        <div class="divide-y rounded-lg border bg-card">
          <label v-for="game in shown" :key="game.appId" class="flex min-h-14 cursor-pointer items-center gap-3 px-4 py-2 hover:bg-muted">
            <input v-model="chosen" type="checkbox" :value="game.appId" class="size-5 shrink-0 accent-primary">
            <span class="min-w-0 grow font-semibold wrap-anywhere">{{ game.name }}</span>
            <span class="whitespace-nowrap text-muted-foreground">{{ formatHours(game.minutes) }}</span>
          </label>
        </div>
      </fieldset>
      <p v-else role="status">{{ t('steam.noMatch') }}</p>

      <div class="sticky bottom-0 grid gap-3 border-t bg-background py-4">
        <Notice v-if="failure" variant="error">{{ failure }}</Notice>
        <div class="flex flex-wrap items-center justify-between gap-3">
          <p role="status">{{ isImporting ? t('import.progress', { done, total: done + chosen.length }) : tn('import.chosen', chosen.length) }}</p>
          <Button type="submit" size="lg" :disabled="isImporting || !chosen.length">{{ t(isImporting ? 'add.submitting' : 'import.submit') }}</Button>
        </div>
      </div>
    </form>
  </section>
</template>
