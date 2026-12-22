<script setup lang="ts">
import { onUnmounted, ref, shallowRef } from "vue"
import { RouterLink } from "vue-router"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Dialog } from "@/components/ui/dialog"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { formatAge, t, tn } from "@/i18n"
import { errorMessage } from "@/services/libraryService"
import { getSteam, getSteamLoginUrl, syncSteam, unlinkSteam } from "@/services/steamService"
import AccountSection from "./AccountSection.vue"

const steam = useRequest((signal: AbortSignal) => getSteam(signal))

// While games wait to be read, the page asks again every 5 s, for 2 minutes at most.
const POLL_EVERY = 5000
const MAX_POLLS = 24
let timer: ReturnType<typeof setTimeout> | undefined
let polls = 0
let wasWaiting = false
let isUnmounted = false
/** What the page shows. An automatic refresh that fails keeps what is on the screen and says nothing. */
const loadError = shallowRef<unknown>(null)
const load = async (isAutomatic: boolean) => {
  clearTimeout(timer)
  await steam.run()
  // Only the timer of the last answer stays.
  clearTimeout(timer)
  if (isUnmounted) return
  const again = () => { timer = setTimeout(load, POLL_EVERY, true) }
  if (steam.error.value) {
    if (!isAutomatic) loadError.value = steam.error.value
    else if (polls++ < MAX_POLLS) again()
    return
  }
  loadError.value = null
  if (steam.data.value?.isLinked && steam.data.value.pendingGames > 0) {
    wasWaiting = true
    if (polls++ < MAX_POLLS) again()
  } else if (wasWaiting) {
    // 0 does not mean finished, because the last ones can still be being read.
    wasWaiting = false
    polls = 0
    again()
  }
}
const reload = () => {
  polls = 0
  wasWaiting = false
  return load(false)
}
load(false)
onUnmounted(() => {
  isUnmounted = true
  clearTimeout(timer)
  steam.cancel()
})

const isBusy = ref(false)
const isAsking = ref(false)
const failure = ref("")

const act = async (action: () => Promise<unknown>) => {
  isBusy.value = true
  failure.value = ""
  try {
    await action()
  } catch (error) {
    failure.value = errorMessage(error)
  } finally {
    isBusy.value = false
  }
}

const link = () => act(async () => { window.location.assign(await getSteamLoginUrl()) })
const sync = () => act(async () => {
  toast.success(tn("steam.updated", await syncSteam()))
  await reload()
})
const unlink = async () => {
  isAsking.value = false
  await act(async () => {
    await unlinkSteam()
    toast.success(t("steam.unlinked"))
    await reload()
  })
}
</script>

<template>
  <!-- A site without a Steam key has nothing to show here. -->
  <AccountSection v-if="loadError || steam.data.value?.isAvailable || steam.isSlow.value" title="Steam" :text="t('steam.hint')">
    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <Notice v-if="loadError" variant="error">
      {{ errorMessage(loadError) }}
      <template #action><Button variant="outline" @click="reload">{{ t('actions.retry') }}</Button></template>
    </Notice>
    <template v-else-if="steam.data.value?.isLinked">
      <div>
        <p>{{ steam.data.value.syncedAt ? t('steam.synced', { age: formatAge(steam.data.value.syncedAt) }) : t('steam.neverSynced') }} {{ t('steam.automatic') }}</p>
        <p role="status" class="font-semibold" :class="{ 'mt-2': steam.data.value.pendingGames }">{{ steam.data.value.pendingGames ? tn('steam.pending', steam.data.value.pendingGames) : '' }}</p>
      </div>
      <div class="flex flex-wrap gap-3">
        <Button as-child size="lg"><RouterLink to="/library/import">{{ t('import.link') }}</RouterLink></Button>
        <Button variant="outline" size="lg" :disabled="isBusy" @click="sync">{{ t('steam.sync') }}</Button>
        <Button variant="outline" size="lg" :disabled="isBusy" @click="isAsking = true">{{ t('steam.unlink') }}</Button>
      </div>
      <p class="text-sm text-muted-foreground">{{ t('steam.syncHint') }}</p>
    </template>
    <template v-else-if="steam.data.value">
      <p>{{ t('steam.explain') }}</p>
      <Button size="lg" class="justify-self-start" :disabled="isBusy" @click="link">{{ t('steam.link') }}</Button>
    </template>
    <Skeleton v-else class="h-24" />
    <p class="text-sm text-muted-foreground">{{ t('steam.independent') }}</p>

    <Dialog v-model:open="isAsking" :title="t('steam.unlinkAsk')">
      <p>{{ t('steam.unlinkBody') }}</p>
      <template #footer>
        <Button variant="outline" size="lg" @click="isAsking = false">{{ t('actions.cancel') }}</Button>
        <Button variant="destructive" size="lg" @click="unlink">{{ t('steam.unlink') }}</Button>
      </template>
    </Dialog>
  </AccountSection>
</template>
