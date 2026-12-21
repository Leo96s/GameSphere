<script setup lang="ts">
import { reactive, ref, useId } from "vue"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { t } from "@/i18n"
import { CARD_COLORS, GENRES, STATUSES } from "./options"

/** The details of a game, shared by the page that adds it and the page that edits it. */
export type GameDetails = {
  title: string; releaseDate: string; description: string; genres: string[]; cardColor: string; status: string
}
const form = defineModel<GameDetails>({ required: true })

const id = useId()
const errors = reactive({ title: "", releaseDate: "" })
const dateInput = ref<HTMLInputElement | null>(null)

const validate = () => {
  errors.title = form.value.title.trim() ? "" : t("add.titleRequired")
  errors.releaseDate = dateInput.value?.validity.badInput ? t("add.dateInvalid") : ""
  return !errors.title && !errors.releaseDate
}
defineExpose({ validate, setTitleError: (message: string) => { errors.title = message } })
</script>

<template>
  <div class="grid gap-1.5">
    <Label :for="`${id}-title`">{{ t('add.name') }}</Label>
    <Input :id="`${id}-title`" v-model="form.title" maxlength="200" class="h-11 bg-card" :aria-invalid="Boolean(errors.title)" :aria-describedby="`${id}-title-error`" @update:model-value="errors.title = ''" />
    <p v-if="errors.title" :id="`${id}-title-error`" role="alert" class="text-sm font-semibold text-destructive">{{ errors.title }}</p>
  </div>
  <div class="grid gap-5 sm:grid-cols-2">
    <div class="grid gap-1.5">
      <Label :for="`${id}-date`">{{ t('add.date') }}</Label>
      <input :id="`${id}-date`" ref="dateInput" v-model="form.releaseDate" type="date" max="9999-12-31" class="h-11 rounded-md border border-input bg-card px-3 text-sm" :aria-invalid="Boolean(errors.releaseDate)" :aria-describedby="`${id}-date-error`">
      <p v-if="errors.releaseDate" :id="`${id}-date-error`" role="alert" class="text-sm font-semibold text-destructive">{{ errors.releaseDate }}</p>
    </div>
    <div class="grid gap-1.5">
      <Label :for="`${id}-status`">{{ t('add.status') }}</Label>
      <select :id="`${id}-status`" v-model="form.status" class="h-11 rounded-md border border-input bg-card px-3 text-sm">
        <option v-for="status in STATUSES" :key="status" :value="status">{{ t(`status.${status}`) }}</option>
      </select>
    </div>
  </div>
  <fieldset>
    <legend class="mb-1.5 text-sm font-medium">{{ t('add.genres') }}</legend>
    <div class="flex flex-wrap gap-2">
      <label v-for="genre in GENRES" :key="genre" class="chip">
        <input v-model="form.genres" type="checkbox" :value="genre" class="sr-only">{{ t(`genres.${genre}`) }}
      </label>
    </div>
  </fieldset>
  <div class="grid gap-1.5">
    <Label :for="`${id}-about`">{{ t('add.about') }}</Label>
    <textarea :id="`${id}-about`" v-model="form.description" rows="4" maxlength="4000" class="rounded-md border border-input bg-card px-3 py-2 text-sm" />
  </div>
  <fieldset>
    <legend class="mb-1.5 text-sm font-medium">{{ t('add.color') }}</legend>
    <div class="flex flex-wrap gap-3">
      <label v-for="color in CARD_COLORS" :key="color" class="swatch" :style="{ '--swatch': `var(--card-${color})` }" :title="t(`colors.${color}`)">
        <input v-model="form.cardColor" type="radio" :name="`${id}-color`" :value="color" class="sr-only"><span class="sr-only">{{ t(`colors.${color}`) }}</span>
      </label>
    </div>
  </fieldset>
</template>

<style scoped>
.chip { display: inline-flex; align-items: center; min-height: 44px; padding-inline: 14px; border: 1.5px solid var(--input); border-radius: 7px; font-size: 14px; font-weight: 600; cursor: pointer; }
.chip:has(input:checked) { border-color: var(--foreground); background: var(--foreground); color: var(--background); }
.swatch { width: 44px; height: 44px; border-radius: 7px; background: var(--swatch); cursor: pointer; }
.swatch:has(input:checked) { box-shadow: 0 0 0 3px var(--background), 0 0 0 6px var(--foreground); }
.chip:has(input:focus-visible), .swatch:has(input:focus-visible) { outline: 3px solid var(--ring); outline-offset: 3px; }
</style>
