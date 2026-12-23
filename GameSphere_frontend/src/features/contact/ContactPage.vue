<script setup lang="ts">
import { computed, nextTick, onUnmounted, reactive, ref, useId, watch } from "vue"
import { RouterLink, useRoute } from "vue-router"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Label } from "@/components/ui/label"
import { Notice } from "@/components/ui/notice"
import { useRequest } from "@/composables/useRequest"
import { formatBytes, formatDate, t } from "@/i18n"
import { listAllGames, sendMessage } from "@/services/contactService"
import { errorCode, errorMessage, listSaves } from "@/services/libraryService"

/** A message to the owner of the site. `?game=ID&save=ID` fills in a save that does not work. */
const SUBJECTS = ["save", "bug", "suggestion"]
const MIN_LENGTH = 10
const MAX_LENGTH = 2000

type Game = { id: number; title: string }
type Save = { id: number; version: number; fileName: string; sizeBytes: number; uploadedAt: string }

const route = useRoute()
const id = useId()
const form = reactive({ subject: "save", gameId: null as number | null, saveId: null as number | null, message: "", includeSave: false })
const errors = reactive({ game: "", message: "" })

const games = useRequest((signal: AbortSignal) => listAllGames(signal))
const saves = useRequest((gameId: number, signal: AbortSignal) => listSaves(gameId, signal))
const save = computed<Save | undefined>(() => saves.data.value?.find((item: Save) => item.id === form.saveId))

/* The version asked for in the address, kept for the next try while the game is the same. */
let requested: { game: number; save: number } | null = null
let hasChosenSubject = false

const chooseGame = async () => {
  if (requested?.game !== form.gameId) requested = null
  errors.game = ""
  form.saveId = null
  saves.cancel()
  saves.data.value = null
  saves.error.value = null
  if (!form.gameId) return
  await saves.run(form.gameId)
  const wanted = requested?.save
  if (saves.data.value?.some((item: Save) => item.id === wanted)) form.saveId = wanted!
}

const prefill = async () => {
  const wanted = Number(route.query.game)
  if (!games.data.value?.some((game: Game) => game.id === wanted)) return
  if (!hasChosenSubject) form.subject = "save"
  form.gameId = wanted
  requested = { game: wanted, save: Number(route.query.save) }
  await chooseGame()
}

const loadGames = async () => {
  await games.run()
  if (!form.gameId) await prefill()
}
loadGames()
watch(() => route.query, prefill)

const isSending = ref(false)
const isSent = ref(false)
const isTooLarge = ref(false)
const failure = ref("")
const formElement = ref<HTMLFormElement | null>(null)
const outcome = ref<HTMLElement | null>(null)
let isUnmounted = false
onUnmounted(() => {
  isUnmounted = true
  games.cancel()
  saves.cancel()
})

// The permission is for one choice, and an old answer says nothing about a new one.
watch(() => [form.subject, form.gameId, form.saveId], () => {
  form.includeSave = false
  isTooLarge.value = false
  failure.value = ""
})

/* Sending before the versions arrive would leave out the one that was asked for. */
const isReadingSaves = computed(() => form.subject === "save" && saves.isPending.value)

/** Refusals that certainly came before the email. After anything else it may have left. */
const CERTAIN_STATUSES = [400, 401, 403, 404, 413, 429]
const CERTAIN_CODES = ["contact_unavailable", "contact_busy"]
const describeFailure = (error: any) =>
  CERTAIN_STATUSES.includes(error?.response?.status) || CERTAIN_CODES.includes(errorCode(error))
    ? t("contact.notSent", { reason: errorMessage(error) })
    : t("errors.contact_unconfirmed")

const validate = () => {
  errors.game = form.subject === "save" && !form.gameId ? t("contact.gameRequired") : ""
  const length = form.message.trim().length
  errors.message = length < MIN_LENGTH || length > MAX_LENGTH ? t("contact.messageInvalid") : ""
  return !errors.game && !errors.message
}

