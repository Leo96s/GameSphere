<script setup lang="ts">
import { computed, type HTMLAttributes } from "vue"
import { CheckIcon, InfoIcon, TriangleAlertIcon } from "lucide-vue-next"
import { cn } from "@/lib/utils"

const props = withDefaults(defineProps<{
  variant?: "info" | "success" | "warning" | "error"
  class?: HTMLAttributes["class"]
}>(), { variant: "info" })

const styles = {
  info: { icon: InfoIcon, color: "text-foreground" },
  success: { icon: CheckIcon, color: "text-success" },
  warning: { icon: TriangleAlertIcon, color: "text-warning" },
  error: { icon: TriangleAlertIcon, color: "text-destructive" },
}
const style = computed(() => styles[props.variant])
</script>

<template>
  <div
    :role="variant === 'error' ? 'alert' : 'status'"
    :class="cn('flex flex-wrap items-center gap-3 rounded-md bg-muted px-4 py-3 text-sm', props.class)"
  >
    <component :is="style.icon" :class="['size-5 shrink-0', style.color]" aria-hidden="true" />
    <p class="min-w-40 flex-1"><slot /></p>
    <slot name="action" />
  </div>
</template>
