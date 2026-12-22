import { expect, test } from '@playwright/test';
import { OWNER, READY, claudeToken, mcp, signIn, stamp } from './support';

/**
 * There is no public sign-up: the first company and its administrator are made on the server (create-company, in the global setup, which
 * also makes the owner's first sign-in). These cover what follows: the owner's entry page, and a user an administrator makes, whose first
 * sign-in asks for their own password.
 */
test.describe('first sign-in', () => {
  test('the owner lands on the home page, asked to finish the company; a single company has no group to add to', async ({ page }) => {
    await signIn(page);
    await expect(page.locator('app-home .finish', { hasText: 'Finish your company' })).toBeVisible();
    await page.goto('/new-company');
    await expect(page.locator('app-new-company .card')).toContainText('single company');
  });

  test('a user made by the administrator chooses their own password at the first sign-in, and is refused until it is right', async ({ page }, info) => {
    const user = { username: `e2e.first.${stamp.toLowerCase()}`, given: 'e2e-given-password-1', own: 'e2e-own-password-1' };
    // Made as Claude makes it: the administrator's first Claude token, from create-company.
    await mcp(info.project.use.baseURL!, claudeToken(), 'add_user', {
      confirm: true, username: user.username, name: `Përdorues E2E ${stamp}`, password: user.given, roles: ['SELLER'], places: [OWNER.code],
    });

    await page.goto('/');
    await page.waitForURL('**/account/login**');
    await page.fill('input[name=username]', user.username);
    await page.fill('input[name=password]', user.given);
    await page.click('button[type=submit]');
    await expect(page.locator('h1')).toHaveText('Choose your own password');

    async function change(current: string, password: string, confirm: string): Promise<void> {
      await page.fill('input[name=current]', current);
      await page.fill('input[name=password]', password);
      await page.fill('input[name=confirm]', confirm);
      await page.click('button[type=submit]');
    }

    await change(user.given, user.own, 'something-else-1');
    await expect(page.locator('p.error')).toContainText('The two passwords are different.');
    await change(user.given, user.given, user.given);
    await expect(page.locator('p.error')).toContainText('different from the one you were given');
    await change(user.given, user.own, user.own);
    await page.waitForSelector(`${READY}, app-choose-node button`);

    // From now on the user's own password opens the screens directly.
    await page.context().clearCookies();
    await signIn(page, user.username, user.own);
  });
});
