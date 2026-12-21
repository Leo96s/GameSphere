<script setup lang="ts">
import { computed } from "vue"

/** Ten blocks. The last one fills partly, so 84% looks like 84%. The text next to it says the numbers. */
const props = withDefaults(defineProps<{ ratio: number; earned?: boolean }>(), { earned: true })

const CELLS = 10
const fills = computed(() => Array.from({ length: CELLS }, (_, index) =>
  Math.max(0, Math.min(1, props.ratio * CELLS - index))))
</script>

<template>
  <span class="cells" :class="{ earned }" aria-hidden="true">
    <i v-for="(fill, index) in fills" :key="index" :class="{ on: fill > 0 }" :style="{ '--fill': `${fill * 100}%` }" />
  </span>
</template>

<style scoped>
.cells { display: flex; gap: 3px; height: 14px; min-width: 0; }
.cells i {
  flex: 1;
  border: 1.5px solid color-mix(in srgb, currentColor 60%, transparent);
  border-radius: 2px;
  background: linear-gradient(currentColor, currentColor) left / var(--fill) 100% no-repeat;
}
.cells.earned i.on { border-color: var(--cell-edge, var(--earned-edge)); background-image: linear-gradient(var(--earned), var(--earned)); }
</style>
