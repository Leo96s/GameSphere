<script setup lang="ts">
import { ref } from "vue"
import { CheckIcon } from "lucide-vue-next"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { t } from "@/i18n"
import { auth, githubProvider, googleProvider, linkWithPopup, signInWithPopup } from "@/services/firebase"
import { getLinkedProviderIds, socialAuthError } from "@/utils/socialAuthFeedback"
import AccountSection from "./AccountSection.vue"

const props = defineProps<{ email: string }>()

const providers = [
  { id: "google.com", label: "Google", instance: googleProvider },
  { id: "github.com", label: "GitHub", instance: githubProvider },
]
const isThisUser = (email?: string | null) => email?.toLowerCase() === props.email?.toLowerCase()

// The list of accounts comes from the provider, so the user first signs in with one of them.
const isVerified = ref(Boolean(auth.currentUser) && isThisUser(auth.currentUser?.email))
const linked = ref<string[]>(getLinkedProviderIds(auth.currentUser, props.email))
const pending = ref("")
const failure = ref("")

const open = async (provider: (typeof providers)[number]) => {
  failure.value = ""
  pending.value = provider.id
  try {
    const { user } = isVerified.value && auth.currentUser
      ? await linkWithPopup(auth.currentUser, provider.instance)
      : await signInWithPopup(auth, provider.instance)
    if (!isThisUser(user.email)) {
      failure.value = t("profile.otherEmail")
      return
    }
    isVerified.value = true
    linked.value = user.providerData.map(({ providerId }: { providerId: string }) => providerId)
  } catch (error) {
    failure.value = socialAuthError(error) ?? ""
  } finally {
    pending.value = ""
  }
}
</script>

<template>
  <AccountSection :title="t('profile.linked')" :text="t(isVerified ? 'profile.linkedHint' : 'profile.verifyHint')">
    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <ul class="divide-y rounded-lg border bg-card">
      <li v-for="provider in providers" :key="provider.id" class="flex min-h-16 items-center justify-between gap-3 px-4 py-2">
        <span class="font-semibold">{{ provider.label }}</span>
        <span v-if="linked.includes(provider.id)" class="flex items-center gap-1.5 text-sm"><CheckIcon class="size-4 text-success" aria-hidden="true" />{{ t('profile.connected') }}</span>
        <Button v-else type="button" variant="outline" class="h-11" :disabled="Boolean(pending)" @click="open(provider)">
          {{ t(isVerified ? 'profile.connect' : 'profile.verify') }}<span class="sr-only">{{ provider.label }}</span>
        </Button>
      </li>
    </ul>
  </AccountSection>
</template>
