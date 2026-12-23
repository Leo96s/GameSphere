<script setup lang="ts">
import { ref } from "vue"
import { RouterLink, useRouter } from "vue-router"
import * as z from "zod"
import cover from "@/assets/landing/sea.svg"
import AuthLayout from "@/components/account/AuthLayout.vue"
import SocialLogin from "@/components/account/SocialLogin.vue"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { t } from "@/i18n"
import { accountError } from "@/services/accountErrors"
import { login } from "@/services/authService"
import { pathAfterSignIn } from "@/services/deviceService"

const router = useRouter()
const failure = ref("")
const { form, clearOnInput, submit } = useAppForm(z.object({
  email: z.string().trim().pipe(z.email("account.invalid.email")),
  password: z.string().min(1, "account.invalid.passwordEmpty"),
}))

const onSubmit = submit(async ({ email, password }) => {
  failure.value = ""
  try {
    await login(email, password)
    await router.push(pathAfterSignIn())
  } catch (error) {
    failure.value = accountError("signIn", error)
  }
})
</script>

<template>
  <AuthLayout :title="t('account.signInTitle')" :game="{ title: 'Dave the Diver', color: 'sea', cover }">
    <SocialLogin />
    <form class="grid gap-5" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
      <TextField name="email" type="email" autocomplete="email" :label="t('account.email')" />
      <TextField name="password" type="password" autocomplete="current-password" :label="t('account.password')" />
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <Button type="submit" size="lg" class="h-11" :disabled="form.isSubmitting.value">{{ t(form.isSubmitting.value ? 'account.signingIn' : 'nav.signIn') }}</Button>
    </form>
    <ul class="grid gap-1 text-sm">
      <li><RouterLink to="/register" class="link">{{ t('account.noAccount') }}</RouterLink></li>
      <li><RouterLink to="/forgetPassword/sentCode" class="link">{{ t('account.forgot') }}</RouterLink></li>
      <li><RouterLink to="/recoverAccount/sentCode" class="link">{{ t('account.deactivated') }}</RouterLink></li>
    </ul>
  </AuthLayout>
</template>
