<script setup lang="ts">
import { useId } from "vue"
import { t } from "@/i18n"
import { CARD_COLORS } from "./options"

/** The colours of a card, shared by the page that adds a game and the details of one. */
const color = defineModel<string>({ required: true })
const id = useId()
</script>

<template>
  <fieldset>
    <legend class="mb-1.5 text-sm font-medium">{{ t('add.color') }}</legend>
    <div class="flex flex-wrap gap-3">
      <label v-for="item in CARD_COLORS" :key="item" class="swatch" :style="{ '--swatch': `var(--card-${item})` }" :title="t(`colors.${item}`)">
        <input v-model="color" type="radio" :name="`${id}-color`" :value="item" class="sr-only"><span class="sr-only">{{ t(`colors.${item}`) }}</span>
      </label>
    </div>
  </fieldset>
</template>

<style scoped>
.swatch { width: 44px; height: 44px; border-radius: 7px; background: var(--swatch); cursor: pointer; }
.swatch:has(input:checked) { box-shadow: 0 0 0 3px var(--background), 0 0 0 6px var(--foreground); }
.swatch:has(input:focus-visible) { outline: 3px solid var(--ring); outline-offset: 3px; }
</style>
