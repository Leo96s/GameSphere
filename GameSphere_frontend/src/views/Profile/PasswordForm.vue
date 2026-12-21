<script setup lang="ts">
import { ref } from "vue"
import { toast } from "vue-sonner"
import * as z from "zod"
import PasswordStrength from "@/components/account/PasswordStrength.vue"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { t } from "@/i18n"
import { accountError } from "@/services/accountErrors"
import { changePassword } from "@/services/userServices"
import AccountSection from "./AccountSection.vue"

const props = defineProps<{ userId: number }>()

const failure = ref("")
const { form, clearOnInput, submit } = useAppForm(z.object({
  currentPassword: z.string().min(1, "account.invalid.passwordEmpty"),
  newPassword: z.string().min(8, "account.invalid.password"),
}))

const onSubmit = submit(async ({ currentPassword, newPassword }) => {
  failure.value = ""
  try {
    await changePassword(props.userId, { currentPassword, newPassword })
    form.resetForm()
    toast.success(t("profile.passwordSaved"))
  } catch (error) {
    failure.value = accountError("changePassword", error)
  }
})
</script>

<template>
  <AccountSection :title="t('profile.password')">
    <form class="grid gap-5" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
      <TextField name="currentPassword" type="password" autocomplete="current-password" :label="t('account.currentPassword')" />
      <div class="grid gap-2">
        <TextField name="newPassword" type="password" autocomplete="new-password" :label="t('account.newPassword')" :hint="t('account.passwordHint')" />
        <PasswordStrength :password="form.values.newPassword" />
      </div>
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <Button type="submit" size="lg" class="justify-self-start" :disabled="form.isSubmitting.value">{{ t('profile.savePassword') }}</Button>
    </form>
  </AccountSection>
</template>
