<script setup lang="ts">
import { useId } from "vue"

defineProps<{ title: string; text?: string }>()
const id = useId()
</script>

<template>
  <section class="grid gap-5 py-8 first:pt-0 md:grid-cols-[1fr_1.6fr] md:gap-12" :aria-labelledby="id">
    <div>
      <h2 :id="id" class="text-xl font-extrabold">{{ title }}</h2>
      <p v-if="text" class="mt-1 text-muted-foreground">{{ text }}</p>
    </div>
    <div class="grid max-w-xl min-w-0 content-start gap-5"><slot /></div>
  </section>
</template>
