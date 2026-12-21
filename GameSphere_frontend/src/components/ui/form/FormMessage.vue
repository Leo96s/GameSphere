<script lang="ts" setup>
import { ErrorMessage } from "vee-validate"
import { toValue } from "vue"
import { t } from "@/i18n"
import { useFormField } from "./useFormField"

const { name, formMessageId } = useFormField()
</script>

<template>
  <ErrorMessage
    :id="formMessageId"
    as="p"
    :name="toValue(name)"
    v-slot="{ message }"
    role="alert"
    class="text-sm font-semibold text-destructive"
  >{{ t(message ?? '') }}</ErrorMessage>
</template>
