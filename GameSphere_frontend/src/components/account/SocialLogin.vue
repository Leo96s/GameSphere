<script setup lang="ts">
import { ref } from "vue"
import { useRouter } from "vue-router"
import githubLogo from "@/assets/logos/github.png"
import googleLogo from "@/assets/logos/google.png"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { t } from "@/i18n"
import { social_login } from "@/services/authService"
import { pathAfterSignIn } from "@/services/deviceService"
import { auth, githubProvider, googleProvider, signInWithPopup } from "@/services/firebase"
import { socialAuthError } from "@/utils/socialAuthFeedback"

/** The first sign-in with a provider also creates the account. */
const router = useRouter()
const failure = ref("")
const isPending = ref(false)
const providers = [
  { name: "Google", logo: googleLogo, provider: googleProvider },
  { name: "GitHub", logo: githubLogo, provider: githubProvider },
]

const signIn = async (provider: typeof googleProvider | typeof githubProvider) => {
  failure.value = ""
  isPending.value = true
  try {
    const { user } = await signInWithPopup(auth, provider)
    await social_login(await user.getIdToken())
    await router.push(pathAfterSignIn())
  } catch (error) {
    failure.value = socialAuthError(error) ?? ""
  } finally {
    isPending.value = false
  }
}
</script>

<template>
  <div class="grid gap-4">
    <div class="grid grid-cols-2 gap-3">
      <Button v-for="{ name, logo, provider } in providers" :key="name" type="button" variant="outline" class="h-11 bg-card" :disabled="isPending" @click="signIn(provider)">
        <span class="grid size-6 place-items-center rounded-full bg-white"><img :src="logo" alt="" class="size-5"></span>
        <span class="sr-only">{{ t('account.continueWith') }}</span>{{ name }}
      </Button>
    </div>
    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <p class="flex items-center gap-3 text-sm text-muted-foreground before:h-px before:flex-1 before:bg-border after:h-px after:flex-1 after:bg-border">{{ t('account.orEmail') }}</p>
  </div>
</template>