const send = async (includeSave = form.includeSave) => {
  if (isSending.value || isReadingSaves.value) return
  if (!validate()) {
    await nextTick()
    formElement.value?.querySelector<HTMLElement>("[aria-invalid='true']")?.focus()
    return
  }
  isSending.value = true
  isTooLarge.value = false
  failure.value = ""
  const { subject, gameId, saveId, message } = form
  try {
    await sendMessage(subject === "save"
      ? { subject, gameId: gameId!, saveId: saveId ?? undefined, message, includeSave: saveId !== null && includeSave }
      : { subject, message, includeSave: false })
    isSent.value = true
    form.message = ""
    form.includeSave = false
    if (isUnmounted) toast.success(t("contact.sent"))
  } catch (error) {
    if (errorCode(error) === "contact_save_too_large") isTooLarge.value = true
    else failure.value = describeFailure(error)
    if (isUnmounted) toast.error(failure.value || errorMessage(error))
  } finally {
    isSending.value = false
  }
  await nextTick()
  outcome.value?.focus()
}

const sendWithoutSave = () => {
  form.includeSave = false
  send(false)
}

const writeAnother = async () => {
  isSent.value = false
  await nextTick()
  formElement.value?.querySelector<HTMLElement>("input:checked")?.focus()
}
</script>

