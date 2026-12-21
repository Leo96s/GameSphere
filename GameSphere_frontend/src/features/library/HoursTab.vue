<script setup lang="ts">
import { ref, useId } from "vue"
import { FileIcon } from "lucide-vue-next"
import { toast } from "vue-sonner"
import { Button, buttonVariants } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { formatDate, formatHours, t } from "@/i18n"
import { errorMessage, importHours, setHours } from "@/services/libraryService"
import HoursFields from "./HoursFields.vue"

type PlayTime = { minutes: number | null; selectedSource: string | null; sources: { source: string; minutes: number; recordedAt: string }[] }
const props = defineProps<{ gameId: number; playTime: PlayTime }>()
const emit = defineEmits<{ updated: [game: unknown] }>()

const id = useId()
const typed = props.playTime.sources.find(({ source }) => source === "manual")?.minutes
const hours = ref<string | number>(typed == null ? "" : Math.floor(typed / 60))
const minutes = ref<string | number>(typed == null ? "" : typed % 60)
const fields = ref<InstanceType<typeof HoursFields> | null>(null)
const isSaving = ref(false)
const failure = ref("")

const save = async (request: () => Promise<unknown>) => {
  isSaving.value = true
  failure.value = ""
  try {
    emit("updated", await request())
    toast.success(t("game.hoursSaved"))
  } catch (error) {
    failure.value = errorMessage(error)
  } finally {
    isSaving.value = false
  }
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
    <ul v-if="playTime.sources.length" class="divide-y rounded-lg border bg-card">
      <li v-for="item in playTime.sources" :key="item.source" class="flex flex-wrap items-center justify-between gap-3 px-4 py-3">
        <div>
          <p class="font-semibold">{{ t(`game.sources.${item.source}`) }}<template v-if="item.source === playTime.selectedSource">, {{ t('game.counts') }}</template></p>
          <p class="text-sm text-muted-foreground">{{ formatDate(item.recordedAt) }}</p>
        </div>
        <strong class="text-xl font-extrabold">{{ formatHours(item.minutes) }}</strong>
      </li>
    </ul>
    <p v-else>{{ t('game.noHours') }}</p>
    <p v-if="playTime.sources.length > 1" class="text-sm text-muted-foreground">{{ t('game.sourcesHint') }}</p>

    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <form class="grid justify-items-start gap-4" novalidate @submit.prevent="submit">
      <HoursFields ref="fields" v-model:hours="hours" v-model:minutes="minutes" />
      <Button type="submit" size="lg" :disabled="isSaving">{{ t('game.saveHours') }}</Button>
    </form>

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
