<script setup lang="ts">
import { computed, nextTick, onUnmounted, reactive, ref } from "vue"
import { RouterLink, useRouter } from "vue-router"
import { toast } from "vue-sonner"
import MemoryCard from "@/components/game/MemoryCard.vue"
import SaveDropzone from "@/components/game/SaveDropzone.vue"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { t, tn } from "@/i18n"
import {
  MAX_SAVE_BYTES, createGame, errorCode, errorMessage, identifySave, searchCatalog, setHours, uploadSave,
} from "@/services/libraryService"
import { CARD_COLORS, GENRES, STATUSES } from "./options"

const router = useRouter()
const query = ref("")
const save = ref<File | null>(null)
const saveError = ref("")
const form = reactive({
  title: "", releaseDate: "", description: "", genres: [] as string[], cardColor: "slate", status: "playing",
  hours: "", minutes: "", catalogId: null as number | null, coverUrl: null as string | null,
})
const errors = reactive({ title: "", releaseDate: "", hours: "" })

/* The save: read once to find out the game, stored only at the end. */
const identity = useRequest((file: File, signal: AbortSignal) => identifySave(file, { signal }))
const catalog = useRequest((title: string, signal: AbortSignal) => searchCatalog(title, signal))

const chooseSave = async (file: File) => {
  removeSave()
  if (!file.size) return void (saveError.value = t("add.emptyFile"))
  if (file.size > MAX_SAVE_BYTES) return void (saveError.value = t("add.tooLarge"))
  save.value = file
  await identity.run(file)
  if (save.value !== file) return
  if (identity.error.value) {
    saveError.value = errorMessage(identity.error.value)
    save.value = null
    return
  }
  const title = identity.data.value?.gameTitle
  if (title && !form.title) {
    query.value = title
    form.title = title
    await find()
  }
}

const removeSave = () => {
  identity.cancel()
  identity.data.value = null
  save.value = null
  saveError.value = ""
}

/* The catalogue only fills in the form. Everything can still be edited. */
const find = async () => {
  if (query.value.trim()) await catalog.run(query.value.trim())
}

const choose = (game: any) => {
  Object.assign(form, {
    title: game.title, description: game.description, genres: [...game.genres],
    releaseDate: game.releaseDate ?? "", catalogId: game.id, coverUrl: game.coverUrl,
  })
  errors.title = ""
}

const minutes = computed(() => Number(form.hours || 0) * 60 + Number(form.minutes || 0))

const validate = () => {
  const hours = Number(form.hours || 0)
  const extra = Number(form.minutes || 0)
  const areHoursValid = [hours, extra].every((value) => Number.isInteger(value) && value >= 0) && extra < 60 && minutes.value <= 6_000_000
  errors.title = form.title.trim() ? "" : t("add.titleRequired")
  errors.hours = areHoursValid ? "" : t("add.hoursInvalid")
  errors.releaseDate = dateInput.value?.validity.badInput ? t("add.dateInvalid") : ""
  return !errors.title && !errors.hours && !errors.releaseDate
}

/* Saving has up to three steps. A failure keeps the finished ones, so trying again never repeats them. */
const createdId = ref<number | null>(null)
const areHoursSaved = ref(false)
const isSaving = ref(false)
const uploaded = ref<number | null>(null)
const failure = ref("")
const dateInput = ref<HTMLInputElement | null>(null)
let upload: AbortController | null = null

const focusFirstError = async () => {
  await nextTick()
  document.querySelector<HTMLElement>("[aria-invalid='true']")?.focus()
}

const submit = async () => {
  if (isSaving.value) return
  if (createdId.value === null && !validate()) return focusFirstError()
  isSaving.value = true
  failure.value = ""
  try {
    if (createdId.value === null) {
      const { title, description, genres, cardColor, status, catalogId } = form
      const game = await createGame({ title, description, genres, cardColor, status, catalogId, releaseDate: form.releaseDate || null })
      createdId.value = game.id
    }
    if (minutes.value && !areHoursSaved.value) {
      await setHours(createdId.value, minutes.value)
      areHoursSaved.value = true
    }
    let unlocked = 0
    if (save.value) {
      upload = new AbortController()
      uploaded.value = 0
      const stored = await uploadSave(createdId.value, save.value, {
        signal: upload.signal, onProgress: (ratio: number) => { uploaded.value = ratio },
      })
      unlocked = stored.unlocked.length
    }
    toast.success(t("add.done", { game: form.title.trim() }), { description: unlocked ? tn("add.unlocked", unlocked) : undefined })
    await router.push({ name: "library" })
  } catch (error) {
    if (errorCode(error) === "title_taken") {
      errors.title = errorMessage(error)
      await focusFirstError()
    } else {
      failure.value = errorMessage(error)
    }
  } finally {
    isSaving.value = false
    uploaded.value = null
    upload = null
  }
}

onUnmounted(() => {
  identity.cancel()
  catalog.cancel()
  upload?.abort()
})
</script>

