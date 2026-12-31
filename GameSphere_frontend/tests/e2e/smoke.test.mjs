import { readFile } from 'node:fs/promises';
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

    // Steam puts the identifier of the account in this address, so it must not reach other requests.
    const steamResponse = await context.request.get(`${baseUrl}/profile/steam?state=x`);
    assert.equal(steamResponse.headers()['referrer-policy'], 'no-referrer');
    assert.equal(headers['referrer-policy'], 'strict-origin-when-cross-origin');
  } finally {
    await context.close();
    await browser.close();
  }
});

async function signIn(page, email, password) {
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await page.waitForURL('**/library');
}

test('visitor creates an account, signs in and changes the profile', async () => {
  const browser = await chromium.launch({ headless: true });
  const context = await browser.newContext({ locale: 'en-GB' });
  const email = `e2e-${Date.now()}-${Math.random().toString(16).slice(2)}@example.test`;
  const password = 'E2e-password-123';

  try {
    const page = await context.newPage();
    await page.goto(`${baseUrl}/`, { waitUntil: 'domcontentloaded' });
    await page.getByRole('link', { name: 'Privacy policy' }).click();
    await page.getByRole('heading', { name: 'What we keep and why' }).waitFor();
    await page.goto(`${baseUrl}/`, { waitUntil: 'domcontentloaded' });
    await page.getByRole('main').getByRole('link', { name: 'Create account' }).click();
    await page.getByLabel('First name').fill('E2E');
    await page.getByLabel('Last name').fill('Player');
    await page.getByLabel('Email').fill(email);
    await page.getByLabel('Password').fill(password);
    await page.getByLabel('I have read and accept the privacy policy').check();
    await page.getByRole('button', { name: 'Create account' }).click();
    await page.waitForURL('**/login');
    await signIn(page, email, password);

    await page.getByRole('button', { name: 'Account menu' }).click();
    await page.getByRole('menuitem', { name: 'Profile' }).click();
    await page.getByRole('heading', { name: 'E2E Player' }).waitFor();
    await page.getByRole('tab', { name: 'Account' }).click();
    await page.getByLabel('Last name').fill('Changed');
    await page.getByRole('button', { name: 'Save details' }).click();
    await page.getByRole('heading', { name: 'E2E Changed' }).waitFor();
  } finally {
    await context.close();
    await browser.close();
  }
});

test('save larger than the default proxy limit is stored and downloaded intact', async () => {
  const browser = await chromium.launch({ headless: true });
  const context = await browser.newContext();
  const email = `e2e-save-${Date.now()}-${Math.random().toString(16).slice(2)}@example.test`;
  const password = 'E2e-password-123';

  try {
    await expectJson(await context.request.post(`${baseUrl}/api/User`, {
      data: { firstName: 'E2E', lastName: 'Saver', email, password },
    }), 201);
    await expectJson(await context.request.post(`${baseUrl}/api/User/login`, { data: { email, password } }), 200);
    const game = await expectJson(await context.request.post(`${baseUrl}/api/library`, { data: { title: 'E2E game' } }), 201);
    const savesUrl = `${baseUrl}/api/library/${game.id}/saves`;
    const upload = (size) => context.request.post(savesUrl, {
      multipart: { file: { name: 'game.sav', mimeType: 'application/octet-stream', buffer: Buffer.alloc(size, 7) } },
    });

    const stats = JSON.stringify({ stats: { 'minecraft:custom': { 'minecraft:jump': 7 } }, DataVersion: 3955, padding: 'x'.repeat(2 * 1024 * 1024) });
    const identity = await expectJson(await context.request.post(`${baseUrl}/api/library/identify-save`, {
      multipart: { file: { name: 'stats.json', mimeType: 'application/json', buffer: Buffer.from(stats) } },
    }), 200);
    assert.equal(identity.gameTitle, 'Minecraft');
    assert.equal(identity.metrics.jumps, 7);

    const save = await expectJson(await upload(5 * 1024 * 1024), 201);
    const download = await context.request.get(`${savesUrl}/${save.id}/content`);
    assert.equal(download.status(), 200);
    assert.match(download.headers()['content-disposition'], /^attachment/);
    assert.ok((await download.body()).equals(Buffer.alloc(5 * 1024 * 1024, 7)));

    assert.equal((await upload(52 * 1024 * 1024)).status(), 413);
  } finally {
    await context.close();
    await browser.close();
  }
});

