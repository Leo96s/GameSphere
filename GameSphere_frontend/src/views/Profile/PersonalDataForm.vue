<script setup lang="ts">
import { ref } from "vue"
import { toast } from "vue-sonner"
import * as z from "zod"
import GenderSelect from "@/components/account/GenderSelect.vue"
import TextField from "@/components/account/TextField.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { useAppForm } from "@/composables/useAppForm"
import { Gender } from "@/enums/Gender"
import { t } from "@/i18n"
import { accountError } from "@/services/accountErrors"
import { editUser } from "@/services/userServices"
import AccountSection from "./AccountSection.vue"

const props = defineProps<{ user: { id: number; firstName: string; lastName: string; gender: number; image?: string | null } }>()
const emit = defineEmits<{ updated: [user: unknown] }>()

const failure = ref("")
const { form, clearOnInput, submit } = useAppForm(z.object({
  firstName: z.string().trim().min(1, "account.invalid.required"),
  lastName: z.string().trim().min(1, "account.invalid.required"),
  gender: z.string(),
}))
form.setValues({
  firstName: props.user.firstName ?? "",
  lastName: props.user.lastName ?? "",
  gender: Object.entries(Gender).find(([, value]) => value === Number(props.user.gender ?? Gender.other))?.[0] ?? "other",
}, false)

const onSubmit = submit(async ({ firstName, lastName, gender }) => {
  failure.value = ""
  try {
    emit("updated", await editUser(props.user.id, { firstName, lastName, gender: Gender[gender as keyof typeof Gender], image: props.user.image ?? null }))
    toast.success(t("profile.dataSaved"))
  } catch (error) {
    failure.value = accountError("editUser", error)
  }
})
</script>

<template>
  <AccountSection :title="t('profile.data')">
    <form class="grid gap-5" novalidate @submit.prevent="onSubmit" @input="clearOnInput">
      <div class="grid items-start gap-5 sm:grid-cols-2">
        <TextField name="firstName" autocomplete="given-name" :label="t('account.firstName')" />
        <TextField name="lastName" autocomplete="family-name" :label="t('account.lastName')" />
      </div>
      <GenderSelect />
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <Button type="submit" size="lg" class="justify-self-start" :disabled="form.isSubmitting.value">{{ t('profile.saveData') }}</Button>
    </form>
  </AccountSection>
</template>
