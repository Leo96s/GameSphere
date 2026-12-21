<script setup lang="ts">
import { DialogContent, DialogOverlay, DialogPortal, DialogRoot, DialogTitle } from "reka-ui"

/** Focus starts on the first control of the dialog, so a confirmation puts "Cancel" first. */
defineProps<{ title: string }>()
const open = defineModel<boolean>("open", { required: true })
</script>

<template>
  <DialogRoot v-model:open="open">
    <DialogPortal>
      <DialogOverlay class="fixed inset-0 z-50 bg-black/60" />
      <DialogContent
        :aria-describedby="undefined"
        class="fixed top-1/2 left-1/2 z-50 grid max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] max-w-lg -translate-x-1/2 -translate-y-1/2 gap-5 overflow-y-auto rounded-lg border bg-card p-6 text-card-foreground"
      >
        <DialogTitle class="text-2xl font-extrabold">{{ title }}</DialogTitle>
        <slot />
        <div class="flex flex-wrap justify-end gap-3"><slot name="footer" /></div>
      </DialogContent>
    </DialogPortal>
  </DialogRoot>
</template>
