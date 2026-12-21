<script setup lang="ts">
import { computed, onUnmounted, ref, useId } from "vue"
import { RouterLink } from "vue-router"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { useRequest } from "@/composables/useRequest"
import { formatHours, t } from "@/i18n"
import { errorMessage } from "@/services/libraryService"
import { getSteam, listSteamGames } from "@/services/steamService"

type SteamGame = { appId: number; name: string; minutes: number }
const MAX_SHOWN = 8

const props = defineProps<{ hasHours: boolean; disabled: boolean }>()
const emit = defineEmits<{ choose: [appId: number] }>()

const id = useId()
const search = ref("")
const steam = useRequest((signal: AbortSignal) => getSteam(signal))
const games = useRequest((signal: AbortSignal) => listSteamGames(signal))
steam.run()
onUnmounted(() => {
  steam.cancel()
  games.cancel()
})

const found = computed(() => (games.data.value as SteamGame[] | null)
  ?.filter(({ name }) => name.toLowerCase().includes(search.value.trim().toLowerCase())))
const shown = computed(() => found.value?.slice(0, MAX_SHOWN))
const failure = computed(() => steam.error.value ?? games.error.value)
const retry = () => (steam.error.value ? steam : games).run()
</script>

<template>
  <section v-if="failure || steam.data.value?.isAvailable" class="grid justify-items-start gap-3">
    <h2 class="text-xl font-extrabold">Steam</h2>
    <Notice v-if="failure" variant="error" class="w-full">
      {{ errorMessage(failure) }}
      <template #action><Button variant="outline" @click="retry">{{ t('actions.retry') }}</Button></template>
    </Notice>
    <template v-if="steam.data.value && !steam.data.value.isLinked">
      <p>{{ t('steam.explain') }}</p>
      <Button as-child variant="outline" size="lg"><RouterLink to="/profile?tab=account">{{ t('steam.toAccount') }}</RouterLink></Button>
    </template>
    <template v-else-if="steam.data.value && !shown">
      <p>{{ t(props.hasHours ? 'steam.found' : 'steam.notFound') }}</p>
      <Skeleton v-if="games.isSlow.value" class="h-24 w-full" />
      <Button v-else variant="outline" size="lg" :disabled="games.isPending.value" @click="games.run()">{{ t('steam.choose') }}</Button>
    </template>
    <template v-else-if="shown">
      <Label :for="id">{{ t('steam.search') }}</Label>
      <Input :id="id" v-model="search" type="search" autocomplete="off" />
      <ul v-if="shown.length" class="w-full divide-y rounded-lg border bg-card">
        <li v-for="game in shown" :key="game.appId" class="flex items-center justify-between gap-3 px-4 py-2">
          <span class="min-w-0"><span class="font-semibold wrap-anywhere">{{ game.name }}</span><span class="block text-sm text-muted-foreground">{{ formatHours(game.minutes) }}</span></span>
          <Button variant="outline" class="h-11" :disabled="disabled" @click="emit('choose', game.appId)">{{ t('steam.use') }}<span class="sr-only">{{ game.name }}</span></Button>
        </li>
      </ul>
      <p role="status">{{ found?.length ? t('steam.shown', { shown: shown.length, total: found.length }) : t('steam.noMatch') }}</p>
    </template>
  </section>
</template>
