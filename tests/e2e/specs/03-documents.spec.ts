import { expect, test } from '@playwright/test';
import { OWNER, addLine, addRow, api, choose, newDocument, openRegister, post, reverse, saveButton, signIn, stamp, toast } from './support';

/** A sale on an account line: saved, posted, printed and reversed, the reversal pointing back at it. */
test('a sale is posted, printed and reversed', async ({ page }) => {
  const client = `Klient Shitje ${stamp}`;
  await signIn(page);
  await addRow(page, 'partners', 'Clients', 'SME', client);

  await newDocument(page, 'Sales', 'FSHM');
  const editor = page.locator('app-document-editor');
  await choose(page, editor.locator('ui-field.side').nth(0), '');
  await choose(page, editor.locator('ui-field.side').nth(1), client, client);
  await addLine(page, 'Account', '705', '100');
  await saveButton(editor).click();
  await expect(editor.locator('h1')).toContainText('FSHM');
  await expect(editor.locator('.totals')).toContainText('120.00');

  await post(page);
  // A posted document is no longer edited: Reverse is in its More menu.
  await expect(editor.getByRole('button', { name: 'More' })).toBeVisible();
  await expect(editor.getByRole('button', { name: 'Post', exact: true })).toHaveCount(0);

  const id = page.url().split('/').pop()!;
  expect(await api(page, `/api/v1/documents/${id}/pdf`)).toEqual({ status: 200, head: '%PDF' });

  await reverse(page);
  await expect(editor.locator('h1')).not.toContainText(/FSHM\d/);
  await expect(editor.locator('header.rec-head ui-status')).toContainText(/Reversal of FSHM\d/);
  await expect(editor.locator('.totals')).toContainText('120.00');
});

/** A new product gets its unit in the Units tab, is bought into the company and sold from it; the stock report shows what is left. */
test('goods bought into the company are sold from it, its stock going in and out', async ({ page }) => {
  const [product, supplier, client] = [`Kafe E2E ${stamp}`, `Furnitori ${stamp}`, `Klient Mall ${stamp}`];
  await signIn(page);
  await addRow(page, 'partners', 'Suppliers', 'SME', supplier);
  await addRow(page, 'partners', 'Clients', 'SME', client);
  await addRow(page, 'products', 'Products', 'Goods', product);

  // Its unit: none of its own yet.
  const panel = page.locator('app-element-panel');
  await panel.getByRole('tab', { name: 'Units' }).click();
  const units = panel.locator('app-product-units');
  await choose(page, units.locator('.add'), 'Piece', 'Piece');
  await expect(units.locator('.units li', { hasText: 'Piece' })).toContainText('Default');
  await units.getByRole('button', { name: 'Save the units' }).click();
  await toast(page, 'Units saved.');

  const editor = page.locator('app-document-editor');
  async function goods(list: string, code: string, from: string, to: string, quantity: string, price: string): Promise<void> {
    await newDocument(page, list, code);
    await choose(page, editor.locator('ui-field.side').nth(0), from, from);
    await choose(page, editor.locator('ui-field.side').nth(1), to, to);
    await addLine(page, 'Item', product, price);
    const row = editor.locator('app-line-grid tbody tr').last();
    // The line's unit (its own select, after the line's place on documents with a cost-centre side).
    await expect(row.getByRole('combobox', { name: 'Unit' })).toContainText('Piece');
    await row.locator('input[aria-label=Quantity]').fill(quantity);
    await post(page);
  }

  await goods('Purchases', 'FBM', supplier, OWNER.company, '10', '50');
  await goods('Sales', 'FSHM', OWNER.company, client, '4', '80');

  // The stock left: 10 in, 4 out.
  await page.goto('/reports/stock');
  await page.locator('app-report-page .run button').click();
  await expect(page.locator('app-report-page ui-table tbody tr', { hasText: product })).toContainText('6');

  // Bought in pieces: the unit is in use now and cannot be removed.
  await openRegister(page, 'products', 'Products');
  await page.locator('app-register-page .search input').fill(product);
  await page.locator('app-register-page ui-table tbody tr', { hasText: product }).first().click();
  await panel.getByRole('tab', { name: 'Units' }).click();
  await expect(units.locator('.units li', { hasText: 'Piece' })).toContainText('In use');
  await expect(units.getByRole('button', { name: 'Remove Piece' })).toBeDisabled();
});
