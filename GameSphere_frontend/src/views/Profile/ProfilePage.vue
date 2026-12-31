<script setup lang="ts">
import { computed, ref } from "vue"
import { RouterLink, useRoute } from "vue-router"
import LevelBar from "@/components/game/LevelBar.vue"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { Skeleton } from "@/components/ui/skeleton"
import { Tabs } from "@/components/ui/tabs"
import { useRequest } from "@/composables/useRequest"
import AchievementRow from "@/features/library/AchievementRow.vue"
import MedalChip from "@/features/medals/MedalChip.vue"
import { bestMedals, medalName, tierName, type Medal } from "@/features/medals/medals"
import { formatBytes, formatDate, formatNumber, t, tn } from "@/i18n"
import { getCurrentUser } from "@/services/authService"
import { errorMessage, getMedals, getPlayerProgress, getRecentAchievements, getStorage } from "@/services/libraryService"
import { getUser } from "@/services/userServices"
import DeactivateAccount from "./DeactivateAccount.vue"
import DevicesSection from "./DevicesSection.vue"
import EmailForm from "./EmailForm.vue"
import LinkedAccounts from "./LinkedAccounts.vue"
import PasswordForm from "./PasswordForm.vue"
import PersonalDataForm from "./PersonalDataForm.vue"
import SteamSection from "./SteamSection.vue"

const tab = ref(useRoute().query.tab === "account" ? "account" : "progress")
const tabs = computed(() => ["progress", "account"].map((value) => ({ value, label: t(`profile.tabs.${value}`) })))

/* The parts load on their own, so a failure in one does not hide the others. */
const userRequest = useRequest(() => getUser(getCurrentUser()?.id))
const playerRequest = useRequest((signal: AbortSignal) => getPlayerProgress(signal))
const recentRequest = useRequest((signal: AbortSignal) => getRecentAchievements(signal))
const medalsRequest = useRequest((signal: AbortSignal) => getMedals(signal))
const storageRequest = useRequest((signal: AbortSignal) => getStorage(signal))
const loadProgress = () => [playerRequest, recentRequest, medalsRequest, storageRequest].forEach((request) => request.run())
userRequest.run()
loadProgress()

// The name of the last visit shows while the account loads.
const user = computed(() => userRequest.data.value ?? getCurrentUser())
const player = computed(() => playerRequest.data.value)
const recent = computed(() => recentRequest.data.value)
const topMedals = computed(() => {
  const medals = medalsRequest.data.value as Medal[] | null
  return medals && bestMedals(medals)
})
const storage = computed(() => storageRequest.data.value)
const progressError = computed(() => playerRequest.error.value ?? recentRequest.error.value ?? medalsRequest.error.value ?? storageRequest.error.value)

const updateUser = (answer: unknown) => {
  userRequest.data.value = answer
  localStorage.setItem("user", JSON.stringify(answer))
  window.dispatchEvent(new Event("user-updated"))
}
</script>

