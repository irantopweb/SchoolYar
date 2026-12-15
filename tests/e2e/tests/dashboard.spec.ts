import { test, expect } from '@playwright/test';
import { shot, fontLoaded } from './helpers';

test('داشبورد: کارت‌های آماری، نمودار، اقدامات و آیکون‌های منو', async ({ page }) => {
    await page.goto('/');

    // پوسته اصلی
    await expect(page.locator('.app-sidebar')).toBeVisible();
    await expect(page.locator('.app-header')).toBeVisible();
    await expect(page.locator('.app-footer')).toBeVisible();

    // فونت آیکون‌ها باید بارگذاری شده باشد (رفع مشکل مربع‌های خالی)
    expect(await fontLoaded(page, 'bootstrap-icons')).toBe(true);
    expect(await fontLoaded(page, 'Vazirmatn')).toBe(true);

    // کارت‌های آماری داشبورد
    const statCards = page.locator('.stat-card');
    await expect(statCards).toHaveCount(4);
    await expect(statCards.first()).toBeVisible();

    // نمودار Chart.js باید رندر شده باشد (canvas با محتوا)
    const chart = page.locator('#studentsByGradeChart');
    await expect(chart).toBeVisible();
    const chartSize = await chart.evaluate((el: HTMLCanvasElement) => el.width * el.height);
    expect(chartSize).toBeGreaterThan(0);

    // بخش «اقدامات موردنیاز من»
    await expect(page.locator('text=اقدامات موردنیاز من')).toBeVisible();

    // منوی کناری: آیتم‌های اصلی با آیکون
    await expect(page.locator('.sidebar-nav .nav-item', { hasText: 'داشبورد' })).toBeVisible();
    await expect(page.locator('.sidebar-nav', { hasText: 'دانش‌آموزان و پذیرش' })).toBeVisible();

    await shot(page, '03-dashboard');
});

test('جستجوی فوری منوی کناری', async ({ page }) => {
    await page.goto('/');
    const search = page.locator('#menuSearch');
    await search.fill('پیام');
    // آیتم صندوق پیام باید دیده شود و بقیه پنهان شوند
    await expect(page.locator('.nav-item', { hasText: 'صندوق پیام' })).toBeVisible();
    await shot(page, '04-menu-search');
});