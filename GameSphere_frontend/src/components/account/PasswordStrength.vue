<script setup lang="ts">
import { computed } from "vue"
import { t } from "@/i18n"
import { getPasswordStrength } from "@/utils/passwordStrength"

const props = defineProps<{ password?: string }>()
const LEVELS = { Weak: { size: 1, text: "account.weak" }, Medium: { size: 2, text: "account.medium" }, Strong: { size: 3, text: "account.strong" } }
const level = computed(() => LEVELS[getPasswordStrength(props.password ?? "")])
</script>

<template>
  <div v-if="password" class="flex items-center gap-3 text-sm">
    <span class="flex flex-1 gap-1" aria-hidden="true">
      <i v-for="step in 3" :key="step" class="h-2 flex-1 rounded-xs" :class="step <= level.size ? 'bg-foreground' : 'bg-border'" />
    </span>
    <span role="status">{{ t(level.text) }}</span>
  </div>
</template>
