<script setup lang="ts">
import { onUnmounted, ref, useId, watch } from "vue"
import { FileIcon } from "lucide-vue-next"
import { toast } from "vue-sonner"
import { Button, buttonVariants } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { formatDate, formatHours, t } from "@/i18n"
import { chooseHours, errorMessage, importHours, setHours } from "@/services/libraryService"
import { chooseSteamGame } from "@/services/steamService"
import HoursFields from "./HoursFields.vue"
import SteamHours from "./SteamHours.vue"

type PlayTime = { minutes: number | null; selectedSource: string | null; sources: { source: string; minutes: number; recordedAt: string }[] }
// The handlers are props because this tab can be gone when the answer arrives, and events of a gone component are lost.
const props = defineProps<{ gameId: number; playTime: PlayTime; update: (game: unknown) => void; steamChosen: () => void }>()
let isUnmounted = false
onUnmounted(() => { isUnmounted = true })

const id = useId()
const typed = props.playTime.sources.find(({ source }) => source === "manual")?.minutes
const hours = ref<string | number>(typed == null ? "" : Math.floor(typed / 60))
const minutes = ref<string | number>(typed == null ? "" : typed % 60)
const fields = ref<InstanceType<typeof HoursFields> | null>(null)
const isSaving = ref(false)
const failure = ref("")
const selected = ref(props.playTime.selectedSource)
watch(() => props.playTime.selectedSource, (source) => { selected.value = source })

const save = async (request: () => Promise<unknown>) => {
  isSaving.value = true
  failure.value = ""
  try {
    props.update(await request())
    toast.success(t("game.hoursSaved"))
  } catch (error) {
    failure.value = errorMessage(error)
    // The notice of this tab is not on the screen any more.
    if (isUnmounted) toast.error(failure.value)
  } finally {
    isSaving.value = false
  }
}

const choose = async () => {
  await save(() => chooseHours(props.gameId, selected.value))
  // After a failure the old choice still counts, so the page must show it.
  if (failure.value) selected.value = props.playTime.selectedSource
}

const chooseSteam = async (appId: number) => {
  await save(() => chooseSteamGame(appId, props.gameId))
  if (!failure.value) props.steamChosen()
}

const submit = () => {
  const total = fields.value?.read()
  if (total != null) save(() => setHours(props.gameId, total))
}

const pick = (event: Event) => {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ""
  if (file) save(() => importHours(props.gameId, file))
}
</script>

<template>
  <div class="grid max-w-2xl gap-6">
    <fieldset v-if="playTime.sources.length" :disabled="isSaving">
      <legend class="mb-3 text-xl font-extrabold">{{ t('game.whichCounts') }}</legend>
      <div class="divide-y rounded-lg border bg-card">
        <label v-for="item in playTime.sources" :key="item.source" class="flex cursor-pointer items-center gap-3 px-4 py-3">
          <input v-model="selected" type="radio" class="size-5 shrink-0 accent-primary" :name="`${id}-source`" :value="item.source" @change="choose">
          <span class="grow">
            <span class="block font-semibold">{{ t(`game.sources.${item.source}`) }}</span>
            <span class="block text-sm text-muted-foreground">{{ formatDate(item.recordedAt) }}</span>
          </span>
          <strong class="text-xl font-extrabold">{{ formatHours(item.minutes) }}</strong>
        </label>
      </div>
      <p v-if="playTime.sources.length > 1" class="mt-3 text-sm text-muted-foreground">{{ t('game.sourcesHint') }}</p>
    </fieldset>
    <p v-else>{{ t('game.noHours') }}</p>

    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <form class="grid justify-items-start gap-4" novalidate @submit.prevent="submit">
      <HoursFields ref="fields" v-model:hours="hours" v-model:minutes="minutes" />
      <Button type="submit" size="lg" :disabled="isSaving">{{ t('game.saveHours') }}</Button>
    </form>

    <SteamHours :has-hours="playTime.sources.some(({ source }) => source === 'steam')" :disabled="isSaving" @choose="chooseSteam" />

    <section class="grid justify-items-start gap-3">
      <h2 class="text-xl font-extrabold">{{ t('game.importTitle') }}</h2>
      <p>{{ t('game.importHint') }}</p>
      <pre class="overflow-x-auto rounded-md bg-muted px-4 py-3 text-sm">{{ t('game.importExample') }}</pre>
      <div>
        <input :id="id" type="file" accept=".csv,.json" class="peer sr-only" :disabled="isSaving" @change="pick">
        <label :for="id" :class="[buttonVariants({ variant: 'outline', size: 'lg' }), 'cursor-pointer peer-focus-visible:outline-3 peer-focus-visible:outline-ring']">
          <FileIcon aria-hidden="true" />{{ t('game.importChoose') }}
        </label>
      </div>
    </section>
  </div>
</template>
