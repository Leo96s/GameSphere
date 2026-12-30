<script setup lang="ts">
import { onMounted, ref } from "vue"
import { Button } from "@/components/ui/button"
import { useRequest } from "@/composables/useRequest"
import { formatDate, formatNumber, t } from "@/i18n"
import { getUnreadSaves } from "@/services/libraryService"
import { useSeen } from "./unread"

const page = ref(1)
const list = useRequest((signal: AbortSignal) => getUnreadSaves(page.value, signal))
const show = (number: number) => {
  page.value = number
  list.run()
}
const { failed, seen } = useSeen(list, page)
const name = (row: { catalogGameId: number | null; name: string | null }) =>
  row.catalogGameId === null ? t('unread.noCatalog') : row.name ?? t('unread.unnamed')
onMounted(() => list.run())
</script>

<template>
  <div class="mx-auto w-full max-w-[1200px] px-4 py-8 sm:px-8 sm:py-12">
    <h1 class="text-4xl font-black sm:text-5xl">{{ t('unread.title') }}</h1>
    <p class="mt-2 text-muted-foreground">{{ t('unread.intro') }}</p>

    <p v-if="failed" role="alert" class="mt-6 font-semibold text-destructive">{{ t('unread.seenFailed') }}</p>
    <p v-if="list.error.value" role="alert" class="mt-6 font-semibold text-destructive">{{ t('unread.failed') }}</p>
    <p v-else-if="list.data.value && !list.data.value.items.length" role="status" class="mt-6">{{ t('unread.empty') }}</p>
    <div v-else-if="list.data.value" class="mt-6 overflow-x-auto">
      <table class="w-full text-left">
        <thead>
          <tr class="border-b">
            <th v-for="column in ['game', 'reason', 'saves', 'size', 'date']" :key="column" scope="col" class="py-2 pr-4">{{ t(`unread.${column}`) }}</th>
            <td />
          </tr>
        </thead>
        <tbody>
          <tr v-for="row in list.data.value.items" :key="row.id" class="border-b">
            <th scope="row" class="py-2 pr-4">{{ name(row) }}</th>
            <td class="pr-4">{{ t(`unread.reasons.${row.reason}`) }}</td>
            <td class="pr-4">{{ formatNumber(row.saves) }}</td>
            <td class="pr-4">{{ formatNumber(Math.ceil(row.averageBytes / 1024)) }} KB</td>
            <td class="pr-4">{{ formatDate(row.lastAt) }}</td>
            <td><Button variant="ghost" class="min-h-11" @click="seen(row)">{{ t('unread.seen') }}</Button></td>
          </tr>
        </tbody>
      </table>
    </div>

    <div v-if="list.data.value && list.data.value.total > list.data.value.pageSize" class="mt-4 flex gap-2">
      <Button variant="outline" :disabled="page === 1" @click="show(page - 1)">{{ t('unread.previous') }}</Button>
      <Button variant="outline" :disabled="page * list.data.value.pageSize >= list.data.value.total" @click="show(page + 1)">{{ t('unread.next') }}</Button>
    </div>
  </div>
</template>
