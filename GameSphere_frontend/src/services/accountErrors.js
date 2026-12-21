import { hasText, t } from '@/i18n';
import { errorMessage } from './libraryService';

/**
 * Text for a failed account request. These answers have no code, so the text depends on what the
 * user was doing and on the status, from the keys "account.errors.<action>_<status>".
 */
export const accountError = (action, error) => {
  const key = `account.errors.${action}_${error?.response?.status}`;
  return hasText(key) ? t(key) : errorMessage(error);
};
