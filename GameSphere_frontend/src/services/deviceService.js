import api from './api';

const TIMEOUT = 12_000;
const PENDING_KEY = 'pendingPcCode';
const LETTERS = /^[BCDFGHJKLMNPQRSTVWXZ]{8}$/;

/** The only place a sign-in goes back to for a PC. Never taken from the address. */
const PC_PAGE = '/profile/pc';

/** "XXXX-XXXX", or null when this is not a code. Only a checked code goes into an API path. */
export const normalizeUserCode = (value) => {
  const letters = String(value ?? '').toUpperCase().replace(/[\s-]/g, '');
  return LETTERS.test(letters) ? `${letters.slice(0, 4)}-${letters.slice(4)}` : null;
};

/* The code waits here while the person signs in, and leaves once it is used, refused or not found. */
export const savePendingCode = (code) => sessionStorage.setItem(PENDING_KEY, code);
export const readPendingCode = () => normalizeUserCode(sessionStorage.getItem(PENDING_KEY));
export const clearPendingCode = () => sessionStorage.removeItem(PENDING_KEY);

export const pathAfterSignIn = () => (readPendingCode() ? PC_PAGE : '/library');

export const getPairing = async (code, signal) =>
  (await api.get(`/devices/pairings/${code}`, { signal, timeout: TIMEOUT })).data;

export const approvePairing = (code) => api.post(`/devices/pairings/${code}/approve`, null, { timeout: TIMEOUT });

export const denyPairing = (code) => api.post(`/devices/pairings/${code}/deny`, null, { timeout: TIMEOUT });

export const listDevices = async (signal) => (await api.get('/devices', { signal, timeout: TIMEOUT })).data;

export const deleteDevice = (id) => api.delete(`/devices/${id}`, { timeout: TIMEOUT });