test('user adds a game, updates its save and removes it', async () => {
  const browser = await chromium.launch({ headless: true });
  const context = await browser.newContext({ locale: 'en-GB' });
  const email = `e2e-library-${Date.now()}-${Math.random().toString(16).slice(2)}@example.test`;
  const password = 'E2e-password-123';

  try {
    await expectJson(await context.request.post(`${baseUrl}/api/User`, {
      data: { firstName: 'E2E', lastName: 'Collector', email, password },
    }), 201);
    const page = await context.newPage();
    await page.goto(`${baseUrl}/login`, { waitUntil: 'domcontentloaded' });
    await signIn(page, email, password);

    await page.getByRole('link', { name: 'Add your first game' }).click();
    const stats = JSON.stringify({ stats: { 'minecraft:custom': { 'minecraft:jump': 5000 } }, DataVersion: 3955 });
    await page.getByLabel('Choose file').setInputFiles({ name: 'stats.json', mimeType: 'application/json', buffer: Buffer.from(stats) });
    await page.getByText('This save is from Minecraft').waitFor();
    await page.getByLabel('Hours', { exact: true }).fill('12');
    await page.getByRole('button', { name: 'Save to library' }).click();

    await page.waitForURL('**/library');
    await page.getByText('12 h').waitFor();
    await page.getByText(/^[1-9]\d*\/\d+$/).waitFor();

    await page.getByRole('link', { name: 'Minecraft', exact: true }).click();
    await page.getByRole('heading', { name: /achievements earned/ }).waitFor();

    const newer = JSON.stringify({ stats: { 'minecraft:custom': { 'minecraft:jump': 90000 } }, DataVersion: 3955 });
    await page.getByLabel('Upload save').setInputFiles({ name: 'newer.json', mimeType: 'application/json', buffer: Buffer.from(newer) });
    await page.getByRole('heading', { name: /new achievement/ }).waitFor();
    await page.getByRole('button', { name: 'Close', exact: true }).click();

    await page.getByRole('tab', { name: 'Saves' }).click();
    const [download] = await Promise.all([
      page.waitForEvent('download'),
      page.getByRole('button', { name: 'Download version 2' }).click(),
    ]);
    assert.equal(download.suggestedFilename(), 'newer.json');
    assert.equal(await readFile(await download.path(), 'utf8'), newer);
    await page.getByRole('button', { name: 'Delete version 1' }).click();
    await page.getByRole('button', { name: 'Delete version', exact: true }).click();
    await page.getByText('v1', { exact: true }).waitFor({ state: 'detached' });

    await expectJson(await context.request.post(`${baseUrl}/api/library`, { data: { title: 'Celeste' } }), 201);
    await page.reload();
    await page.getByRole('navigation', { name: 'Switch game' }).getByRole('link', { name: 'Celeste' }).click();
    await page.getByRole('heading', { name: 'Celeste', level: 1 }).waitFor();
    await page.getByRole('tab', { name: 'Details' }).click();
    await page.getByRole('tabpanel').getByText('Celeste', { exact: true }).waitFor();
    await page.getByRole('button', { name: 'Remove game' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Remove game' }).click();
    await page.waitForURL('**/library');
    await page.getByRole('link', { name: 'Minecraft', exact: true }).click();

    await page.getByRole('combobox', { name: 'Status' }).click();
    await page.getByRole('option', { name: 'Finished' }).click();
    await page.getByRole('combobox', { name: 'Status', disabled: false }).getByText('Finished').waitFor();
    const image = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
    await page.getByLabel('Add image to Minecraft').setInputFiles({ name: 'cover.png', mimeType: 'image/png', buffer: image });
    await page.getByLabel('Change image of Minecraft').waitFor({ state: 'attached' });

    await page.getByRole('tab', { name: 'Details' }).click();
    await page.getByRole('group', { name: 'Score (0 to 10)' }).getByText('8', { exact: true }).click();
    await page.getByRole('button', { name: 'Save review' }).click();
    await page.getByRole('button', { name: 'Delete review' }).waitFor();
    await page.reload();
    await page.getByRole('combobox', { name: 'Status' }).getByText('Finished').waitFor();

    await page.getByRole('tab', { name: 'Details' }).click();
    await page.getByRole('button', { name: 'Remove game' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Remove game' }).click();
    await page.waitForURL('**/library');
    await page.getByRole('link', { name: 'Add your first game' }).waitFor();

    await page.getByRole('button', { name: 'PT', exact: true }).click();
    await page.getByRole('heading', { name: 'Biblioteca' }).waitFor();
    assert.equal(await page.locator('html').getAttribute('lang'), 'pt-PT');
  } finally {
    await context.close();
    await browser.close();
  }
});
