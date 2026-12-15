import { test, expect } from '@playwright/test';
import { shot } from './helpers';

test('گردش کار پذیرش: ایجاد درخواست، گذار وضعیت و اعلان', async ({ page }) => {
    const stamp = Date.now().toString().slice(-6);

    // ایجاد درخواست جدید از فرم
    await page.goto('/Admissions/Create');
    await page.fill('input[name="ApplicantFirstName"]', `تست${stamp}`);
    await page.fill('input[name="ApplicantLastName"]', 'پذیرش');
    await page.fill('input[name="NationalId"]', `0${stamp}123456`.slice(0, 10));
    await page.fill('input[name="BirthDateJalali"]', '1395-03-15');
    await page.fill('input[name="GuardianFullName"]', 'والد تست پذیرش');
    await page.fill('input[name="GuardianMobile"]', '09120000000');
    await page.fill('input[name="DesiredGrade"]', '7');
    await page.locator('.app-content button[type="submit"]').click();
    await page.waitForURL(/\/Admissions\/Details\//, { timeout: 20_000 });

    // وضعیت اولیه: پیش‌نویس
    await expect(page.locator('.status-badge')).toContainText('پیش‌نویس');
    await shot(page, '11-admission-draft');

    // گذار به «ارسال‌شده»
    await page.selectOption('select[name="to"]', 'Submitted');
    await page.locator('.app-content button[type="submit"]').click();
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.status-badge')).toContainText('ارسال‌شده');
    await shot(page, '12-admission-submitted');

    // ادامه گردش تا «در حال بررسی»
    await page.selectOption('select[name="to"]', 'UnderReview');
    await page.locator('.app-content button[type="submit"]').click();
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.status-badge')).toContainText('در حال بررسی');

    // تاریخچه گردش کار باید رویدادها را نشان دهد
    await expect(page.locator('.timeline-item').first()).toBeVisible();
    await shot(page, '13-admission-timeline');
});

test('فهرست پذیرش: فیلتر وضعیت', async ({ page }) => {
    await page.goto('/Admissions?status=Submitted');
    await expect(page.locator('.table-sy, .empty-state').first()).toBeVisible();
    await shot(page, '14-admissions-filtered');
});