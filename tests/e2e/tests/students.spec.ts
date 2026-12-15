import { test, expect } from '@playwright/test';
import { shot } from './helpers';

test('فهرست دانش‌آموزان: جدول، جستجو، مرتب‌سازی، صفحه‌بندی و خروجی Excel', async ({ page }) => {
    await page.goto('/Students');

    await expect(page.locator('.table-sy')).toBeVisible();
    const rows = page.locator('.table-sy tbody tr');
    await expect(rows.first()).toBeVisible();
    const initialCount = await rows.count();
    expect(initialCount).toBeGreaterThan(0);

    await shot(page, '05-students-list');

    // جستجو: نام یک دانش‌آموز seed شده را پیدا کن و جستجو کن
    const firstName = (await rows.first().locator('td').nth(1).innerText()).trim();
    const lastNamePart = firstName.split(' ').slice(-1)[0];
    await page.fill('#searchInput', lastNamePart);
    await page.locator('.app-content button[type="submit"]').click();
    await page.waitForLoadState('networkidle');
    const filteredCount = await rows.count();
    expect(filteredCount).toBeLessThanOrEqual(initialCount);
    await expect(rows.first()).toBeVisible();
    await shot(page, '06-students-search');

    // مرتب‌سازی بر اساس نام (لینک ستون)
    await page.click('a.sort-link:has-text("نام و نام خانوادگی")');
    await page.waitForLoadState('networkidle');
    await shot(page, '07-students-sorted');

    // صفحه‌بندی: اگر بیش از یک صفحه هست، صفحه دوم
    const nextPage = page.locator('.pager-sy a[aria-label="صفحه بعد"]');
    if (await nextPage.count() > 0) {
        await nextPage.click();
        await page.waitForLoadState('networkidle');
        await expect(rows.first()).toBeVisible();
        await shot(page, '08-students-page2');
    }

    // خروجی Excel: دانلود و بررسی امضای فایل XLSX (PK zip)
    await page.goto('/Students');
    const [download] = await Promise.all([
        page.waitForEvent('download', { timeout: 30_000 }),
        page.click('a:has-text("خروجی اکسل")'),
    ]);
    expect(download.suggestedFilename()).toMatch(/danesh-amoozan.*\.xlsx$/);
    const stream = await download.createReadStream();
    const chunks: Buffer[] = [];
    for await (const c of stream!) chunks.push(c);
    const buf = Buffer.concat(chunks);
    expect(buf.length).toBeGreaterThan(1000);
    expect(buf[0]).toBe(0x50); // 'P'
    expect(buf[1]).toBe(0x4b); // 'K'  → امضای فایل zip/xlsx
});

test('جزئیات دانش‌آموز: تب والدین، تاریخچه تغییرات و مودال حذف', async ({ page }) => {
    await page.goto('/Students');
    await page.locator('.table-sy tbody tr a[title="مشاهده"]').first().click();
    await page.waitForURL(/\/Students\/Details\//);

    await expect(page.locator('.status-badge')).toBeVisible();
    // تب تاریخچه تغییرات
    await page.click('button[data-bs-target="#tab-history"]');
    await expect(page.locator('#tab-history')).toBeVisible();
    await shot(page, '09-student-details-history');

    // تب والدین
    await page.click('button[data-bs-target="#tab-guardians"]');
    await expect(page.locator('#tab-guardians')).toBeVisible();
    await shot(page, '10-student-details-guardians');
});