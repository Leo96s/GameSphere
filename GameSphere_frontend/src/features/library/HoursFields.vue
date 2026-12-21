<script setup lang="ts">
import { ref, useId } from "vue"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { t } from "@/i18n"
import { toMinutes } from "./playTime"

defineProps<{ hint?: string }>()
const hours = defineModel<string | number>("hours", { required: true })
const minutes = defineModel<string | number>("minutes", { required: true })

const id = useId()
const error = ref("")

/** Total minutes, or null after showing why the values cannot be used. */
const read = () => {
  const total = toMinutes(hours.value, minutes.value)
  error.value = total === null ? t("add.hoursInvalid") : ""
  return total
}
defineExpose({ read })
</script>

<template>
  <fieldset>
    <legend class="mb-1.5 text-sm font-medium">{{ t('add.hoursTitle') }}</legend>
    <div class="flex flex-wrap gap-4">
      <div class="grid gap-1.5">
        <Label :for="`${id}-hours`">{{ t('add.hours') }}</Label>
        <Input :id="`${id}-hours`" v-model="hours" type="number" min="0" max="100000" inputmode="numeric" class="h-11 w-32 bg-card" :aria-invalid="Boolean(error)" :aria-describedby="`${id}-hint`" />
      </div>
      <div class="grid gap-1.5">
        <Label :for="`${id}-minutes`">{{ t('add.minutes') }}</Label>
        <Input :id="`${id}-minutes`" v-model="minutes" type="number" min="0" max="59" inputmode="numeric" class="h-11 w-32 bg-card" :aria-invalid="Boolean(error)" :aria-describedby="`${id}-hint`" />
      </div>
    </div>
    <p v-if="error || hint" :id="`${id}-hint`" class="mt-1.5 text-sm" :class="error ? 'font-semibold text-destructive' : 'text-muted-foreground'" :role="error ? 'alert' : undefined">
      {{ error || hint }}
    </p>
  </fieldset>
</template>
