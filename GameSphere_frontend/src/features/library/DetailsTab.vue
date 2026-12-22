<script setup lang="ts">
import { ref, watch } from "vue"
import { useRouter } from "vue-router"
import { Trash2Icon } from "lucide-vue-next"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Dialog } from "@/components/ui/dialog"
import { Notice } from "@/components/ui/notice"
import { formatDate, t } from "@/i18n"
import { deleteGame, errorMessage, setColor } from "@/services/libraryService"
import ColorSwatches from "./ColorSwatches.vue"
import GameLength, { type Length } from "./GameLength.vue"
import GameReview from "./GameReview.vue"

type Game = {
  id: number; title: string; description: string; genres: string[]; releaseDate: string | null; cardColor: string
  review: { score: number; text: string } | null; length?: Length | null
}
// The handlers are props because this tab can be gone when the answer arrives, and events of a gone component are lost.
const props = defineProps<{ game: Game; updateColor: (game: unknown) => void; updateReview: (game: unknown) => void }>()

const router = useRouter()

const color = ref(props.game.cardColor)
let storedColor = props.game.cardColor
let isSavingColor = false
watch(() => props.game.cardColor, (value) => {
  storedColor = value
  if (!isSavingColor) color.value = value
})

/** One change at a time, so that the last choice is the one that stays. */
const saveColor = async () => {
  if (isSavingColor) return
  isSavingColor = true
  while (color.value !== storedColor) {
    const chosen = color.value
    try {
      const answer = await setColor(props.game.id, chosen)
      storedColor = chosen
      props.updateColor(answer)
    } catch (error) {
      color.value = storedColor
      toast.error(errorMessage(error))
    }
  }
  isSavingColor = false
}

const isAsking = ref(false)
const isRemoving = ref(false)
const removeFailure = ref("")

const remove = async () => {
  isRemoving.value = true
  removeFailure.value = ""
  try {
    await deleteGame(props.game.id)
    toast.success(t("game.removed", { game: props.game.title }))
    await router.push("/library")
  } catch (error) {
    removeFailure.value = errorMessage(error)
  } finally {
    isRemoving.value = false
  }
}
</script>

<template>
  <div class="grid max-w-2xl gap-10">
    <GameLength v-if="game.length" :length="game.length" />
    <dl class="grid gap-4">
      <div><dt class="text-sm text-muted-foreground">{{ t('add.name') }}</dt><dd class="font-semibold wrap-anywhere">{{ game.title }}</dd></div>
      <div><dt class="text-sm text-muted-foreground">{{ t('add.date') }}</dt><dd>{{ game.releaseDate ? formatDate(game.releaseDate) : t('game.noDate') }}</dd></div>
      <div><dt class="text-sm text-muted-foreground">{{ t('add.genres') }}</dt><dd>{{ game.genres.length ? game.genres.map((genre) => t(`genres.${genre}`)).join(', ') : t('game.noGenres') }}</dd></div>
      <div><dt class="text-sm text-muted-foreground">{{ t('add.about') }}</dt><dd class="whitespace-pre-line wrap-anywhere">{{ game.description || t('game.noDescription') }}</dd></div>
    </dl>
    <ColorSwatches v-model="color" @update:model-value="saveColor" />
    <GameReview :game-id="game.id" :review="game.review" :update="updateReview" />

    <section class="grid justify-items-start gap-3 border-t pt-6">
      <h2 class="text-xl font-extrabold">{{ t('game.removeTitle') }}</h2>
      <p>{{ t('game.removeBody') }}</p>
      <Button variant="outline" size="lg" class="text-destructive" @click="isAsking = true"><Trash2Icon aria-hidden="true" />{{ t('game.remove') }}</Button>
    </section>

    <Dialog v-model:open="isAsking" :title="t('game.removeAsk', { game: game.title })">
      <p>{{ t('game.removeAskBody') }}</p>
      <Notice v-if="removeFailure" variant="error">{{ removeFailure }}</Notice>
      <template #footer>
        <Button variant="outline" size="lg" @click="isAsking = false">{{ t('actions.cancel') }}</Button>
        <Button variant="destructive" size="lg" :disabled="isRemoving" @click="remove">{{ t('game.remove') }}</Button>
      </template>
    </Dialog>
  </div>
</template>
