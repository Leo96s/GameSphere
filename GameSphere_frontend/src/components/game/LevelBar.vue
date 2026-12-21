<script setup lang="ts">
import { formatNumber, t } from "@/i18n"
import ProgressCells from "./ProgressCells.vue"

defineProps<{ level: number; xpInLevel: number; xpForNextLevel: number }>()
</script>

<template>
  <div class="flex items-end gap-5">
    <p class="leading-none">
      <span class="mb-1 block text-sm font-semibold">{{ t('level.label') }}</span>
      <strong class="text-6xl font-black [font-stretch:125%]">{{ level }}</strong>
    </p>
    <div class="grid min-w-0 flex-1 gap-2 pb-1">
      <ProgressCells class="!h-6" :ratio="xpInLevel / xpForNextLevel" />
      <p class="flex flex-wrap gap-x-3 text-sm">
        <strong>{{ formatNumber(xpInLevel) }} / {{ formatNumber(xpForNextLevel) }} XP</strong>
        <span class="text-muted-foreground">
          {{ t('level.missing', { xp: formatNumber(xpForNextLevel - xpInLevel), level: level + 1 }) }}
        </span>
      </p>
    </div>
  </div>
</template>
