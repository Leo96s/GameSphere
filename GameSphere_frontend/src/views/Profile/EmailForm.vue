<script setup lang="ts">
import { ref } from "vue"
import { useRouter } from "vue-router"
import { toast } from "vue-sonner"
import * as z from "zod"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { t } from "@/i18n"
import { accountError } from "@/services/accountErrors"
import { logout } from "@/services/authService"
import { confirmEmailChange, requestEmailChange } from "@/services/userServices"
import AccountSection from "./AccountSection.vue"

const props = defineProps<{ userId: number }>()

const router = useRouter()
const failure = ref("")
/** The new address, once the code is on its way to it. */
const pendingEmail = ref("")

// One form with two steps. The fields of the other step are not on the page and have no value.
const { form, clearOnInput, submit } = useAppForm(z.object({
  newEmail: z.string().trim().default(""),
  emailPassword: z.string().default(""),
  code: z.string().trim().default(""),
}).superRefine(({ newEmail, emailPassword, code }, context) => {
  const add = (path: string, message: string) => context.addIssue({ code: "custom", path: [path], message })
  if (pendingEmail.value) {
    if (code.length !== 6) add("code", "account.invalid.code")
    return
  }
  if (!z.email().safeParse(newEmail).success) add("newEmail", "account.invalid.email")
  if (!emailPassword) add("emailPassword", "account.invalid.passwordEmpty")
}))

const onSubmit = submit(async ({ newEmail, emailPassword, code }) => {
  failure.value = ""
  const isConfirming = Boolean(pendingEmail.value)
  try {
    if (isConfirming) {
      await confirmEmailChange(props.userId, code)
      toast.success(t("profile.emailChanged"))
      logout()
      await router.push("/login")
    } else {
      await requestEmailChange(props.userId, { newEmail, currentPassword: emailPassword })
      form.resetForm()
      pendingEmail.value = newEmail
    }
  } catch (error) {
    failure.value = accountError(isConfirming ? "useCode" : "requestEmail", error)
  }
})
</script>

<template>
  <AccountSection :title="t('account.email')" :text="t('profile.emailHint')">
    <form class="grid gap-5" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
      <template v-if="pendingEmail">
        <Notice>{{ t('profile.emailCodeSent', { email: pendingEmail }) }}</Notice>
        <TextField name="code" autocomplete="one-time-code" :label="t('account.code')" />
      </template>
      <template v-else>
        <TextField name="newEmail" type="email" autocomplete="email" :label="t('profile.newEmail')" />
        <TextField name="emailPassword" type="password" autocomplete="current-password" :label="t('account.currentPassword')" />
      </template>
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <div class="flex flex-wrap gap-3">
        <Button type="submit" size="lg" :disabled="form.isSubmitting.value">{{ t(pendingEmail ? 'profile.confirmEmail' : 'account.sendCode') }}</Button>
        <Button v-if="pendingEmail" type="button" size="lg" variant="outline" @click="pendingEmail = ''">{{ t('actions.cancel') }}</Button>
      </div>
    </form>
  </AccountSection>
</template>
