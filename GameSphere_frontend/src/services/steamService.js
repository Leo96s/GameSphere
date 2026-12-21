import api from './api';

// The API gives up on Steam after 8 seconds, so its own answer arrives first.
const TIMEOUT = 12_000;

export const getSteam = async (signal) => (await api.get('/steam', { signal, timeout: TIMEOUT })).data;

/** The Steam page where the user signs in and proves that the account is theirs. */
export const getSteamLoginUrl = async () => (await api.post('/steam/link', null, { timeout: TIMEOUT })).data.url;

/** @param {Record<string, string>} answer What Steam added to the address when it sent the user back. */
export const confirmSteam = (answer) => api.post('/steam/link/confirm', answer, { timeout: TIMEOUT });

/** Reads the hours again and answers with the number of updated games. */
export const syncSteam = async () => (await api.post('/steam/sync', null, { timeout: TIMEOUT })).data.updated;

export const unlinkSteam = () => api.delete('/steam', { timeout: TIMEOUT });

export const listSteamGames = async (signal) => (await api.get('/steam/games', { signal, timeout: TIMEOUT })).data;

export const chooseSteamGame = async (appId, gameId) =>
  (await api.put(`/steam/games/${appId}/library/${gameId}`, null, { timeout: TIMEOUT })).data;
