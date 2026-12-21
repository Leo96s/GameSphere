<script setup lang="ts">
import { nextTick, ref } from "vue"
import { useRouter } from "vue-router"
import { Trash2Icon } from "lucide-vue-next"
import { toast } from "vue-sonner"
import { Button } from "@/components/ui/button"
import { Dialog } from "@/components/ui/dialog"
import { Notice } from "@/components/ui/notice"
import { t } from "@/i18n"
import { deleteGame, errorCode, errorMessage, updateGame } from "@/services/libraryService"
import GameLength, { type Length } from "./GameLength.vue"
import GameFields, { type GameDetails } from "./GameFields.vue"

const props = defineProps<{ game: GameDetails & { id: number; catalogId: number | null; length?: Length | null } }>()
const emit = defineEmits<{ updated: [game: unknown] }>()

const router = useRouter()
const { title, description, genres, cardColor, status, releaseDate } = props.game
const form = ref<GameDetails>({ title, description, genres: [...genres], cardColor, status, releaseDate: releaseDate ?? "" })
const fields = ref<InstanceType<typeof GameFields> | null>(null)
const root = ref<HTMLElement | null>(null)
const isSaving = ref(false)
const failure = ref("")

const focusError = async () => {
  await nextTick()
  root.value?.querySelector<HTMLElement>("[aria-invalid='true']")?.focus()
}

const submit = async () => {
  if (isSaving.value) return
  if (!fields.value?.validate()) return focusError()
  isSaving.value = true
  failure.value = ""
  try {
    emit("updated", await updateGame(props.game.id, { ...form.value, releaseDate: form.value.releaseDate || null, catalogId: props.game.catalogId }))
    toast.success(t("game.detailsSaved"))
  } catch (error) {
    if (errorCode(error) === "title_taken") {
      fields.value?.setTitleError(errorMessage(error))
      await focusError()
    } else {
      failure.value = errorMessage(error)
    }
  } finally {
    isSaving.value = false
  }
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
  <div ref="root" class="grid max-w-2xl gap-10">
    <GameLength v-if="game.length" :length="game.length" />
    <form class="grid gap-5" novalidate @submit.prevent="submit">
      <fieldset class="grid min-w-0 gap-5" :disabled="isSaving"><GameFields ref="fields" v-model="form" /></fieldset>
      <Notice v-if="failure" variant="error">{{ failure }}</Notice>
      <Button type="submit" size="lg" class="justify-self-start" :disabled="isSaving">{{ t('game.saveDetails') }}</Button>
    </form>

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
