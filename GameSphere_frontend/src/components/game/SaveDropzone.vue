<script setup lang="ts">
import { ref, useId } from "vue"
import { FileIcon, XIcon } from "lucide-vue-next"
import { Button, buttonVariants } from "@/components/ui/button"
import { t } from "@/i18n"

defineProps<{ file: File | null; busy?: boolean; disabled?: boolean }>()
const emit = defineEmits<{ choose: [file: File]; remove: [] }>()

const id = useId()
const isOver = ref(false)

const drop = (event: DragEvent) => {
  isOver.value = false
  const file = event.dataTransfer?.files[0]
  if (file) emit("choose", file)
}

const pick = (event: Event) => {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  // Allows choosing the same file again after an error.
  input.value = ""
  if (file) emit("choose", file)
}
</script>

<template>
  <div
    class="grid justify-items-center gap-3 rounded-lg border-2 border-dashed border-input p-6 text-center"
    :class="{ 'bg-muted': isOver }"
    @dragover.prevent="isOver = !disabled"
    @dragleave="isOver = false"
    @drop.prevent="disabled || drop($event)"
  >
    <template v-if="file">
      <p class="flex items-center gap-2 font-semibold break-all" :role="busy ? 'status' : undefined">
        <FileIcon class="size-5 shrink-0" aria-hidden="true" />
        {{ busy ? t('add.reading', { file: file.name }) : file.name }}
      </p>
      <Button type="button" variant="outline" :disabled="disabled" @click="emit('remove')">
        <XIcon aria-hidden="true" />{{ busy ? t('actions.cancel') : t('actions.remove') }}
      </Button>
    </template>
    <template v-else>
      <p>{{ t('add.drop') }}</p>
      <input :id="id" type="file" class="peer sr-only" :disabled="disabled" @change="pick">
      <label :for="id" :class="[buttonVariants({ variant: 'outline' }), 'cursor-pointer peer-focus-visible:outline-3 peer-focus-visible:outline-ring']">
        <FileIcon aria-hidden="true" />{{ t('add.choose') }}
      </label>
      <p class="max-w-prose text-sm text-muted-foreground">{{ t('add.limit') }}</p>
    </template>
  </div>
</template>
