import { describe, expect, it } from 'vitest';
import User from './User';

describe('User', () => {
  it.each([['male', 0], ['female', 1], ['other', 2]])('guarda o género %s escolhido no registo', (gender, value) => {
    expect(new User({ firstName: 'Ana', lastName: 'Silva', email: 'ana@example.com', password: 'x', gender }).gender).toBe(value);
  });
});
