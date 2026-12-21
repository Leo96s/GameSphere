<script setup lang="ts">
import { ref, useId } from "vue"
import { useRouter } from "vue-router"
import * as z from "zod"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { Dialog } from "@/components/ui/dialog"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { t } from "@/i18n"
import { accountError } from "@/services/accountErrors"
import { logout } from "@/services/authService"
import { deactivateAccount } from "@/services/userServices"
import AccountSection from "./AccountSection.vue"

const props = defineProps<{ userId: number }>()

const formId = useId()
const router = useRouter()
const isOpen = ref(false)
const failure = ref("")
const { form, clearOnInput, submit } = useAppForm(z.object({ deactivatePassword: z.string().min(1, "account.invalid.passwordEmpty") }))

const open = () => {
  form.resetForm()
  failure.value = ""
  isOpen.value = true
}

const onSubmit = submit(async ({ deactivatePassword }) => {
  failure.value = ""
  try {
    await deactivateAccount(props.userId, { currentPassword: deactivatePassword })
    logout()
    await router.push("/")
  } catch (error) {
    failure.value = accountError("deactivate", error)
  }
})
</script>

<template>
  <AccountSection :title="t('profile.deactivate')" :text="t('profile.deactivateHint')">
    <Button variant="outline" size="lg" class="justify-self-start text-destructive" @click="open">{{ t('profile.deactivate') }}</Button>
    <Dialog v-model:open="isOpen" :title="t('profile.deactivateAsk')">
      <p>{{ t('profile.deactivateBody') }}</p>
      <form :id="formId" class="grid gap-4" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
        <TextField name="deactivatePassword" type="password" autocomplete="current-password" :label="t('account.currentPassword')" />
        <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      </form>
      <template #footer>
        <Button variant="outline" size="lg" @click="isOpen = false">{{ t('actions.cancel') }}</Button>
        <Button type="submit" :form="formId" variant="destructive" size="lg" :disabled="form.isSubmitting.value">{{ t('profile.deactivate') }}</Button>
      </template>
    </Dialog>
  </AccountSection>
</template>
