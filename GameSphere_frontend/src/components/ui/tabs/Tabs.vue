<script setup lang="ts">
import { TabsContent, TabsList, TabsRoot, TabsTrigger } from "reka-ui"

/** One slot for each tab, with the name of its value. */
defineProps<{ tabs: { value: string; label: string }[]; label: string }>()
const model = defineModel<string>({ required: true })
</script>

<template>
  <TabsRoot v-model="model">
    <TabsList :aria-label="label" class="mb-6 flex overflow-x-auto border-b">
      <TabsTrigger
        v-for="tab in tabs" :key="tab.value" :value="tab.value"
        class="min-h-14 px-3 font-semibold whitespace-nowrap text-muted-foreground outline-offset-[-3px] hover:text-foreground data-[state=active]:text-foreground data-[state=active]:shadow-[inset_0_-4px_0_var(--primary)] sm:px-4"
      >{{ tab.label }}</TabsTrigger>
    </TabsList>
    <TabsContent v-for="tab in tabs" :key="tab.value" :value="tab.value"><slot :name="tab.value" /></TabsContent>
  </TabsRoot>
</template>
