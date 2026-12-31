<script setup lang="ts">
import { computed, ref, useId, watch } from "vue"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { formatDate, formatNumber, t } from "@/i18n"
import { errorMessage, saveCareer } from "@/services/libraryService"
import { readTotals, TYPED } from "./rocketLeague"

type Total = { written: number | null; matches: number; total: number }
type Totals = { totals: Record<string, Total>; matches: number; since: string | null; lastMatch: null | { endedAt: string; won: boolean; overtime: boolean; left: boolean; goals: number; saves: number; assists: number } }

const ONLY = ["hatTricks", "overtimeWins", "epicSaves", "demos"]

const props = defineProps<{ gameId: string | number; rocketLeague: Totals }>()
const emit = defineEmits<{ changed: [] }>()

const id = useId()
const written = () => Object.fromEntries(TYPED.map((name) => [name, String(props.rocketLeague.totals[name].written ?? "")]))
const values = ref<Record<string, string>>(written())
// What the person is writing stays, until the site has other numbers.
watch(() => TYPED.map((name) => props.rocketLeague.totals[name].written).join(), () => (values.value = written()))
const invalid = ref<string[]>([])
const failure = ref("")
const isSaving = ref(false)
const form = ref<HTMLFormElement | null>(null)

const captionOf = ({ written, total }: Total) => written === null
  ? t(total ? "rocketLeague.fromMatches" : "rocketLeague.noMatches")
  : t("rocketLeague.typed", { typed: formatNumber(written), matches: formatNumber(total - written) })

const last = computed(() => {
  const match = props.rocketLeague.lastMatch
  if (!match) return ""
  const result = match.left ? "left" : match.overtime ? (match.won ? "overtimeWin" : "overtimeLoss") : match.won ? "win" : "loss"
  return t("rocketLeague.lastLine", {
    date: formatDate(match.endedAt), result: t(`rocketLeague.${result}`), goals: match.goals, saves: match.saves, assists: match.assists,
  })
})

const save = async () => {
  const read = readTotals(values.value)
  invalid.value = read.invalid
  failure.value = ""
  if (invalid.value.length) {
    form.value?.querySelector<HTMLInputElement>(`#${CSS.escape(`${id}-${invalid.value[0]}`)}`)?.focus()
    return
  }
  isSaving.value = true
  try {
    await saveCareer(props.gameId, read.body)
    toast.success(t("rocketLeague.saved"))
    emit("changed")
  } catch (error) {
    failure.value = errorMessage(error)
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <div class="mb-6 grid gap-5">
    <section class="rounded-lg border bg-card px-5 py-4" :aria-labelledby="`${id}-numbers`">
      <h2 :id="`${id}-numbers`" class="text-xl font-extrabold">{{ t('rocketLeague.numbers') }}</h2>
      <ul class="mt-2 grid gap-x-8 gap-y-2 sm:grid-cols-2 md:grid-cols-3">
        <li v-for="name in TYPED" :key="name">
          <strong>{{ t(`rocketLeague.${name}`) }}: {{ formatNumber(rocketLeague.totals[name].total) }}</strong>
          <span class="block text-sm text-muted-foreground">{{ captionOf(rocketLeague.totals[name]) }}</span>
        </li>
      </ul>
      <p v-if="last" class="mt-3 text-sm"><strong>{{ t('rocketLeague.lastMatch') }}.</strong> {{ last }}</p>
    </section>

    <section v-if="rocketLeague.matches" :aria-labelledby="`${id}-only`">
      <h2 :id="`${id}-only`" class="text-lg font-extrabold">{{ t('rocketLeague.only') }}</h2>
      <ul class="list-inside list-disc">
        <li v-for="name in ONLY" :key="name">{{ t(`rocketLeague.${name}`) }}: {{ formatNumber(rocketLeague.totals[name].total) }}</li>
      </ul>
      <p class="text-sm text-muted-foreground">{{ t('rocketLeague.onlyHint') }}</p>
    </section>

    <form ref="form" class="grid gap-3" novalidate :aria-labelledby="`${id}-career`" @submit.prevent="save">
      <h2 :id="`${id}-career`" class="text-lg font-extrabold">{{ t('rocketLeague.career') }}</h2>
      <p class="text-sm text-muted-foreground">{{ t('rocketLeague.careerHint') }}</p>
      <div class="flex flex-wrap gap-4">
        <div v-for="name in TYPED" :key="name" class="grid gap-1.5">
          <Label :for="`${id}-${name}`">{{ t(`rocketLeague.${name}`) }}</Label>
          <Input :id="`${id}-${name}`" v-model="values[name]" inputmode="numeric" autocomplete="off" class="h-11 w-40 bg-card" :disabled="isSaving" :aria-invalid="invalid.includes(name)" :aria-describedby="invalid.includes(name) ? `${id}-${name}-error` : undefined" />
          <p v-if="invalid.includes(name)" :id="`${id}-${name}-error`" class="max-w-40 text-sm font-semibold text-destructive" role="alert">{{ t('rocketLeague.invalid') }}</p>
        </div>
      </div>
      <p v-if="failure" class="text-sm font-semibold text-destructive" role="alert">{{ failure }}</p>
      <Button type="submit" class="justify-self-start" :disabled="isSaving">{{ t(isSaving ? 'rocketLeague.saving' : 'rocketLeague.save') }}</Button>
      <p class="text-sm text-muted-foreground">{{ t('rocketLeague.replace') }}</p>
    </form>
  </div>
</template>
