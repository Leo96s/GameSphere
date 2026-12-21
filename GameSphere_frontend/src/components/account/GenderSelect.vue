<script setup lang="ts">
import { FormControl, FormField, FormItem, FormLabel, FormMessage } from "@/components/ui/form"
import { t } from "@/i18n"

defineProps<{ placeholder?: boolean }>()
</script>

<template>
  <FormField v-slot="{ field }" name="gender">
    <FormItem>
      <FormLabel>{{ t('account.gender') }}</FormLabel>
      <FormControl>
        <select v-bind="field" class="h-11 rounded-md border border-input bg-card px-3 text-sm aria-invalid:border-destructive">
          <option v-if="placeholder" value="" disabled>{{ t('account.choose') }}</option>
          <option v-for="gender in ['male', 'female', 'other']" :key="gender" :value="gender">{{ t(`account.genders.${gender}`) }}</option>
        </select>
      </FormControl>
      <FormMessage />
    </FormItem>
  </FormField>
</template>
