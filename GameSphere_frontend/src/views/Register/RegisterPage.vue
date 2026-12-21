<script setup lang="ts">
import { ref } from "vue"
import { RouterLink, useRouter } from "vue-router"
import { toast } from "vue-sonner"
import * as z from "zod"
import cover from "@/assets/landing/blocks.svg"
import AuthLayout from "@/components/account/AuthLayout.vue"
import GenderSelect from "@/components/account/GenderSelect.vue"
import PasswordStrength from "@/components/account/PasswordStrength.vue"
import SocialLogin from "@/components/account/SocialLogin.vue"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { FormControl, FormField, FormItem, FormLabel, FormMessage } from "@/components/ui/form"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { t } from "@/i18n"
import User from "@/models/User"
import { accountError } from "@/services/accountErrors"
import { createUser } from "@/services/userServices"

const router = useRouter()
const failure = ref("")
const { form, clearOnInput, submit } = useAppForm(z.object({
  firstName: z.string().trim().min(1, "account.invalid.required"),
  lastName: z.string().trim().min(1, "account.invalid.required"),
  email: z.string().trim().pipe(z.email("account.invalid.email")),
  password: z.string().min(8, "account.invalid.password"),
  gender: z.string().min(1, "account.invalid.gender"),
  acceptedPolicy: z.boolean().refine((value) => value, "account.invalid.policy"),
}))

const onSubmit = submit(async (values) => {
  failure.value = ""
  try {
    await createUser(new User(values))
    toast.success(t("account.created"))
    await router.push("/login")
  } catch (error) {
    failure.value = accountError("signUp", error)
  }
})
</script>

<template>
  <AuthLayout :title="t('nav.signUp')" :lede="t('account.signUpLede')" :game="{ title: 'Minecraft', color: 'green', cover }">
    <SocialLogin />
    <form class="grid gap-5" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
      <div class="grid items-start gap-5 sm:grid-cols-2">
        <TextField name="firstName" autocomplete="given-name" :label="t('account.firstName')" />
        <TextField name="lastName" autocomplete="family-name" :label="t('account.lastName')" />
      </div>
      <TextField name="email" type="email" autocomplete="email" :label="t('account.email')" />
      <div class="grid gap-2">
        <TextField name="password" type="password" autocomplete="new-password" :label="t('account.password')" :hint="t('account.passwordHint')" />
        <PasswordStrength :password="form.values.password" />
      </div>
      <GenderSelect placeholder />
      <FormField v-slot="{ value, handleChange }" name="acceptedPolicy">
        <FormItem>
          <div class="flex min-h-11 items-center gap-3">
            <FormControl>
              <input name="acceptedPolicy" type="checkbox" class="size-5 accent-primary" :checked="value" @change="handleChange(($event.target as HTMLInputElement).checked)">
            </FormControl>
            <FormLabel>{{ t('account.policy') }}</FormLabel>
          </div>
          <RouterLink to="/privacy" target="_blank" class="link justify-self-start text-sm">{{ t('account.readPolicy') }}</RouterLink>
          <FormMessage />
        </FormItem>
      </FormField>
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <Button type="submit" size="lg" class="h-11" :disabled="form.isSubmitting.value">{{ t(form.isSubmitting.value ? 'account.creating' : 'nav.signUp') }}</Button>
    </form>
    <RouterLink to="/login" class="link text-sm">{{ t('account.hasAccount') }}</RouterLink>
  </AuthLayout>
</template>
