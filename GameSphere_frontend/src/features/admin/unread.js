import { ref } from 'vue';
import { markUnreadSeen } from '@/services/libraryService';

/** "Seen" on a row of the list: a failure is told and can be tried again, and an emptied page goes back one. */
export function useSeen(list, page) {
  const failed = ref(false);
  const seen = async (row) => {
    failed.value = false;
    try {
      await markUnreadSeen(row.id, row.reason);
    } catch {
      failed.value = true;
      return;
    }
    await list.run();
    if (page.value > 1 && list.data.value && !list.data.value.items.length) {
      page.value -= 1;
      await list.run();
    }
  };
  return { failed, seen };
}
