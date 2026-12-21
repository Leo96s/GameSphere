<script setup lang="ts">
import { computed, ref } from "vue"
import { RouterLink, useRouter } from "vue-router"
import * as z from "zod"
import cover from "@/assets/landing/peak.svg"
import AuthLayout from "@/components/account/AuthLayout.vue"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { t } from "@/i18n"
import { accountError } from "@/services/accountErrors"
import { requestAccountRecovery, sentResetCode } from "@/services/authService"
import { RECOVERY, type RecoveryKind } from "./recovery"

/** First step to get access back: asks for a code by email. */
const props = defineProps<{ kind: RecoveryKind }>()
const recovery = computed(() => RECOVERY[props.kind])

const router = useRouter()
const failure = ref("")
const { form, clearOnInput, submit } = useAppForm(z.object({ email: z.string().trim().pipe(z.email("account.invalid.email")) }))

const onSubmit = submit(async ({ email }) => {
  failure.value = ""
  try {
    await (props.kind === "password" ? sentResetCode : requestAccountRecovery)(email)
    sessionStorage.setItem(recovery.value.emailKey, email)
    await router.push(recovery.value.codePath)
  } catch (error) {
    failure.value = accountError("requestCode", error)
  }
})
</script>

<template>
  <AuthLayout :title="t(`account.${kind}Recovery.title`)" :lede="t(`account.${kind}Recovery.request`)" :game="{ title: 'Celeste', color: 'pink', cover }">
    <form class="grid gap-5" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
      <TextField name="email" type="email" autocomplete="email" :label="t('account.email')" />
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <Button type="submit" size="lg" class="h-11" :disabled="form.isSubmitting.value">{{ t(form.isSubmitting.value ? 'account.sending' : 'account.sendCode') }}</Button>
    </form>
    <RouterLink to="/login" class="link text-sm">{{ t('account.backToSignIn') }}</RouterLink>
  </AuthLayout>
</template>
