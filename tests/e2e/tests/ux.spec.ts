import { test, expect } from '@playwright/test';
import { shot } from './helpers';

test('صندوق پیام: پیام‌ها، خوانده‌شدن و شمارنده', async ({ page }) => {
    await page.goto('/Messages');
    await expect(page.locator('.card-sy').first()).toBeVisible();

    const items = page.locator('.border-bottom');
    const count = await items.count();

    if (count > 0) {
        await shot(page, '15-messages-inbox');
        // «خوانده‌کردن همه»
        await page.click('button:has-text("خوانده‌کردن همه")');
        await page.waitForLoadState('networkidle');
        await expect(page.locator('.badge.rounded-pill.bg-danger', { hasText: 'جدید' })).toHaveCount(0);
        await shot(page, '16-messages-all-read');
    } else {
        await shot(page, '15-messages-empty');
    }
});

test('تم تاریک: تغییر و بازگشت', async ({ page }) => {
    await page.goto('/');
    const html = page.locator('html');

    await page.click('#themeToggle');
    await expect(html).toHaveAttribute('data-bs-theme', 'dark', { timeout: 5_000 });
    await shot(page, '17-dashboard-dark');

    await page.click('#themeToggle');
    await expect(html).toHaveAttribute('data-bs-theme', 'light', { timeout: 5_000 });
});

test('نمای موبایل: چیدمان واکنش‌گرا و منوی کشویی', async ({ browser }) => {
    const context = await browser.newContext({
        viewport: { width: 390, height: 844 },
        isMobile: true,
        hasTouch: true,
        storageState: '.auth/user.json',
    });
    const page = await context.newPage();
    await page.goto('/');
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.app-header')).toBeVisible();

    // سایدبار در موبایل باید خارج از Viewport باشد (right: -260px)
    const sidebar = page.locator('#appSidebar');

    // اطمینان از اعمال شدن CSS موبایل (position: fixed) پیش از اندازه‌گیری
    await expect
        .poll(async () => sidebar.evaluate(el => getComputedStyle(el).position), { timeout: 10_000 })
        .toBe('fixed');

    const boxBefore = await sidebar.boundingBox();
    expect(boxBefore === null || boxBefore.x >= 390).toBeTruthy();

    // با دکمه همباز باید داخل صفحه بیاید (انیمیشن ۲۵۰ms → با poll تا پایداری)
    await page.click('#sidebarToggle');
    await expect(sidebar).toHaveClass(/open/);
    await expect
        .poll(async () => (await sidebar.boundingBox())?.x ?? 9999, { timeout: 5_000 })
        .toBeLessThan(390);
    await shot(page, '18-mobile-sidebar');

    await context.close();
});