<template>
  <section class="mx-auto w-full max-w-[1200px] px-4 py-8 sm:px-8 sm:py-12">
    <header class="mb-8 grid items-end gap-8 lg:grid-cols-2 lg:gap-12">
      <div class="flex min-w-0 items-center gap-5">
        <span class="grid size-20 shrink-0 place-items-center rounded-lg bg-primary text-3xl font-black text-primary-foreground uppercase sm:size-24" aria-hidden="true">{{ user?.firstName?.charAt(0) }}{{ user?.lastName?.charAt(0) }}</span>
        <div class="min-w-0">
          <h1 class="text-3xl leading-tight font-black wrap-anywhere sm:text-4xl">{{ user?.firstName }} {{ user?.lastName }}</h1>
          <p class="mt-1 text-muted-foreground">
            <template v-if="user?.registrationDate">{{ t('profile.since', { date: formatDate(user.registrationDate) }) }}. </template>{{ t('profile.private') }}
          </p>
        </div>
      </div>
      <LevelBar v-if="player" :level="player.level" :xp-in-level="player.xpInLevel" :xp-for-next-level="player.xpForNextLevel" />
      <Skeleton v-else-if="playerRequest.isSlow.value" class="h-20" />
    </header>

    <Tabs v-model="tab" :tabs="tabs" :label="t('profile.sections')">
      <template #progress>
        <Notice v-if="progressError" variant="error" class="mb-6">
          {{ errorMessage(progressError) }}
          <template #action>
            <Button v-if="progressError.response?.status === 401" as-child variant="outline"><RouterLink to="/login">{{ t('nav.signIn') }}</RouterLink></Button>
            <Button v-else variant="outline" @click="loadProgress">{{ t('actions.retry') }}</Button>
          </template>
        </Notice>
        <div class="grid gap-10 lg:grid-cols-[1.6fr_1fr] lg:gap-12">
          <section v-if="recent" aria-labelledby="recent">
            <h2 id="recent" class="text-2xl font-extrabold">{{ t('profile.recent') }}</h2>
            <p v-if="player" class="mt-1 text-muted-foreground">{{ tn('library.achievements', player.completed) }}, {{ formatNumber(player.xp) }} XP</p>
            <div v-if="recent.length" class="ach mt-3">
              <ul class="ach-rows p-2">
                <AchievementRow v-for="item in recent" :key="`${item.gameId}-${item.achievement.id}`" :achievement="item.achievement">
                  <RouterLink :to="`/library/${item.gameId}`" class="inline-flex min-h-6 items-center text-xs text-(--ach-text-soft) underline underline-offset-3 wrap-anywhere">{{ item.gameTitle }}</RouterLink>
                </AchievementRow>
              </ul>
            </div>
            <div v-else class="mt-4 grid justify-items-start gap-4">
              <p>{{ t('profile.noRecent') }}</p>
              <Button as-child size="lg"><RouterLink to="/library/add">{{ t('nav.addGame') }}</RouterLink></Button>
            </div>
          </section>
          <Skeleton v-else-if="recentRequest.isSlow.value" class="h-80" />

          <div class="grid content-start gap-10">
            <section v-if="topMedals" aria-labelledby="medals">
              <div class="flex items-baseline justify-between gap-3">
                <h2 id="medals" class="text-2xl font-extrabold">{{ t('medals.title') }}</h2>
                <RouterLink to="/medals" class="link">{{ t('profile.allMedals') }}</RouterLink>
              </div>
              <ul v-if="topMedals.length" class="mt-3 grid grid-cols-4 gap-3 lg:grid-cols-2">
                <li v-for="medal in topMedals" :key="medal.id" class="grid justify-items-center text-center text-sm">
                  <MedalChip :medal="medal" class="mb-2 max-w-24" />
                  <strong>{{ medalName(medal.id) }}</strong>{{ tierName(medal.tier) }}
                </li>
              </ul>
              <p v-else class="mt-1 text-muted-foreground">{{ t('medals.none') }}</p>
            </section>
            <Skeleton v-else-if="medalsRequest.isSlow.value" class="h-60" />

            <section v-if="storage" aria-labelledby="storage">
              <h2 id="storage" class="text-2xl font-extrabold">{{ t('profile.storage') }}</h2>
              <p class="mt-1 text-muted-foreground">{{ t('profile.used', { used: storage.usedBytes ? formatBytes(storage.usedBytes) : '0 MB', quota: formatBytes(storage.quotaBytes) }) }}</p>
              <meter class="sr-only" min="0" :max="storage.quotaBytes" :value="storage.usedBytes" :aria-label="t('profile.storage')" />
              <div class="mt-3 h-4 overflow-hidden rounded-xs bg-tray-hole" aria-hidden="true"><div class="h-full min-w-1 bg-foreground" :style="{ width: `${Math.min(100, storage.usedBytes / storage.quotaBytes * 100)}%` }" /></div>
              <ul class="mt-3 divide-y">
                <li v-for="game in storage.games.slice(0, 5)" :key="game.gameId" class="flex items-center justify-between gap-3">
                  <RouterLink :to="`/library/${game.gameId}`" class="link">{{ game.title }}</RouterLink><span class="whitespace-nowrap">{{ formatBytes(game.bytes) }}</span>
                </li>
              </ul>
            </section>
            <Skeleton v-else-if="storageRequest.isSlow.value" class="h-40" />
          </div>
        </div>
      </template>

      <template #account>
        <Notice v-if="userRequest.error.value" variant="error">
          {{ errorMessage(userRequest.error.value) }}
          <template #action>
            <Button v-if="userRequest.error.value.response?.status === 401" as-child variant="outline"><RouterLink to="/login">{{ t('nav.signIn') }}</RouterLink></Button>
            <Button v-else variant="outline" @click="userRequest.run()">{{ t('actions.retry') }}</Button>
          </template>
        </Notice>
        <div v-if="userRequest.data.value" class="divide-y">
          <PersonalDataForm :user="userRequest.data.value" @updated="updateUser" />
          <PasswordForm :user-id="userRequest.data.value.id" />
          <EmailForm :user-id="userRequest.data.value.id" />
          <LinkedAccounts :email="userRequest.data.value.email" />
          <SteamSection />
          <DevicesSection />
          <DeactivateAccount :user-id="userRequest.data.value.id" />
        </div>
        <Skeleton v-else-if="userRequest.isSlow.value" class="h-80" />
      </template>
    </Tabs>
  </section>
</template>
