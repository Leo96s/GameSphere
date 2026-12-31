<script setup lang="ts">
import { computed, nextTick, ref, useId } from "vue"
import { formatDateTime, formatNumber, t, tn } from "@/i18n"
import AchievementIcon from "./AchievementIcon.vue"
import AchievementRow, { type Achievement } from "./AchievementRow.vue"
import { lookOf } from "./achievementLooks"
import { listAchievements } from "./achievements"

// A game can have thousands.
const FIRST_SHOWN = 12
const LATEST_SHOWN = 5
const HIDDEN_ICON = { state: "locked", difficulty: "easy", metric: "steam", steam: { name: null, iconUrl: null } } as unknown as Achievement

/** Without items it is loading, or it failed. With both, the items are those of the last read. */
const props = defineProps<{
  items: Achievement[] | null; reader: string | null; outsideSteam?: boolean
  error?: { code?: string } | null; readAt?: Date | null
  /** There are saves, and none of them can be read yet. */
  missingReader?: boolean; canUpload?: boolean
}>()
defineEmits<{ retry: []; upload: [] }>()

const id = useId()
const all = computed(() => props.items ?? [])
const list = computed(() => listAchievements(all.value))
/** Whole only with all of them. */
const percent = computed(() => (list.value.done.length < all.value.length
  ? Math.min(99, Math.round((100 * list.value.done.length) / all.value.length)) : 100))

const filter = ref("all")
const filters = computed(() => ["all", "inProgress", "done", "locked"].map((value) => ({
  value, count: value === "all" ? all.value.length : all.value.filter(({ state }) => state === value).length,
})))
const opened = ref<string[]>([])
const choose = (value: string) => {
  filter.value = value
  opened.value = []
}
const groups = computed(() => [
  { key: "done", items: filter.value === "all" || filter.value === "done" ? list.value.done : [] },
  { key: "todo", items: filter.value === "done" ? [] : list.value.todo.filter(({ state }) => filter.value === "all" || state === filter.value) },
].filter(({ items }) => items.length)
  .map((group) => ({ ...group, shown: opened.value.includes(group.key) ? group.items : group.items.slice(0, FIRST_SHOWN) })))
const hidden = computed(() => (filter.value === "all" || filter.value === "locked" ? list.value.hidden.length : 0))

const root = ref<HTMLElement | null>(null)
/** The button goes away, so the focus goes to the first row that it brought. */
const showRest = async (key: string) => {
  opened.value = [...opened.value, key]
  await nextTick()
  ;(root.value?.querySelector(`[data-group="${key}"]`)?.children[FIRST_SHOWN] as HTMLElement | undefined)?.focus({ preventScroll: true })
}

const isOffline = computed(() => props.error?.code === "ERR_NETWORK" || props.error?.code === "ECONNABORTED")
</script>

<template>
  <section ref="root" class="ach" :aria-label="t('achievementList.title')">
    <div v-if="!items && error" class="message" role="alert">
      <h2>{{ t('achievementList.errorTitle') }}</h2>
      <p>{{ t('achievementList.errorBody') }}</p>
      <button type="button" class="control primary" @click="$emit('retry')">{{ t('actions.retry') }}</button>
    </div>

    <div v-else-if="!items" aria-busy="true">
      <p class="sr-only" role="status">{{ t('achievementList.loading') }}</p>
      <div class="top" aria-hidden="true">
        <div><span class="sk h-6 w-4/5 max-w-80" /><span class="sk mt-3 h-3" /></div>
        <div class="latest"><span v-for="slot in 6" :key="slot" class="sk size-12" /></div>
      </div>
      <div class="filters" aria-hidden="true"><span v-for="slot in 4" :key="slot" class="sk h-11 w-32" /></div>
      <div class="body" aria-hidden="true">
        <div class="pt-4 pb-2"><span class="sk h-5 w-24" /></div>
        <div class="ach-rows">
          <div v-for="slot in 6" :key="slot" class="sk-row">
            <span class="sk size-16 shrink-0" />
            <div class="grid flex-1 gap-2"><span class="sk h-4 w-2/5" /><span class="sk h-3.5 w-3/5" /></div>
          </div>
        </div>
      </div>
    </div>

    <div v-else-if="!items.length" class="message">
      <h2>{{ missingReader ? t('game.missingTitle') : t('achievementList.emptyTitle') }}</h2>
      <p>{{ missingReader ? t('game.missingBody') : t('achievementList.emptyBody') }}</p>
      <button v-if="canUpload && !missingReader" type="button" class="control primary" @click="$emit('upload')">{{ t('game.upload') }}</button>
    </div>

    <template v-else>
      <div class="top">
        <div class="min-w-0">
          <h2 class="summary">{{ t('achievementList.summary', { done: formatNumber(list.done.length), total: formatNumber(items.length), percent }) }}</h2>
          <span class="bar" aria-hidden="true"><i :style="{ width: `${percent}%` }" /></span>
        </div>
        <div v-if="list.done.length" class="latest" role="group" :aria-label="t('achievementList.latest')">
          <span v-for="item in list.done.slice(0, LATEST_SHOWN)" :key="item.id" :title="lookOf(item).title">
            <AchievementIcon :achievement="item" small /><span class="sr-only">{{ lookOf(item).title }}</span>
          </span>
          <button
            v-if="list.done.length > LATEST_SHOWN" type="button" class="more"
            :aria-label="t('achievementList.seeAll', { count: formatNumber(list.done.length - LATEST_SHOWN) })" @click="choose('done')"
          >+{{ formatNumber(list.done.length - LATEST_SHOWN) }}</button>
        </div>
      </div>

      <div v-if="error" class="strip" role="status">
        <p>{{ t(isOffline ? 'achievementList.offline' : 'achievementList.stale', { date: formatDateTime(readAt ?? new Date()) }) }}</p>
        <button type="button" class="control" @click="$emit('retry')">{{ t('actions.retry') }}</button>
      </div>

      <div class="filters">
        <div role="group" :aria-label="t('game.filter')" class="contents">
          <button
            v-for="option in filters" :key="option.value" type="button" class="control" :aria-pressed="filter === option.value"
            @click="choose(option.value)"
          >{{ t(`game.filters.${option.value}`) }} {{ formatNumber(option.count) }}</button>
        </div>
        <p v-if="reader" class="source">{{ t('game.source', { source: t(`readers.${reader}`) }) }}</p>
      </div>

      <div class="body">
        <p v-if="outsideSteam && items.some((item) => item.steam)" class="note">{{ t('game.outsideSteam') }}</p>
        <p v-if="!groups.length && !hidden" class="note">{{ t('game.noneInState') }}</p>
        <template v-for="group in groups" :key="group.key">
          <h3 :id="`${id}-${group.key}`">{{ t(`achievementList.${group.key}`) }} <span>{{ formatNumber(group.items.length) }}</span></h3>
          <!-- Rows off the screen are not drawn, so that thousands of them stay fast. -->
          <ul class="ach-rows" :data-group="group.key" :aria-labelledby="`${id}-${group.key}`">
            <AchievementRow
              v-for="(item, index) in group.shown" :key="item.id" :achievement="item"
              class="[contain-intrinsic-size:auto_6rem] [content-visibility:auto]"
              :tabindex="index === FIRST_SHOWN ? -1 : undefined"
            />
          </ul>
          <button v-if="group.shown.length < group.items.length" type="button" class="control show" @click="showRest(group.key)">
            {{ t('achievementList.showAll', { count: formatNumber(group.items.length) }) }}
          </button>
        </template>
        <div v-if="hidden" class="rest">
          <AchievementIcon :achievement="HIDDEN_ICON" />
          <div class="min-w-0">
            <p class="font-bold">{{ tn('achievementList.hidden', hidden) }}</p>
            <p class="rest-text">{{ t('achievementList.hiddenText') }}</p>
          </div>
        </div>
      </div>
    </template>
  </section>
