<script setup lang="ts">
import { ref, useAttrs } from "vue"
import type { HTMLAttributes } from "vue"
import { useVModel } from "@vueuse/core"
import { Eye, EyeOff } from "lucide-vue-next"
import { Input } from "@/components/ui/input"
import { cn } from "@/lib/utils"
import { t } from "@/i18n"

defineOptions({ inheritAttrs: false })

const props = defineProps<{
  defaultValue?: string | number
  modelValue?: string | number
  class?: HTMLAttributes["class"]
}>()

const emits = defineEmits<{
  (e: "update:modelValue", payload: string | number): void
}>()

const modelValue = useVModel(props, "modelValue", emits, {
  passive: true,
  defaultValue: props.defaultValue,
})

const attrs = useAttrs()
const isVisible = ref(false)
</script>

<template>
  <div class="relative">
    <Input
      v-model="modelValue"
      v-bind="attrs"
      :type="isVisible ? 'text' : 'password'"
      :class="cn('pr-11', props.class)"
    />
    <button
      type="button"
      class="absolute inset-y-0 right-0 flex items-center px-3.5 text-muted-foreground hover:text-foreground"
      :aria-label="t(isVisible ? 'account.hide' : 'account.show')"
      @click="isVisible = !isVisible"
    >
      <EyeOff v-if="isVisible" class="h-4 w-4" />
      <Eye v-else class="h-4 w-4" />
    </button>
  </div>
</template>
