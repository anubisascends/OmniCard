import { test, expect } from '../fixtures';
import { signIn, sideNav } from '../helpers';
import { adminUser } from '../env';

// These start signed out: no saved session.
test.use({ storageState: { cookies: [], origins: [] } });

test.describe('sign-in', () => {
  test('a signed-out visitor gets the sign-in screen, not the app', async ({ page }) => {
    await page.goto('/app/collection');

    await expect(page.getByText('Sign in to continue.')).toBeVisible();
    await expect(page.getByLabel('Username or email')).toBeVisible();
    await expect(sideNav(page)).toHaveCount(0);
  });

  test('the API refuses a signed-out caller', async ({ request }) => {
    const status = await (await request.get('/api/auth/status')).json();
    expect(status).toMatchObject({ authRequired: true, authenticated: false });

    const res = await request.get('/api/locations');
    expect(res.status()).toBe(401);
  });

  test('a wrong password is refused and the visitor stays signed out', async ({ page }) => {
    await page.goto('/app/');
    await signIn(page, adminUser.username, 'not-the-password');

    await expect(page.getByRole('alert')).toBeVisible();
    await expect(page.getByLabel('Password', { exact: true })).toBeVisible();
    await expect(sideNav(page)).toHaveCount(0);
  });

  test('the seeded Admin signs in, lands on the page asked for, and can sign out', async ({ page }) => {
    await page.goto('/app/collection');
    await signIn(page, adminUser.username, adminUser.password);

    await expect(page.getByRole('heading', { name: 'Collection', level: 4 })).toBeVisible();
    await expect(sideNav(page)).toBeVisible();

    await page.getByRole('button', { name: 'Account' }).click();
    await page.getByRole('menuitem', { name: 'Sign out' }).click();
    await expect(page.getByLabel('Username or email')).toBeVisible();
  });
});
