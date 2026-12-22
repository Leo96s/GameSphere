<script setup lang="ts">
import { nextTick, ref, watch } from "vue"
import { toast } from "vue-sonner"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { t } from "@/i18n"
import { errorMessage, setStatus } from "@/services/libraryService"
import { STATUSES } from "./options"

/** The status of a game, saved as soon as it is chosen. */
const props = defineProps<{ gameId: number; status: string; update: (game: unknown) => void }>()

const selected = ref(props.status)
watch(() => props.status, (status) => { selected.value = status })
const isSaving = ref(false)
const root = ref<HTMLElement | null>(null)

const choose = async (value: unknown) => {
  const status = String(value)
  if (status === props.status) return
  selected.value = status
  isSaving.value = true
  try {
    props.update(await setStatus(props.gameId, status))
  } catch (error) {
    selected.value = props.status
    toast.error(errorMessage(error))
  } finally {
    isSaving.value = false
    await nextTick()
    // A disabled control loses the focus, so it gets it back unless the person went elsewhere.
    if (document.activeElement === document.body) root.value?.querySelector("button")?.focus()
  }
}
</script>

<template>
  <div ref="root">
    <Select :model-value="selected" :disabled="isSaving" @update:model-value="choose">
      <SelectTrigger class="!h-11 min-w-44 gap-2 bg-card text-base font-semibold text-foreground focus-visible:outline-3 focus-visible:outline-offset-3 focus-visible:outline-solid" :aria-label="t('add.status')">
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        <SelectItem v-for="item in STATUSES" :key="item" :value="item">{{ t(`status.${item}`) }}</SelectItem>
      </SelectContent>
    </Select>
  </div>
</template>