<template>
  <section class="mx-auto w-full max-w-[1000px] px-4 py-8 sm:px-8">
    <h1 class="text-4xl font-black sm:text-5xl">{{ t('add.title') }}</h1>
    <p class="mt-2 mb-8 text-lg text-muted-foreground">{{ t('add.lede') }}</p>

    <div class="grid gap-10">
      <section class="grid gap-3" aria-labelledby="add-save">
        <h2 id="add-save" class="text-2xl font-extrabold">{{ t('add.saveTitle') }}</h2>
        <SaveDropzone :file="save" :busy="identity.isPending.value" :disabled="isSaving" @choose="chooseSave" @remove="removeSave" />
        <Notice v-if="saveError" variant="error">{{ saveError }}</Notice>
        <Notice v-else-if="identity.data.value?.gameTitle" variant="success">{{ t('add.recognised', { game: identity.data.value.gameTitle }) }}</Notice>
        <Notice v-else-if="identity.data.value" variant="warning">{{ t('add.unknown') }}</Notice>
      </section>

      <section v-if="createdId === null" class="grid gap-3" aria-labelledby="add-find">
        <h2 id="add-find" class="text-2xl font-extrabold">{{ t('add.findTitle') }}</h2>
        <form class="flex flex-wrap items-end gap-3" role="search" @submit.prevent="find">
          <div class="grid min-w-52 flex-1 gap-1.5">
            <Label for="add-query">{{ t('add.findLabel') }}</Label>
            <Input id="add-query" v-model="query" type="search" maxlength="200" class="h-11 bg-card" />
          </div>
          <Button type="submit" size="lg" class="h-11" :disabled="catalog.isPending.value">{{ t('add.find') }}</Button>
        </form>
        <Notice v-if="catalog.error.value" variant="error">
          {{ errorMessage(catalog.error.value) }} {{ t('add.byHand') }}
          <template #action><Button variant="outline" @click="find">{{ t('actions.retry') }}</Button></template>
        </Notice>
        <div v-else-if="catalog.isSlow.value" class="results" aria-busy="true">
          <p class="sr-only" role="status">{{ t('common.loading') }}</p>
          <Skeleton v-for="slot in 5" :key="slot" class="h-[76px]" />
        </div>
        <Notice v-else-if="catalog.data.value && !catalog.data.value.length" variant="warning">{{ t('add.noResults') }}</Notice>
        <ul v-else-if="catalog.data.value" class="results" :aria-label="t('add.results')">
          <li v-for="game in catalog.data.value" :key="game.id">
            <button
              type="button"
              class="flex min-h-[76px] w-full items-center gap-3 rounded-md border bg-card p-2 text-left hover:bg-muted aria-pressed:border-primary aria-pressed:shadow-[inset_0_0_0_1px_var(--primary)]"
              :aria-pressed="form.catalogId === game.id"
              @click="choose(game)"
            >
              <img v-if="game.coverUrl" :src="game.coverUrl" alt="" width="44" height="60" loading="lazy" referrerpolicy="no-referrer" class="h-[60px] w-11 shrink-0 rounded-sm object-cover">
              <span v-else class="h-[60px] w-11 shrink-0 rounded-sm bg-border" />
              <span class="min-w-0">
                <strong class="line-clamp-2 leading-tight">{{ game.title }}</strong>
                <span class="text-sm text-muted-foreground">
                  {{ game.releaseDate?.slice(0, 4) }}<template v-if="form.catalogId === game.id">{{ game.releaseDate ? ', ' : '' }}{{ t('add.chosen') }}</template>
                </span>
              </span>
            </button>
          </li>
        </ul>
      </section>

      <form class="grid gap-6" novalidate @submit.prevent="submit">
        <h2 class="text-2xl font-extrabold">{{ t('add.detailsTitle') }}</h2>
        <div class="grid items-start gap-8 md:grid-cols-[240px_minmax(0,1fr)]">
          <div class="mx-auto w-full max-w-[240px]">
            <MemoryCard :title="form.title.trim() || t('add.untitled')" :color="form.cardColor" :cover-url="form.coverUrl" />
          </div>
          <fieldset class="grid min-w-0 gap-5" :disabled="isSaving || createdId !== null">
            <div class="grid gap-1.5">
              <Label for="add-title">{{ t('add.name') }}</Label>
              <Input id="add-title" v-model="form.title" maxlength="200" class="h-11 bg-card" :aria-invalid="Boolean(errors.title)" aria-describedby="add-title-error" @update:model-value="errors.title = ''" />
              <p v-if="errors.title" id="add-title-error" role="alert" class="text-sm font-semibold text-destructive">{{ errors.title }}</p>
            </div>
            <div class="grid gap-5 sm:grid-cols-2">
              <div class="grid gap-1.5">
                <Label for="add-date">{{ t('add.date') }}</Label>
                <input id="add-date" ref="dateInput" v-model="form.releaseDate" type="date" max="9999-12-31" class="h-11 rounded-md border border-input bg-card px-3 text-sm" :aria-invalid="Boolean(errors.releaseDate)" aria-describedby="add-date-error">
                <p v-if="errors.releaseDate" id="add-date-error" role="alert" class="text-sm font-semibold text-destructive">{{ errors.releaseDate }}</p>
              </div>
              <div class="grid gap-1.5">
                <Label for="add-status">{{ t('add.status') }}</Label>
                <select id="add-status" v-model="form.status" class="h-11 rounded-md border border-input bg-card px-3 text-sm">
                  <option v-for="status in STATUSES" :key="status" :value="status">{{ t(`status.${status}`) }}</option>
                </select>
              </div>
            </div>
            <fieldset>
              <legend class="mb-1.5 text-sm font-medium">{{ t('add.genres') }}</legend>
              <div class="flex flex-wrap gap-2">
                <label v-for="genre in GENRES" :key="genre" class="chip">
                  <input v-model="form.genres" type="checkbox" :value="genre" class="sr-only">{{ t(`genres.${genre}`) }}
                </label>
              </div>
            </fieldset>
            <div class="grid gap-1.5">
              <Label for="add-about">{{ t('add.about') }}</Label>
              <textarea id="add-about" v-model="form.description" rows="4" maxlength="4000" class="rounded-md border border-input bg-card px-3 py-2 text-sm" />
            </div>
            <fieldset>
              <legend class="mb-1.5 text-sm font-medium">{{ t('add.color') }}</legend>
              <div class="flex flex-wrap gap-3">
                <label v-for="color in CARD_COLORS" :key="color" class="swatch" :style="{ '--swatch': `var(--card-${color})` }" :title="t(`colors.${color}`)">
                  <input v-model="form.cardColor" type="radio" name="card-color" :value="color" class="sr-only"><span class="sr-only">{{ t(`colors.${color}`) }}</span>
                </label>
              </div>
            </fieldset>
            <fieldset>
              <legend class="mb-1.5 text-sm font-medium">{{ t('add.hoursTitle') }}</legend>
              <div class="flex flex-wrap gap-4">
                <div class="grid gap-1.5">
                  <Label for="add-hours">{{ t('add.hours') }}</Label>
                  <Input id="add-hours" v-model="form.hours" type="number" min="0" max="100000" inputmode="numeric" class="h-11 w-32 bg-card" :aria-invalid="Boolean(errors.hours)" aria-describedby="add-hours-hint" />
                </div>
                <div class="grid gap-1.5">
                  <Label for="add-minutes">{{ t('add.minutes') }}</Label>
                  <Input id="add-minutes" v-model="form.minutes" type="number" min="0" max="59" inputmode="numeric" class="h-11 w-32 bg-card" :aria-invalid="Boolean(errors.hours)" aria-describedby="add-hours-hint" />
                </div>
              </div>
              <p id="add-hours-hint" class="mt-1.5 text-sm" :class="errors.hours ? 'font-semibold text-destructive' : 'text-muted-foreground'" :role="errors.hours ? 'alert' : undefined">
                {{ errors.hours || t('add.hoursHint') }}
              </p>
            </fieldset>
          </fieldset>
        </div>

        <Notice v-if="failure" variant="error">{{ createdId === null ? failure : t('add.partial', { reason: failure }) }}</Notice>
        <div class="flex flex-wrap items-center justify-end gap-3">
          <p v-if="uploaded !== null" class="text-sm" role="status">{{ t('add.uploading', { percent: Math.round(uploaded * 100) }) }}</p>
          <Button v-if="uploaded !== null" type="button" variant="outline" size="lg" @click="upload?.abort()">{{ t('actions.cancel') }}</Button>
          <Button v-if="createdId !== null && !isSaving" as-child variant="outline" size="lg">
            <RouterLink :to="{ name: 'library' }">{{ t('add.skipRest') }}</RouterLink>
          </Button>
          <Button type="submit" size="lg" :disabled="isSaving || identity.isPending.value">
            {{ isSaving ? t('add.submitting') : createdId === null ? t('add.submit') : t('add.finish') }}
          </Button>
        </div>
      </form>
    </div>
  </section>
</template>

<style scoped>
.results { display: grid; gap: 0.75rem; grid-template-columns: repeat(auto-fill, minmax(min(280px, 100%), 1fr)); }
.chip { display: inline-flex; align-items: center; min-height: 44px; padding-inline: 14px; border: 1.5px solid var(--input); border-radius: 7px; font-size: 14px; font-weight: 600; cursor: pointer; }
.chip:has(input:checked) { border-color: var(--foreground); background: var(--foreground); color: var(--background); }
.swatch { width: 44px; height: 44px; border-radius: 7px; background: var(--swatch); cursor: pointer; }
.swatch:has(input:checked) { box-shadow: 0 0 0 3px var(--background), 0 0 0 6px var(--foreground); }
.chip:has(input:focus-visible), .swatch:has(input:focus-visible) { outline: 3px solid var(--ring); outline-offset: 3px; }
</style>
