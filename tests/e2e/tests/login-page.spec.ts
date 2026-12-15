import { test, expect } from '@playwright/test';
import { shot, fontLoaded } from './helpers';

test('صفحه ورود: رندر RTL، فونت وزیرمتن و پیام خطای فارسی', async ({ page }) => {
    await page.goto('/Account/Login');

    // ساختار صفحه
    await expect(page.locator('.login-card')).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
    await expect(page.locator('h1')).toContainText('مدرسه‌یار');

    // فونت وزیرمتن باید بارگذاری شده باشد
    expect(await fontLoaded(page, 'Vazirmatn')).toBe(true);

    await shot(page, '01-login-page');

    // رمز اشتباه → پیام فارسی مشخص
    await page.fill('input[name="UserName"]', 'schooladmin');
    await page.fill('input[name="Password"]', 'WrongPass1!');
    await page.click('button[type="submit"]');
    await expect(page.locator('.alert-danger, .validation-summary-errors, [asp-validation-summary]'))
        .toContainText('نادرست', { timeout: 10_000 });

    await shot(page, '02-login-invalid-password');
});