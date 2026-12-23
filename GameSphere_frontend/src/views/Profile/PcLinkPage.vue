<script setup lang="ts">
import { ref, useId, watch } from "vue"
import { RouterLink, useRoute, useRouter } from "vue-router"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { t } from "@/i18n"
import { getCurrentUser } from "@/services/authService"
import {
  approvePairing, clearPendingCode, denyPairing, getPairing, normalizeUserCode, readPendingCode, savePendingCode,
} from "@/services/deviceService"
import { errorCode, errorMessage } from "@/services/libraryService"

/** The app on a PC opens this page with "#code=XXXX-XXXX". Nothing is decided without a click. */
const route = useRoute()
const router = useRouter()
const id = useId()
const code = ref<string | null>(null)
const isSignedIn = ref(Boolean(getCurrentUser()))
const outcome = ref<"" | "approved" | "denied" | "gone" | "maybeLinked">("")
const failure = ref("")
const isFull = ref(false)
const isBusy = ref(false)
const typed = ref<string | number>("")
const isTypedWrong = ref(false)
// The code of an approval that ended without a clear answer, so the PC may be linked all the same.
let unanswered: string | null = null
const pairing = useRequest((userCode: string, signal: AbortSignal) => getPairing(userCode, signal))

const askToSignIn = () => {
  savePendingCode(code.value)
  isSignedIn.value = false
}

/** The code cannot be used any more. */
const forget = (userCode?: string) => {
  clearPendingCode()
  code.value = null
  typed.value = ""
  outcome.value = userCode && userCode === unanswered ? "maybeLinked" : "gone"
}

/** Looks up what the current code is for. */
const load = async () => {
  const userCode = code.value
  await pairing.run(userCode)
  const error = pairing.error.value as any
  if (code.value !== userCode || !error) return
  if (error.response?.status === 401) askToSignIn()
  else if (errorCode(error) === "pairing_not_found") forget(userCode)
}

const show = (userCode: string) => {
  // The PC of an earlier code must never show next to this one.
  pairing.cancel()
  pairing.data.value = null
  pairing.error.value = null
  code.value = userCode
  outcome.value = ""
  failure.value = ""
  isFull.value = false
  isTypedWrong.value = false
  if (isSignedIn.value) load()
  else savePendingCode(userCode)
}

watch(() => route.hash, (hash) => {
  const value = new URLSearchParams(hash.slice(1)).get("code")
  if (value === null) return
  // The code must not stay in the address or in the history.
  router.replace({ path: route.path })
  clearPendingCode()
  const userCode = normalizeUserCode(value)
  if (userCode) show(userCode)
  else forget()
}, { immediate: true })

const pending = readPendingCode()
if (!code.value && !outcome.value && pending) show(pending)

const submit = () => {
  const userCode = normalizeUserCode(typed.value)
  if (userCode) show(userCode)
  else isTypedWrong.value = true
}

const decide = async (isApproved: boolean) => {
  // A second click can arrive before the buttons look disabled.
  if (isBusy.value) return
  const userCode = code.value
  isBusy.value = true
  failure.value = ""
  isFull.value = false
  try {
    await (isApproved ? approvePairing : denyPairing)(userCode)
    clearPendingCode()
    if (code.value === userCode) outcome.value = isApproved ? "approved" : "denied"
  } catch (error: any) {
    if (code.value !== userCode) return
    if (isApproved && (!error.response || error.response.status >= 500)) unanswered = userCode
    // A full account proves that the request is still waiting.
    else if (errorCode(error) === "device_limit") unanswered = null
    if (error.response?.status === 401) askToSignIn()
    else if (errorCode(error) === "pairing_not_found") forget(userCode)
    else {
      failure.value = errorMessage(error)
      isFull.value = errorCode(error) === "device_limit"
    }
  } finally {
    isBusy.value = false
  }
}
</script>

