<script setup lang="ts">
import { onUnmounted, ref } from "vue"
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
steam.run()
onUnmounted(steam.cancel)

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
  await steam.run()
})
const unlink = async () => {
  isAsking.value = false
  await act(async () => {
    await unlinkSteam()
    toast.success(t("steam.unlinked"))
    await steam.run()
  })
}
</script>

<template>
  <!-- A site without a Steam key has nothing to show here. -->
  <AccountSection v-if="steam.error.value || steam.data.value?.isAvailable || steam.isSlow.value" title="Steam" :text="t('steam.hint')">
    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <Notice v-if="steam.error.value" variant="error">
      {{ errorMessage(steam.error.value) }}
      <template #action><Button variant="outline" @click="steam.run()">{{ t('actions.retry') }}</Button></template>
    </Notice>
    <template v-else-if="steam.data.value?.isLinked">
      <p>{{ steam.data.value.syncedAt ? t('steam.synced', { age: formatAge(steam.data.value.syncedAt) }) : t('steam.neverSynced') }} {{ t('steam.automatic') }}</p>
      <div class="flex flex-wrap gap-3">
        <Button as-child size="lg"><RouterLink to="/library/import">{{ t('import.link') }}</RouterLink></Button>
        <Button variant="outline" size="lg" :disabled="isBusy" @click="sync">{{ t('steam.sync') }}</Button>
        <Button variant="outline" size="lg" :disabled="isBusy" @click="isAsking = true">{{ t('steam.unlink') }}</Button>
      </div>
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
