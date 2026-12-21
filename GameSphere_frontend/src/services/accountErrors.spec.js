import { beforeEach, describe, expect, it } from 'vitest';
import { setLocale } from '@/i18n';
import { accountError } from './accountErrors';

describe('accountError', () => {
  beforeEach(() => setLocale('en'));

  it('explica o que falhou conforme a ação', () => {
    expect(accountError('signIn', { response: { status: 401, data: 'Something went wrong' } })).toBe('The email or the password is not right.');
    expect(accountError('changePassword', { response: { status: 401 } })).toBe('The current password is not right.');
  });

  it('usa o texto geral nos outros casos e nunca mostra a resposta do servidor', () => {
    expect(accountError('signIn', { response: { status: 500, data: 'stack trace' } })).toBe('Something failed on our side. Try again.');
    expect(accountError('signIn', { code: 'ERR_NETWORK' })).toMatch(/no connection/);
  });
});
