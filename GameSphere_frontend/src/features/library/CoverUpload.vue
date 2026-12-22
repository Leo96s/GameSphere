<script setup lang="ts">
import { ref, useId } from "vue"
import { ImagePlusIcon } from "lucide-vue-next"
import { toast } from "vue-sonner"
import { buttonVariants } from "@/components/ui/button"
import { t } from "@/i18n"
import { cn } from "@/lib/utils"
import { MAX_COVER_BYTES, errorCode, errorMessage, uploadCover } from "@/services/libraryService"

/** Button that sends an image for a game. The server decides whether it is one. */
const props = defineProps<{ gameId: number; title: string; isChange?: boolean; update: (game: unknown) => void }>()

const id = useId()
const isSending = ref(false)

const pick = async (event: Event) => {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ""
  if (!file || isSending.value) return
  if (!file.size) return void toast.error(t("errors.cover_empty"))
  if (file.size > MAX_COVER_BYTES) return void toast.error(t("errors.cover_too_large"))
  isSending.value = true
  try {
    props.update(await uploadCover(props.gameId, file))
  } catch (error: any) {
    // The proxy refuses a large file without a code.
    toast.error(error?.response?.status === 413 && !errorCode(error) ? t("errors.cover_too_large") : errorMessage(error))
  } finally {
    isSending.value = false
  }
}
</script>

<template>
  <div>
    <!-- Not disabled while sending, so that the focus stays. -->
    <input
      :id="id" type="file" accept="image/jpeg,image/png,image/webp" class="peer pointer-events-auto sr-only"
      :aria-label="t(isChange ? 'cover.changeFor' : 'cover.addFor', { game: title })" :aria-disabled="isSending" :aria-busy="isSending"
      @click="isSending && $event.preventDefault()" @change="pick"
    >
    <!-- Opaque in every state, because it can sit on any card. The outline is inside it for the same reason. -->
    <label :for="id" :class="cn(buttonVariants({ variant: 'outline' }), 'pointer-events-auto h-auto min-h-11 cursor-pointer bg-card text-center whitespace-normal text-foreground hover:bg-muted dark:bg-card dark:hover:bg-muted peer-focus-visible:outline-solid peer-focus-visible:outline-3 peer-focus-visible:-outline-offset-3 peer-focus-visible:outline-ring peer-aria-busy:cursor-progress')">
      <ImagePlusIcon aria-hidden="true" />{{ isSending ? t('cover.sending') : t(isChange ? 'cover.change' : 'cover.add') }}
    </label>
  </div>
</template>
