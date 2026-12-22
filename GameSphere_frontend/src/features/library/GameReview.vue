<script setup lang="ts">
import { nextTick, onUnmounted, ref, useId, watch } from "vue"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { t } from "@/i18n"
import { deleteReview, errorMessage, saveReview } from "@/services/libraryService"

/** The private review of a game: a score from 0 to 10 and an optional text. */
type Review = { score: number; text: string }
const props = defineProps<{ gameId: number; review: Review | null; update: (game: unknown) => void }>()

const SCORES = Array.from({ length: 11 }, (_, score) => score)
const id = useId()
const score = ref<number | null>(null)
const text = ref("")
const scores = ref<HTMLElement | null>(null)
const isSaving = ref(false)
const scoreError = ref("")
const failure = ref("")
let isUnmounted = false
onUnmounted(() => { isUnmounted = true })

// A reload or a late answer brings a new review. It only replaces what the person has not edited.
watch(() => props.review, (review, previous) => {
  if (score.value === (previous?.score ?? null)) score.value = review?.score ?? null
  if (text.value === (previous?.text ?? "")) text.value = review?.text ?? ""
}, { immediate: true })

const focusScore = () => scores.value?.querySelector("input")?.focus()

const send = async (request: () => Promise<unknown>, done: string) => {
  isSaving.value = true
  failure.value = ""
  try {
    props.update(await request())
    toast.success(t(done))
    return true
  } catch (error) {
    failure.value = errorMessage(error)
    // The notice of this tab is not on the screen any more.
    if (isUnmounted) toast.error(failure.value)
    return false
  } finally {
    isSaving.value = false
  }
}

const save = async () => {
  if (isSaving.value) return
  if (score.value === null) {
    scoreError.value = t("review.scoreRequired")
    return focusScore()
  }
  await send(() => saveReview(props.gameId, { score: score.value, text: text.value }), "review.saved")
}

const remove = async () => {
  if (!(await send(() => deleteReview(props.gameId), "review.deleted"))) return
  score.value = null
  text.value = ""
  // The button is gone, so the focus goes to the start of the form.
  await nextTick()
  focusScore()
}
</script>

<template>
  <section class="grid gap-4 border-t pt-6" :aria-labelledby="`${id}-title`">
    <div>
      <h2 :id="`${id}-title`" class="text-xl font-extrabold">{{ t('review.title') }}</h2>
      <p class="text-sm text-muted-foreground">{{ t('review.private') }}</p>
    </div>
    <form class="grid gap-4" novalidate @submit.prevent="save">
      <fieldset ref="scores" class="min-w-0" :aria-describedby="`${id}-score-error`">
        <legend class="mb-1.5 text-sm font-medium">{{ t('review.score') }}</legend>
        <div class="flex flex-wrap gap-2">
          <label v-for="value in SCORES" :key="value" class="score">
            <input v-model="score" type="radio" :name="`${id}-score`" :value="value" class="sr-only" @change="scoreError = ''">{{ value }}
          </label>
        </div>
        <p v-if="scoreError" :id="`${id}-score-error`" role="alert" class="mt-1.5 text-sm font-semibold text-destructive">{{ scoreError }}</p>
      </fieldset>
      <div class="grid gap-1.5">
        <label :for="`${id}-text`" class="text-sm font-medium">{{ t('review.text') }}</label>
        <textarea :id="`${id}-text`" v-model="text" rows="5" maxlength="4000" class="rounded-md border border-input bg-card px-3 py-2 text-sm" />
      </div>
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <div class="flex flex-wrap gap-3">
        <Button type="submit" size="lg" :disabled="isSaving">{{ t('review.save') }}</Button>
        <Button v-if="review" type="button" variant="outline" size="lg" :disabled="isSaving" @click="remove">{{ t('review.delete') }}</Button>
      </div>
    </form>
  </section>
</template>

<style scoped>
.score { display: inline-grid; place-items: center; min-width: 44px; min-height: 44px; border: 1.5px solid var(--input); border-radius: 7px; font-weight: 700; cursor: pointer; }
.score:has(input:checked) { border-color: var(--foreground); background: var(--foreground); color: var(--background); }
.score:has(input:focus-visible) { outline: 3px solid var(--ring); outline-offset: 3px; }
</style>
