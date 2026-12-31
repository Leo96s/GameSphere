import { hasText, t } from '@/i18n';
import api from './api';

const LIBRARY_TIMEOUT = 12_000;
// The API gives up on the catalogue after 8 seconds, so its own answer arrives first.
const CATALOG_TIMEOUT = 10_000;
const UPLOAD_TIMEOUT = 60_000;
// A game from the catalogue also waits for its details and its length.
const SAVE_GAME_TIMEOUT = 16_000;
const PAGE_SIZE = 48;

export const MAX_SAVE_BYTES = 50 * 1024 * 1024;
export const MAX_COVER_BYTES = 5 * 1024 * 1024;

export const listGames = async (filters, signal) => {
  const params = Object.fromEntries(Object.entries({ ...filters, search: filters.search?.trim(), pageSize: PAGE_SIZE })
    .filter(([, value]) => value && value !== 'all'));
  return (await api.get('/library', { params, signal, timeout: LIBRARY_TIMEOUT })).data;
};

export const getPlayerProgress = async (signal) =>
  (await api.get('/library/progress', { signal, timeout: LIBRARY_TIMEOUT })).data;

/** The last achievements, in any game. */
export const getRecentAchievements = async (signal) =>
  (await api.get('/library/achievements/recent', { signal, timeout: LIBRARY_TIMEOUT })).data;

/** The achievements for the whole library, which give XP. */
export const getGeneralAchievements = async (signal) =>
  (await api.get('/library/achievements/general', { signal, timeout: LIBRARY_TIMEOUT })).data;

export const getMedals = async (signal) =>
  (await api.get('/library/medals', { signal, timeout: LIBRARY_TIMEOUT })).data;

export const getStorage = async (signal) =>
  (await api.get('/library/storage', { signal, timeout: LIBRARY_TIMEOUT })).data;

export const getGame = async (gameId, signal) =>
  (await api.get(`/library/${gameId}`, { signal, timeout: LIBRARY_TIMEOUT })).data;

export const getAchievements = async (gameId, signal) =>
  (await api.get(`/library/${gameId}/achievements`, { signal, timeout: LIBRARY_TIMEOUT })).data;

export const listSaves = async (gameId, signal) =>
  (await api.get(`/library/${gameId}/saves`, { signal, timeout: LIBRARY_TIMEOUT })).data;

export const createGame = async (game) => (await api.post('/library', game, { timeout: SAVE_GAME_TIMEOUT })).data;

const change = async (url, body) => (await api.put(url, body, { timeout: LIBRARY_TIMEOUT })).data;

export const setStatus = (gameId, status) => change(`/library/${gameId}/status`, { status });

export const setColor = (gameId, color) => change(`/library/${gameId}/color`, { color });

export const saveReview = (gameId, review) => change(`/library/${gameId}/review`, review);

export const deleteReview = async (gameId) =>
  (await api.delete(`/library/${gameId}/review`, { timeout: LIBRARY_TIMEOUT })).data;

/** An own image has an address relative to the API, which in development is on another port. */
export const coverSrc = (game) => (game.hasOwnCover ? `${api.defaults.baseURL}${game.coverUrl}` : game.coverUrl);

export const saveCareer = (gameId, totals) => change(`/library/${gameId}/career`, totals);
export const deleteGame = (gameId) => api.delete(`/library/${gameId}`, { timeout: LIBRARY_TIMEOUT });

export const deleteSave = (gameId, saveId) =>
  api.delete(`/library/${gameId}/saves/${saveId}`, { timeout: LIBRARY_TIMEOUT });

/** The content of a save, as a Blob. */
export const downloadSave = async (gameId, saveId) =>
  (await api.get(`/library/${gameId}/saves/${saveId}/content`, { responseType: 'blob', timeout: UPLOAD_TIMEOUT })).data;

export const setHours = async (gameId, minutes) =>
  (await api.put(`/library/${gameId}/hours`, { minutes }, { timeout: LIBRARY_TIMEOUT })).data;

/** Chooses which of the known hours count. */
export const chooseHours = async (gameId, source) =>
  (await api.put(`/library/${gameId}/hours/source`, { source }, { timeout: LIBRARY_TIMEOUT })).data;

export const searchCatalog = async (title, signal) =>
  (await api.get('/catalog/games', { params: { title }, signal, timeout: CATALOG_TIMEOUT })).data;

const sendFile = async (url, file, { signal, onProgress, method = 'post', fields = {} } = {}) => {
  const body = new FormData();
  body.append('file', file);
  Object.entries(fields).forEach(([name, value]) => body.append(name, value));
  const response = await api[method](url, body, {
    signal,
    timeout: UPLOAD_TIMEOUT,
    onUploadProgress: (event) => event.total && onProgress?.(event.loaded / event.total),
  });
  return response.data;
};

/** Reads a save without storing it, to find out which game it is from. */
export const identifySave = (file, options) => sendFile('/library/identify-save', file, options);

/** With the date of the file, which proves what came after what. */
export const uploadSave = (gameId, file, options) => sendFile(`/library/${gameId}/saves`, file,
  { ...options, fields: file.lastModified ? { modifiedAt: new Date(file.lastModified).toISOString() } : {} });

export const getUnreadSaves = async (page, signal) =>
  (await api.get('/admin/unread-saves', { params: { page }, signal, timeout: LIBRARY_TIMEOUT })).data;

export const markUnreadSeen = (id, reason) =>
  api.post('/admin/unread-saves/seen', { id, reason }, { timeout: LIBRARY_TIMEOUT });

export const importHours = (gameId, file) => sendFile(`/library/${gameId}/hours/import`, file);

export const uploadCover = (gameId, file) => sendFile(`/library/${gameId}/cover`, file, { method: 'put' });

export const errorCode = (error) => error?.response?.data?.code ?? null;

/** Text for the user. Unknown errors never show technical details. */
export const errorMessage = (error) => {
  const code = errorCode(error);
  if (code && hasText(`errors.${code}`)) return t(`errors.${code}`);
  switch (error?.response?.status) {
    case 400: return t('errors.invalid');
    case 401: return t('errors.session');
    case 413: return t('errors.save_too_large');
    case 429: return t('errors.tooMany');
    default:
  }
  if (error?.code === 'ECONNABORTED') return t('errors.timeout');
  return error?.code === 'ERR_NETWORK' ? t('errors.network') : t('errors.generic');
};