<template>
  <section class="mx-auto w-full max-w-[640px] px-4 py-8 sm:px-8">
    <h1 class="text-4xl font-black sm:text-5xl">{{ t('contact.title') }}</h1>
    <p class="mt-2 mb-8 text-lg text-muted-foreground">{{ t('contact.lede') }}</p>

    <div v-if="isSent" ref="outcome" tabindex="-1" class="grid justify-items-start gap-4">
      <Notice variant="success" class="w-full">{{ t('contact.sent') }}</Notice>
      <Button variant="outline" size="lg" class="h-11" @click="writeAnother">{{ t('contact.another') }}</Button>
    </div>

    <form v-else ref="formElement" novalidate @submit.prevent="send()">
      <fieldset class="grid min-w-0 gap-6" :disabled="isSending">
        <fieldset class="min-w-0">
          <legend class="mb-1.5 text-sm font-medium">{{ t('contact.subject') }}</legend>
          <div class="flex flex-wrap gap-2">
            <label v-for="subject in SUBJECTS" :key="subject" class="chip">
              <input v-model="form.subject" type="radio" :name="`${id}-subject`" :value="subject" class="sr-only" @change="hasChosenSubject = true">{{ t(`contact.subjects.${subject}`) }}
            </label>
          </div>
        </fieldset>

        <template v-if="form.subject === 'save'">
          <Notice v-if="games.error.value" variant="error">
            {{ errorMessage(games.error.value) }}
            <template #action><Button type="button" variant="outline" class="h-11" @click="loadGames">{{ t('actions.retry') }}</Button></template>
          </Notice>
          <Notice v-else-if="games.data.value && !games.data.value.length" variant="warning">
            {{ t('contact.noGames') }} <RouterLink to="/library/add" class="link">{{ t('nav.addGame') }}</RouterLink>
          </Notice>
          <div class="grid gap-1.5">
            <Label :for="`${id}-game`">{{ t('contact.game') }}</Label>
            <select :id="`${id}-game`" v-model="form.gameId" class="h-11 w-full min-w-0 rounded-md border border-input bg-card px-3 text-sm" :aria-invalid="Boolean(errors.game)" :aria-describedby="errors.game ? `${id}-game-error` : undefined" @change="chooseGame()">
              <option :value="null">{{ games.isPending.value ? t('common.loading') : t('contact.chooseGame') }}</option>
              <option v-for="game in games.data.value ?? []" :key="game.id" :value="game.id">{{ game.title }}</option>
            </select>
            <p v-if="errors.game" :id="`${id}-game-error`" role="alert" class="text-sm font-semibold text-destructive">{{ errors.game }}</p>
          </div>

          <p v-if="saves.isPending.value" role="status" class="text-sm text-muted-foreground">{{ t('contact.loadingSaves') }}</p>
          <Notice v-else-if="saves.error.value" variant="error">
            {{ errorMessage(saves.error.value) }}
            <template #action><Button type="button" variant="outline" class="h-11" @click="chooseGame()">{{ t('actions.retry') }}</Button></template>
          </Notice>
          <div v-else-if="saves.data.value?.length" class="grid gap-1.5">
            <Label :for="`${id}-save`">{{ t('contact.save') }}</Label>
            <select :id="`${id}-save`" v-model="form.saveId" class="h-11 w-full min-w-0 rounded-md border border-input bg-card px-3 text-sm">
              <option :value="null">{{ t('contact.noSave') }}</option>
              <option v-for="item in saves.data.value" :key="item.id" :value="item.id">v{{ item.version }}, {{ formatDate(item.uploadedAt) }}</option>
            </select>
          </div>

          <div v-if="save" class="grid gap-1">
            <label class="flex min-h-11 cursor-pointer items-center gap-3 text-sm font-medium">
              <input v-model="form.includeSave" type="checkbox" class="size-5 shrink-0 accent-primary" :aria-describedby="`${id}-include-hint`">
              <span>{{ t('contact.include') }}</span>
            </label>
            <p :id="`${id}-include-hint`" class="text-sm break-all text-muted-foreground">{{ t('contact.includeHint', { file: save.fileName, size: formatBytes(save.sizeBytes) }) }}</p>
          </div>
        </template>

        <div class="grid gap-1.5">
          <Label :for="`${id}-message`">{{ t('contact.message') }}</Label>
          <textarea :id="`${id}-message`" v-model="form.message" rows="6" :maxlength="MAX_LENGTH" class="w-full rounded-md border border-input bg-card px-3 py-2 text-sm" :aria-invalid="Boolean(errors.message)" :aria-describedby="errors.message ? `${id}-message-hint ${id}-message-error` : `${id}-message-hint`" @input="errors.message = ''" />
          <p :id="`${id}-message-hint`" class="text-sm text-muted-foreground">{{ t('contact.messageHint') }}</p>
          <p v-if="errors.message" :id="`${id}-message-error`" role="alert" class="text-sm font-semibold text-destructive">{{ errors.message }}</p>
        </div>

        <div v-if="isTooLarge" ref="outcome" tabindex="-1">
          <Notice variant="warning">
            {{ t('errors.contact_save_too_large') }}
            <template #action><Button type="button" variant="outline" class="h-11" @click="sendWithoutSave">{{ t('contact.sendWithout') }}</Button></template>
          </Notice>
        </div>
        <div v-if="failure" ref="outcome" tabindex="-1">
          <Notice variant="error">{{ failure }}</Notice>
        </div>

        <p class="text-sm text-muted-foreground">{{ t('contact.privacy') }} <RouterLink to="/privacy" class="link">{{ t('privacy.title') }}</RouterLink></p>
        <Button type="submit" size="lg" class="h-11 justify-self-start" :disabled="isSending || isReadingSaves">{{ isSending ? t('account.sending') : t('contact.send') }}</Button>
        <p class="sr-only" role="status">{{ isSending ? t('account.sending') : '' }}</p>
      </fieldset>
    </form>
  </section>
</template>

<style scoped>
.chip { display: inline-flex; align-items: center; min-height: 44px; padding-inline: 14px; border: 1.5px solid var(--input); border-radius: 7px; font-size: 14px; font-weight: 600; cursor: pointer; }
.chip:has(input:checked) { border-color: var(--foreground); background: var(--foreground); color: var(--background); }
.chip:has(input:focus-visible) { outline: 3px solid var(--ring); outline-offset: 3px; }
</style>
