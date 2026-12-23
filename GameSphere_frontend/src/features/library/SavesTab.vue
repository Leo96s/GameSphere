<script setup lang="ts">
import { computed, ref } from "vue"
import { RouterLink } from "vue-router"
import { DownloadIcon, Trash2Icon } from "lucide-vue-next"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Dialog } from "@/components/ui/dialog"
import { Notice } from "@/components/ui/notice"
import { formatBytes, formatDate, t } from "@/i18n"
import { deleteSave, downloadSave, errorMessage } from "@/services/libraryService"

type Save = { id: number; version: number; fileName: string; sizeBytes: number; uploadedAt: string; reader: string | null }
const props = defineProps<{ gameId: number; saves: Save[] }>()
const emit = defineEmits<{ changed: [] }>()

const failure = ref("")
const downloading = ref<number | null>(null)
const target = ref<Save | null>(null)
const isDeleting = ref(false)
const isOpen = computed({ get: () => target.value !== null, set: (open) => { if (!open) target.value = null } })

const download = async (save: Save) => {
  failure.value = ""
  downloading.value = save.id
  try {
    const url = URL.createObjectURL(await downloadSave(props.gameId, save.id))
    const link = Object.assign(document.createElement("a"), { href: url, download: save.fileName })
    link.click()
    // Later, because some browsers read the address after the click.
    setTimeout(() => URL.revokeObjectURL(url), 10_000)
  } catch (error) {
    failure.value = errorMessage(error)
  } finally {
    downloading.value = null
  }
}

const remove = async () => {
  if (!target.value) return
  isDeleting.value = true
  failure.value = ""
  try {
    await deleteSave(props.gameId, target.value.id)
    toast.success(t("game.versionDeleted"))
  } catch (error) {
    failure.value = errorMessage(error)
  } finally {
    isDeleting.value = false
    target.value = null
    emit("changed")
  }
}
</script>

<template>
  <div class="grid gap-4">
    <p>{{ t('game.versionsHint') }}</p>
    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <ul class="divide-y rounded-lg border bg-card">
      <li v-for="(save, index) in saves" :key="save.id" class="flex flex-wrap items-center gap-x-4 gap-y-1 px-4 py-3">
        <strong class="text-lg font-black">v{{ save.version }}</strong>
        <div class="min-w-40 flex-1">
          <p class="font-semibold">{{ formatDate(save.uploadedAt) }}<template v-if="index === 0">, {{ t('game.latest') }}</template></p>
          <p class="text-sm break-all text-muted-foreground">{{ save.fileName }}, {{ formatBytes(save.sizeBytes) }}</p>
          <p class="text-sm text-muted-foreground">{{ save.reader ? t(`readers.${save.reader}`) : t('game.missingReader') }}</p>
        </div>
        <Button v-if="!save.reader" as-child variant="outline" class="h-11 whitespace-normal">
          <RouterLink :to="{ path: '/contact', query: { game: gameId, save: save.id } }">
            {{ t('contact.report') }}<span class="sr-only">, {{ t('contact.reportVersion', { version: save.version }) }}</span>
          </RouterLink>
        </Button>
        <Button variant="ghost" size="icon" class="size-11" :disabled="downloading === save.id" :aria-label="t('game.downloadVersion', { version: save.version })" :title="t('game.downloadVersion', { version: save.version })" @click="download(save)">
          <DownloadIcon aria-hidden="true" />
        </Button>
        <Button variant="ghost" size="icon" class="size-11" :aria-label="t('game.deleteVersion', { version: save.version })" :title="t('game.deleteVersion', { version: save.version })" @click="target = save">
          <Trash2Icon aria-hidden="true" />
        </Button>
      </li>
    </ul>

    <Dialog v-model:open="isOpen" :title="target ? `${t('game.deleteVersion', { version: target.version })}?` : ''">
      <p v-if="target">{{ t('game.deleteVersionBody', { date: formatDate(target.uploadedAt), size: formatBytes(target.sizeBytes) }) }}</p>
      <template #footer>
        <Button variant="outline" size="lg" @click="isOpen = false">{{ t('actions.cancel') }}</Button>
        <Button variant="destructive" size="lg" :disabled="isDeleting" @click="remove">{{ t('game.deleteVersionConfirm') }}</Button>
      </template>
    </Dialog>
  </div>
</template>
