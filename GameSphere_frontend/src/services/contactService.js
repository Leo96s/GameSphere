import api from './api';
import { listGames } from './libraryService';

// The API gives up on the email after 50 seconds, so its own answer arrives first.
const SEND_TIMEOUT = 60_000;

/** @param {{ subject: string, gameId?: number, saveId?: number, message: string, includeSave: boolean }} message */
export const sendMessage = (message) => api.post('/contact', message, { timeout: SEND_TIMEOUT });

/** Every game of the library, by title, to choose from. The library answers one page at a time. */
export const listAllGames = async (signal) => {
  const games = [];
  for (let page = 1; ; page += 1) {
    const { items, total } = await listGames({ sort: 'title', page }, signal);
    games.push(...items);
    if (!items.length || games.length >= total) return games;
  }
};
