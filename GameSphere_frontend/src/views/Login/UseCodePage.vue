<script setup lang="ts">
import { computed, ref } from "vue"
import { RouterLink, useRouter } from "vue-router"
import { toast } from "vue-sonner"
import * as z from "zod"
import cover from "@/assets/landing/peak.svg"
import AuthLayout from "@/components/account/AuthLayout.vue"
import PasswordStrength from "@/components/account/PasswordStrength.vue"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { t } from "@/i18n"
import { accountError } from "@/services/accountErrors"
import { recoverAccount, resetPassword } from "@/services/authService"
import { RECOVERY, type RecoveryKind } from "./recovery"

/** Second step to get access back: uses the code that arrived by email. */
const props = defineProps<{ kind: RecoveryKind }>()
const recovery = computed(() => RECOVERY[props.kind])
const email = sessionStorage.getItem(recovery.value.emailKey)

const router = useRouter()
const failure = ref("")
const code = z.string().trim().length(6, "account.invalid.code")
const { form, clearOnInput, submit } = useAppForm(props.kind === "account" ? z.object({ code }) : z.object({
  code,
  password: z.string().min(8, "account.invalid.password"),
  confirmPassword: z.string(),
}).refine((values) => values.password === values.confirmPassword, { message: "account.invalid.confirm", path: ["confirmPassword"] }))

const onSubmit = submit(async (values) => {
  failure.value = ""
  try {
    await (props.kind === "password" ? resetPassword(email, values.code, values.password) : recoverAccount(email, values.code))
    sessionStorage.removeItem(recovery.value.emailKey)
    toast.success(t(`account.${props.kind}Recovery.done`))
    await router.push("/login")
  } catch (error) {
    failure.value = accountError("useCode", error)
  }
})
</script>

<template>
  <AuthLayout :title="t(`account.${kind}Recovery.title`)" :game="{ title: 'Celeste', color: 'pink', cover }">
    <Notice v-if="email">{{ t('account.codeSent', { email }) }}</Notice>
    <Notice v-else variant="warning">{{ t('account.noEmail') }}</Notice>
    <form v-if="email" class="grid gap-5" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
      <TextField name="code" autocomplete="one-time-code" :label="t('account.code')" />
      <template v-if="kind === 'password'">
        <div class="grid gap-2">
          <TextField name="password" type="password" autocomplete="new-password" :label="t('account.newPassword')" :hint="t('account.passwordHint')" />
          <PasswordStrength :password="form.values.password" />
        </div>
        <TextField name="confirmPassword" type="password" autocomplete="new-password" :label="t('account.confirmPassword')" />
      </template>
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <Button type="submit" size="lg" class="h-11" :disabled="form.isSubmitting.value">{{ t(form.isSubmitting.value ? 'account.sending' : `account.${kind}Recovery.submit`) }}</Button>
    </form>
    <RouterLink :to="recovery.requestPath" class="link text-sm">{{ t('account.anotherCode') }}</RouterLink>
  </AuthLayout>
</template>
