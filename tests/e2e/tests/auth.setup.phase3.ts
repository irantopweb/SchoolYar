import { test as setup, expect } from '@playwright/test';

const authFile = '.auth-e2e/user.json';

// ورود مدیر مدرسه در محیط E2E ایزوله (پورت ۵۰۰۸، دیتابیس SchoolYar_E2E)
setup('ورود مدیر مدرسه demo در محیط E2E و ذخیره نشست', async ({ page }) => {
    await page.goto('/Account/Login');
    await page.fill('input[name="UserName"]', 'schooladmin');
    await page.fill('input[name="Password"]', 'Demo@12345');
    await page.click('button[type="submit"]');
    await page.waitForURL(/\/$|Dashboard/, { timeout: 20_000 });
    await expect(page.locator('.app-sidebar')).toBeVisible({ timeout: 15_000 });
    await page.context().storageState({ path: authFile });
});