<template>
  <section class="mx-auto grid w-full max-w-2xl justify-items-start gap-6 px-4 py-12 sm:px-8">
    <h1 class="text-4xl font-black">{{ t('devices.linkTitle') }}</h1>

    <template v-if="outcome === 'approved' || outcome === 'denied'">
      <Notice :variant="outcome === 'approved' ? 'success' : 'info'" class="w-full">{{ t(`devices.${outcome}`) }}</Notice>
      <Button as-child size="lg" variant="outline"><RouterLink to="/profile?tab=account">{{ t('devices.seeAll') }}</RouterLink></Button>
    </template>

    <template v-else-if="code && !isSignedIn">
      <p>{{ t('devices.signIn') }}</p>
      <p class="font-mono text-2xl font-bold tracking-widest">{{ code }}</p>
      <div class="flex flex-wrap gap-3">
        <Button as-child size="lg"><RouterLink to="/login">{{ t('nav.signIn') }}</RouterLink></Button>
        <Button as-child size="lg" variant="outline"><RouterLink to="/register">{{ t('nav.signUp') }}</RouterLink></Button>
      </div>
    </template>

    <template v-else-if="code">
      <template v-if="pairing.data.value">
        <dl class="grid w-full gap-3 rounded-lg border bg-card p-6">
          <div>
            <dt class="text-sm text-muted-foreground">{{ t('devices.name') }}</dt>
            <dd class="text-2xl font-extrabold wrap-anywhere"><bdi>{{ pairing.data.value.name }}</bdi></dd>
          </div>
          <div>
            <dt class="text-sm text-muted-foreground">{{ t('devices.system') }}</dt>
            <dd class="font-semibold">{{ t(`devices.platforms.${pairing.data.value.platform}`) }}</dd>
          </div>
          <div>
            <dt class="text-sm text-muted-foreground">{{ t('devices.code') }}</dt>
            <dd class="font-mono text-2xl font-bold tracking-widest">{{ code }}</dd>
          </div>
        </dl>
        <Notice variant="warning" class="w-full">{{ t('devices.warning') }}</Notice>
        <Notice v-if="failure" variant="error" class="w-full">
          {{ failure }}
          <template v-if="isFull" #action>
            <Button as-child variant="outline"><RouterLink to="/profile?tab=account">{{ t('devices.seeAll') }}</RouterLink></Button>
          </template>
        </Notice>
        <div class="flex flex-wrap gap-3">
          <Button size="lg" :disabled="isBusy" @click="decide(true)">{{ t('devices.approve') }}</Button>
          <Button size="lg" variant="outline" :disabled="isBusy" @click="decide(false)">{{ t('devices.deny') }}</Button>
        </div>
      </template>
      <Notice v-else-if="pairing.error.value" variant="error" class="w-full">
        {{ errorMessage(pairing.error.value) }}
        <template #action><Button variant="outline" @click="load">{{ t('actions.retry') }}</Button></template>
      </Notice>
      <Skeleton v-else class="h-60 w-full" />
    </template>

    <template v-else>
      <Notice v-if="outcome === 'gone'" variant="error" class="w-full">{{ t('errors.pairing_not_found') }}</Notice>
      <Notice v-else-if="outcome === 'maybeLinked'" variant="warning" class="w-full">
        {{ t('devices.maybeLinked') }}
        <template #action>
          <Button as-child variant="outline"><RouterLink to="/profile?tab=account">{{ t('devices.seeAll') }}</RouterLink></Button>
        </template>
      </Notice>
      <form class="grid w-full max-w-sm justify-items-start gap-3" novalidate @submit.prevent="submit">
        <label :for="id" class="font-semibold">{{ t('devices.typeCode') }}</label>
        <Input
          :id="id" v-model="typed" autocomplete="off" autocapitalize="characters" spellcheck="false" maxlength="20"
          class="h-11 bg-card font-mono tracking-widest uppercase" :aria-invalid="isTypedWrong" :aria-describedby="isTypedWrong ? `${id}-wrong` : undefined"
          @input="isTypedWrong = false"
        />
        <p v-if="isTypedWrong" :id="`${id}-wrong`" role="alert" class="text-sm text-destructive">{{ t('devices.wrongCode') }}</p>
        <Button type="submit" size="lg">{{ t('devices.next') }}</Button>
      </form>
    </template>
  </section>
</template>
