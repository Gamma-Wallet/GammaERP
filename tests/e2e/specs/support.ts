import { Download, Locator, Page, expect } from '@playwright/test';
import { existsSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

/** The company the global setup makes with create-company, and its owner (test values only: the e2e database is thrown away after every run). */
export const OWNER = { username: 'e2e.owner', password: 'e2e-owner-password-1', company: 'E2E Tregtia', code: 'E2E' };

/** The first password create-company gives the owner; the global setup changes it to OWNER.password at the first sign-in. */
export const FIRST_PASSWORD = 'e2e-first-password-1';

/** A name unique to this run, so a kept stack can run the specs again. */
export const stamp = Date.now().toString(36).slice(-5).toUpperCase();

/** An installed browser instead of Playwright's Chromium: E2E_BROWSER=msedge or chrome. */
export function browserChannel(): string | undefined {
  return process.env.E2E_BROWSER || undefined;
}

/** What the screens show once they are ready. */
export const READY = 'app-shell nav.sb-scroll';

/** Signs in through the API's sign-in page and waits for the screens (choosing the place when the user has several). */
export async function signIn(page: Page, username = OWNER.username, password = OWNER.password, place?: string): Promise<void> {
  const errors: string[] = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.goto('/');
  await page.waitForURL('**/account/login**');
  await page.fill('input[name=username]', username);
  await page.fill('input[name=password]', password);
  await page.click('button[type=submit]');
  await page.waitForSelector(`${READY}, app-choose-node button`);
  if (await page.locator('app-choose-node').count()) {
    await page.locator('app-choose-node button', { hasText: place ?? OWNER.company }).first().click();
    await page.waitForSelector(READY);
  }
  expect(errors, 'no script errors while signing in').toEqual([]);
}

/**
 * The first sign-in of a user an administrator gave a password: the sign-in page asks for their own password before the screens open
 * (the password given, the new one twice).
 */
export async function firstSignIn(page: Page, username: string, given: string, own: string): Promise<void> {
  await page.goto('/');
  await page.waitForURL('**/account/login**');
  await page.fill('input[name=username]', username);
  await page.fill('input[name=password]', given);
  await page.click('button[type=submit]');
  await page.waitForSelector('input[name=current]');
  await page.fill('input[name=current]', given);
  await page.fill('input[name=password]', own);
  await page.fill('input[name=confirm]', own);
  await page.click('button[type=submit]');
  await page.waitForSelector(`${READY}, app-choose-node button`);
}

/**
 * Opens a menu item by its name through All menus (/menus), which lists the user's whole menu: the side menu shows one module at a time, and a
 * document category with several types is a heading there. `under` picks the entry when the same name shows in several places.
 */
export async function openMenu(page: Page, item: string, under?: string): Promise<void> {
  await page.goto('/menus');
  const menus = page.locator('app-all-menus');
  await menus.getByLabel('Filter the menus').fill(item);
  const scope = under ? menus.locator('section', { hasText: under }) : menus;
  await scope.locator('.entry a').getByText(item, { exact: true }).first().click();
}

/** Chooses an option of a ui-select (searching first when it can search). */
export async function choose(page: Page, select: Locator, option: string, search?: string): Promise<void> {
  await select.locator('button.trigger').first().click();
  const panel = page.locator('.select-panel');
  await expect(panel).toBeVisible();
  if (search !== undefined && (await panel.locator('input.search').count())) {
    await panel.locator('input.search').fill(search);
  }
  await panel.locator('li[role=option]', { hasText: option }).first().click();
}

/** A labelled field (ui-field) by its label. */
export function field(scope: Locator | Page, label: string): Locator {
  const page = 'goto' in scope ? scope : scope.page();
  return scope.locator('ui-field').filter({ has: page.locator('.label', { hasText: new RegExp(`^\\s*${label.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}\\s*\\*?\\s*$`) }) }).first();
}

/**
 * The input of a field: its first one. A text kept in the company's two languages (a name, an address, a phone) has one input per language,
 * the company's default language first.
 */
export function input(scope: Locator | Page, label: string): Locator {
  return field(scope, label).locator('input').first();
}

/** Waits for a toast saying something. */
export async function toast(page: Page, text: string | RegExp): Promise<void> {
  await expect(page.locator('ui-toasts .toast', { hasText: text }).last()).toBeVisible();
}

/** Waits for a download started by an action, and checks it is a real file of the kind named by its first bytes. */
export async function download(page: Page, start: () => Promise<unknown>, kind: 'pdf' | 'xlsx'): Promise<Download> {
  const [file] = await Promise.all([page.waitForEvent('download'), start()]);
  const path = await file.path();
  const head = (await import('node:fs')).readFileSync(path).subarray(0, 4).toString('latin1');
  expect(head, `${file.suggestedFilename()} is a ${kind}`).toBe(kind === 'pdf' ? '%PDF' : 'PK\u0003\u0004');
  return file;
}

/** Opens a register at one of its categories. */
export async function openRegister(page: Page, entity: string, category: string): Promise<void> {
  await page.goto(`/entities/${entity}`);
  await page.locator('app-register-page nav.categories button.category', { hasText: category }).first().click();
}

/** Starts a new row of a type in the open register category, with its name. */
export async function newRow(page: Page, type: string, name: string): Promise<void> {
  await page.locator('app-register-page').getByRole('button', { name: 'New', exact: true }).click();
  const panel = page.locator('app-element-panel');
  await choose(page, field(panel, 'Type'), type);
  await input(panel, 'Name').fill(name);
}

export async function saveRow(page: Page): Promise<void> {
  await page.locator('app-element-panel footer').getByRole('button', { name: 'Save' }).click();
}

/** Adds a row to a register through its screen and waits until the list shows it. */
export async function addRow(page: Page, entity: string, category: string, type: string, name: string): Promise<void> {
  await openRegister(page, entity, category);
  await newRow(page, type, name);
  await saveRow(page);
  await page.locator('app-register-page .search input').fill(name);
  await expect(page.locator('app-register-page ui-table tbody tr', { hasText: name })).toHaveCount(1);
}

/** Calls the API as the signed-in screens do (their token and cost centre), for what a spec checks behind a screen. */
export async function api(page: Page, path: string): Promise<{ status: number; head: string }> {
  return page.evaluate(async url => {
    const tokens = JSON.parse(sessionStorage.getItem('gamma-erp.tokens') ?? '{}');
    const response = await fetch(url, { headers: { Authorization: `Bearer ${tokens.access}` } });
    const bytes = new Uint8Array(await response.arrayBuffer()).subarray(0, 4);
    return { status: response.status, head: String.fromCharCode(...bytes) };
  }, path);
}

/** The document editor's Save (its button also shows the key, Ctrl S). */
export function saveButton(editor: Locator): Locator {
  return editor.getByRole('button', { name: /^Save\b/ });
}

/** Posts the open document, confirming it. */
export async function post(page: Page): Promise<void> {
  await page.locator('app-document-editor').getByRole('button', { name: 'Post', exact: true }).click();
  await page.locator('ui-confirm').getByRole('button', { name: 'Post' }).click();
  await toast(page, 'posted');
}

/** Reverses the open, posted document from its More menu. */
export async function reverse(page: Page): Promise<void> {
  await page.locator('app-document-editor').getByRole('button', { name: 'More' }).click();
  await page.getByRole('menuitem', { name: /Reverse/ }).click();
  await page.locator('app-reverse-dialog').getByRole('button', { name: 'Reverse' }).click();
  await toast(page, 'reversed by');
}

/** Starts a new document of a type (its code) from the list of its category (a menu item, e.g. Sales). */
export async function newDocument(page: Page, list: string, code: string): Promise<void> {
  await openMenu(page, list);
  const lists = page.locator('app-document-list');
  await lists.getByRole('button', { name: /^New/ }).first().click();
  const item = page.locator('.menu-panel .menu-item', { hasText: code });
  if (await item.count()) {
    await item.first().click();
  }
  await expect(page.locator('app-document-editor')).toBeVisible();
}

/** Adds a line of a kind on an element found by a search, at a price. */
export async function addLine(page: Page, kind: string, element: string, price: string): Promise<void> {
  const grid = page.locator('app-document-editor app-line-grid');
  await grid.locator('.add button').first().click();
  const menu = page.locator('.menu-panel .menu-item', { hasText: kind });
  if (await menu.count()) {
    await menu.first().click();
  }
  const row = grid.locator('tbody tr').last();
  // The line's element (a product, an account…): its select is labelled "Item" whatever the kind.
  await choose(page, row.locator('ui-select').filter({ has: page.getByRole('combobox', { name: 'Item', exact: true }) }).first(), element, element);
  await row.locator('input[aria-label=Quantity]').fill('1');
  await row.locator('input[aria-label=Price]').fill(price);
}

/** A posted sale to a client on an account line (sales of goods, 705), through the editor. */
export async function postSale(page: Page, client: string, price: string): Promise<void> {
  await newDocument(page, 'Sales', 'FSHM');
  const editor = page.locator('app-document-editor');
  await choose(page, editor.locator('ui-field.side').nth(0), '');
  await choose(page, editor.locator('ui-field.side').nth(1), client, client);
  await addLine(page, 'Account', '705', price);
  await post(page);
}

/** What the global setup kept: the first Claude token create-company printed, for specs that work through the MCP server. */
export function claudeToken(): string {
  const state = join(dirname(fileURLToPath(import.meta.url)), '..', '.e2e-state.json');
  if (!existsSync(state)) {
    throw new Error('No .e2e-state.json: the global setup did not run.');
  }
  return (JSON.parse(readFileSync(state, 'utf8')) as { token: string }).token;
}

/** One MCP tool call (JSON-RPC over HTTP, as Claude makes it); answers the tool's result, refusing an error. */
export async function mcp(base: string, token: string, tool: string, args: Record<string, unknown>): Promise<unknown> {
  const response = await fetch(`${base}/mcp`, {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${token}`, 'Content-Type': 'application/json', Accept: 'application/json, text/event-stream', 'MCP-Protocol-Version': '2025-06-18',
    },
    body: JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name: tool, arguments: args } }),
  });
  const text = await response.text();
  // A streamed answer carries the JSON on its data: line.
  const json = text.split('\n').find(l => l.startsWith('data:'))?.slice(5) ?? text;
  const answer = JSON.parse(json) as { error?: { message: string }; result?: { isError?: boolean; content?: { text?: string }[] } };
  const body = answer.result?.content?.map(c => c.text ?? '').join('\n') ?? '';
  if (!response.ok || answer.error || answer.result?.isError) {
    throw new Error(`MCP ${tool} was refused: ${answer.error?.message ?? (body || response.status)}`);
  }
  try {
    return JSON.parse(body);
  } catch {
    return body;
  }
}
