<script setup lang="ts">
import { FormControl, FormDescription, FormField, FormItem, FormLabel, FormMessage } from "@/components/ui/form"
import { Input, PasswordInput } from "@/components/ui/input"

/** One field of a form made with useAppForm. */
withDefaults(defineProps<{ name: string; label: string; type?: string; autocomplete?: string; hint?: string }>(), { type: "text" })
</script>

<template>
  <FormField v-slot="{ componentField }" :name="name">
    <FormItem>
      <FormLabel>{{ label }}</FormLabel>
      <FormControl>
        <PasswordInput v-if="type === 'password'" v-bind="componentField" :autocomplete="autocomplete" maxlength="128" class="h-11 bg-card" />
        <Input v-else v-bind="componentField" :type="type" :autocomplete="autocomplete" class="h-11 bg-card" />
      </FormControl>
      <FormDescription v-if="hint">{{ hint }}</FormDescription>
      <FormMessage />
    </FormItem>
  </FormField>
</template>
