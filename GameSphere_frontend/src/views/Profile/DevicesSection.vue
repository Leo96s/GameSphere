<script setup lang="ts">
import { ref, shallowRef } from "vue"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Dialog } from "@/components/ui/dialog"
import { Notice } from "@/components/ui/notice"
import { useRequest } from "@/composables/useRequest"
import { formatAge, t } from "@/i18n"
import { deleteDevice, listDevices } from "@/services/deviceService"
import { errorCode, errorMessage } from "@/services/libraryService"
import AccountSection from "./AccountSection.vue"

type Device = { id: number; name: string; platform: string; lastUsedAt: string | null }

// A failed load stays quiet: most people have no PC and nothing to do about it here.
const devices = useRequest((signal: AbortSignal) => listDevices(signal))
devices.run()

const chosen = shallowRef<Device | null>(null)
const isAsking = ref(false)
const isBusy = ref(false)
const failure = ref("")

const ask = (device: Device) => {
  chosen.value = device
  isAsking.value = true
}

const unlink = async () => {
  if (isBusy.value) return
  const { id } = chosen.value!
  isAsking.value = false
  isBusy.value = true
  failure.value = ""
  try {
    await deleteDevice(id)
    devices.data.value = devices.data.value.filter((device: Device) => device.id !== id)
    toast.success(t("devices.unlinked"))
  } catch (error) {
    failure.value = errorMessage(error)
    // It was already gone, so the list on the screen is old.
    if (errorCode(error) === "device_not_found") await devices.run()
  } finally {
    isBusy.value = false
  }
}
</script>

<template>
  <AccountSection v-if="devices.data.value?.length || failure" :title="t('devices.title')" :text="t('devices.hint')">
    <Notice v-if="failure" variant="error">{{ failure }}</Notice>
    <ul v-if="devices.data.value?.length" class="divide-y rounded-lg border bg-card">
      <li v-for="device in devices.data.value" :key="device.id" class="flex min-h-16 flex-wrap items-center justify-between gap-3 px-4 py-2">
        <div class="min-w-0">
          <p class="font-semibold wrap-anywhere"><bdi>{{ device.name }}</bdi></p>
          <p class="text-sm text-muted-foreground">{{ t(`devices.platforms.${device.platform}`) }}. {{ device.lastUsedAt ? t('devices.lastUsed', { age: formatAge(device.lastUsedAt) }) : t('devices.neverUsed') }}</p>
        </div>
        <Button variant="outline" class="h-11" :disabled="isBusy" @click="ask(device)">
          {{ t('devices.unlink') }} <span class="sr-only">{{ device.name }}</span>
        </Button>
      </li>
    </ul>

    <Dialog v-model:open="isAsking" :title="t('devices.unlinkAsk', { name: chosen?.name })">
      <p>{{ t('devices.unlinkBody') }}</p>
      <template #footer>
        <Button variant="outline" size="lg" @click="isAsking = false">{{ t('actions.cancel') }}</Button>
        <Button variant="destructive" size="lg" @click="unlink">{{ t('devices.unlink') }}</Button>
      </template>
    </Dialog>
  </AccountSection>
</template>
