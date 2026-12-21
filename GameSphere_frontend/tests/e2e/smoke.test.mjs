import assert from 'node:assert/strict';
import { test } from 'node:test';
import { chromium } from 'playwright';

const baseUrl = process.env.E2E_BASE_URL ?? 'http://localhost:8080';

async function expectJson(response, expectedStatus) {
  const body = await response.text();
  assert.equal(response.status(), expectedStatus, body);
  return body ? JSON.parse(body) : null;
}

test('Docker stack serves the frontend and protects the API', async () => {
  const browser = await chromium.launch({ headless: true });
  const context = await browser.newContext();

  try {
    const page = await context.newPage();
    const frontendResponse = await page.goto(`${baseUrl}/`, { waitUntil: 'domcontentloaded' });
    assert.equal(frontendResponse?.status(), 200);
    assert.equal(await page.locator('html').count(), 1);

    const protectedResponse = await context.request.get(`${baseUrl}/api/User/by-id/1`);
    assert.equal(protectedResponse.status(), 401);

    const foreignOriginResponse = await context.request.post(`${baseUrl}/api/User/login`, {
      headers: { Origin: 'https://attacker.example' },
      data: { email: 'unknown@example.test', password: 'irrelevant-password' },
    });
    assert.equal(foreignOriginResponse.status(), 403);

    const headers = frontendResponse.headers();
    assert.equal(headers['x-content-type-options'], 'nosniff');
    assert.equal(headers['x-frame-options'], 'DENY');
    assert.match(headers['content-security-policy'], /frame-ancestors 'self'/);
  } finally {
    await context.close();
    await browser.close();
  }
});

test('registered user can log in and open the profile', async () => {
  const browser = await chromium.launch({ headless: true });
  const context = await browser.newContext();
  const userEmail = `e2e-${Date.now()}-${Math.random().toString(16).slice(2)}@example.test`;
  const password = 'E2e-password-123';

  try {
    const registration = await context.request.post(`${baseUrl}/api/User`, {
      data: { firstName: 'E2E', lastName: 'Player', email: userEmail, password, gender: 2 },
    });
    await expectJson(registration, 201);

    const page = await context.newPage();
    await page.goto(`${baseUrl}/login`, { waitUntil: 'domcontentloaded' });
    await page.getByPlaceholder('Enter your email').fill(userEmail);
    await page.getByPlaceholder('Enter your password').fill(password);
    await page.getByRole('button', { name: 'Log In', exact: true }).click();
    await page.waitForURL('**/profile');
    await page.getByLabel('First name').waitFor();
    assert.equal(await page.getByLabel('First name').inputValue(), 'E2E');
  } finally {
    await context.close();
    await browser.close();
  }
});