</template>

<style scoped>
.top { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 16px 32px; align-items: end; padding: 20px; background: var(--ach-panel-top); }
.summary { font-size: 19px; font-weight: 700; font-stretch: 100%; line-height: 1.2; }
.bar { display: block; height: var(--ach-bar-lg); margin-top: 12px; overflow: hidden; border-radius: 2px; background: var(--ach-bar-track); }
.bar i { display: block; height: 100%; background: var(--ach-bar); }
.latest { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; }
.more { min-width: var(--ach-icon-sm); height: var(--ach-icon-sm); padding: 0 8px; border: 1px solid var(--ach-control); border-radius: var(--radius-sm); background: var(--ach-row); font-weight: 700; cursor: pointer; }
.filters { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; padding: 16px 20px 0; }
.source { margin-left: auto; font-size: 14px; color: var(--ach-text-soft); }
.control { min-height: 44px; padding: 0 16px; border: 1px solid var(--ach-control); border-radius: var(--radius-sm); font-size: 14px; font-weight: 600; cursor: pointer; }
.control:hover, .more:hover { border-color: var(--ach-text); }
.control[aria-pressed="true"], .primary { border-color: var(--ach-bar); background: var(--ach-bar); color: var(--ach-on-bar); }
.body { padding: 8px 20px 20px; }
h3 { display: flex; gap: 8px; align-items: baseline; padding: 16px 0 8px; font-size: 16px; font-weight: 700; font-stretch: 100%; }
h3 span { font-weight: 400; color: var(--ach-text-soft); }
.note { padding-top: 12px; font-size: 14px; color: var(--ach-text-soft); }
.show { margin-top: 12px; }
.rest { display: flex; gap: 16px; align-items: center; margin-top: 4px; padding: 12px 16px; border-radius: var(--radius-sm); background: var(--ach-row-todo); }
.rest-text { font-size: 14px; color: var(--ach-text-soft); }
.strip { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; justify-content: space-between; margin: 16px 20px 0; padding: 8px 8px 8px 16px; border: 1px solid var(--ach-offline); border-radius: var(--radius-sm); font-size: 14px; }
.strip p { flex: 1 1 260px; }
.message { display: grid; gap: 12px; justify-items: start; max-width: 62ch; padding: 32px 20px; }
.message h2 { font-size: 24px; font-weight: 800; }
.message p { color: var(--ach-text-soft); }
.sk { display: block; border-radius: var(--radius-sm); background: var(--ach-skeleton); animation: pulse 1.4s ease-in-out infinite; }
.sk-row { display: flex; gap: 16px; align-items: center; padding: 12px 16px; border-radius: var(--radius-sm); background: var(--ach-row); }
@keyframes pulse { 50% { opacity: 0.55; } }
@container ach (max-width: 600px) {
  .top { grid-template-columns: minmax(0, 1fr); padding: 16px; }
  .filters { padding: 12px 12px 0; }
  .filters button { flex: 1 1 calc(50% - 8px); padding: 0 8px; }
  .source { margin-left: 0; }
  .body { padding: 8px 12px 16px; }
  .strip { margin-inline: 12px; }
  .show { width: 100%; }
}
</style>
