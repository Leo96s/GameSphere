<script setup lang="ts">
import { onMounted, ref } from "vue"
import { RouterLink, useRoute, useRouter } from "vue-router"
import { Button } from "@/components/ui/button"
import { Notice } from "@/components/ui/notice"
import { t, tn } from "@/i18n"
import { errorMessage } from "@/services/libraryService"
import { confirmSteam, syncSteam } from "@/services/steamService"

/** Steam sends the user back here, with its answer in the address. */
const route = useRoute()
const router = useRouter()
const isLinked = ref(false)
const isDone = ref(false)
const updated = ref<number | null>(null)
const failure = ref("")

onMounted(async () => {
  const answer = { ...route.query }
  try {
    // The answer works only once, so it must not stay in the address or in the history.
    await router.replace({ path: route.path })
    if (answer["openid.mode"] === "cancel") {
      failure.value = t("steam.cancelled")
      return
    }
    await confirmSteam(answer)
    isLinked.value = true
    updated.value = await syncSteam()
  } catch (error) {
    failure.value = errorMessage(error)
  } finally {
    isDone.value = true
  }
})
</script>

<template>
  <section class="mx-auto grid w-full max-w-2xl justify-items-start gap-6 px-4 py-12 sm:px-8">
    <div role="status"><h1 class="text-4xl font-black">{{ t(isLinked ? 'steam.linked' : isDone ? 'steam.notLinked' : 'steam.linking') }}</h1></div>
    <p v-if="updated !== null">{{ tn('steam.updated', updated) }} {{ t('steam.otherTitles') }}</p>
    <Notice v-if="failure" variant="error" class="w-full">{{ failure }}</Notice>
    <div v-if="isDone" class="flex flex-wrap gap-3">
      <Button v-if="isLinked" as-child size="lg"><RouterLink to="/library/import">{{ t('import.link') }}</RouterLink></Button>
      <Button v-if="isLinked" as-child size="lg" variant="outline"><RouterLink to="/library">{{ t('steam.toLibrary') }}</RouterLink></Button>
      <Button as-child size="lg" variant="outline"><RouterLink to="/profile?tab=account">{{ t('steam.toAccount') }}</RouterLink></Button>
    </div>
  </section>
</template>
