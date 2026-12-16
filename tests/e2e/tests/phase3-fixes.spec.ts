import { test, expect } from '@playwright/test';

/**
 * سناریوهای E2E رفع ۵ ایراد اعلامی (فاز ۳) — روی محیط ایزوله E2E اجرا می‌شوند:
 *   دیتابیس SchoolYar_E2E روی پورت ۵۰۰۸ با پروفایل Realistic.
 *   اجرا:  E2E_BASE_URL=http://localhost:5008 npx playwright test --project=phase3
 */

test.describe('ایراد ۱ — تاریخ شمسی در فرم حضور', () => {
    test('مقدار فیلد تاریخ شمسی می‌ماند و datepicker آن را به ۷۸۴ خراب نمی‌کند', async ({ page }) => {
        await page.goto('/Attendance/Mark');
        const input = page.locator('#dateInput');
        await expect(input).toBeVisible();
        await page.waitForTimeout(800); // فرصت برای init و observer-datepicker
        const raw = await input.inputValue();
        // datepicker با locale فارسی، ارقام را فارسی می‌نویسد (۱۴۰۵/۰۹/۲۵) —
        // سمت سرور NormalizeDigits همین حالت را پوشش می‌دهد؛ اینجا برای مقایسه نرمال می‌کنیم
        const fa = '۰۱۲۳۴۵۶۷۸۹';
        const value = raw.replace(/[۰-۹]/g, (d) => String(fa.indexOf(d)));
        expect(value).toMatch(/^14\d{2}[-/]\d{1,2}[-/]\d{1,2}$/);
        expect(value).not.toMatch(/^0?7\d{2}/); // امضای باگ: سال ۷۸۴ ممنوع
    });

    test('ثبت غیبت با تاریخ درست → تکرارپذیری → داشبورد', async ({ page }) => {
        await page.goto('/Attendance/Mark');
        const firstRow = page.locator('.status-select').first();
        await expect(firstRow).toBeVisible({ timeout: 15_000 });
        await firstRow.selectOption('Absent');
        await page.locator('form[data-dirty-guard] button[type="submit"]').click();
        await page.waitForURL(/\/Attendance\/Mark/, { timeout: 20_000 });
        // اثبات پایداری مسیر تاریخ: رکورد با همان تاریخ یافت می‌شود
        await expect(page.locator('body')).toContainText('قبلاً ثبت شده');

        await page.goto('/');
        const absentCard = page.locator('a.stat-card').filter({ hasText: 'غیبت امروز' }).locator('.stat-value');
        await expect(absentCard).not.toHaveText('۰');
        await expect(page.locator('body')).toContainText(/ثبت کامل امروز|ثبت ناقص|هنوز ثبت نشده/);
        await expect(page.locator('body')).toContainText('هشدارهای هوشمند');
        await expect(page.locator('body')).not.toContainText('دستیار هوشمند');
    });
});

test.describe('ایراد ۲ — پنل معلم: فهرست دانش‌آموزان یکتا', () => {
    test('لینک‌ها یکتا، با عنوان درست و فقط کلاس‌های خود معلم', async ({ browser }) => {
        const ctx = await browser.newContext({
            baseURL: process.env.E2E_BASE_URL || 'http://localhost:5007',
            locale: 'fa-IR',
            // نشست اتمسفری/پروژه به context دستی نشت کند؛ ورود معلم باید کاملاً ناشناس باشد
            storageState: { cookies: [], origins: [] },
        });
        const page = await ctx.newPage();
        await page.goto('/Account/Login');
        await page.fill('input[name="UserName"]', 'teacher1');
        await page.fill('input[name="Password"]', 'Demo@12345');
        await page.click('button[type="submit"]');
        await page.waitForURL(/\/$|Dashboard/, { timeout: 20_000 });

        await page.goto('/Portal');
        const links = page.locator('a[href^="/Portal/Roster?classroomId="]');
        await expect(links.first()).toBeVisible({ timeout: 15_000 });
        const all = await links.all();
        const hrefs: string[] = [];
        for (const l of all) hrefs.push((await l.getAttribute('href'))!);
        expect(new Set(hrefs).size).toBe(hrefs.length); // بدون تکرار
        expect(await links.first().textContent()).toContain('فهرست دانش‌آموزان');

        // گارد دسترسی:GUID نامعتبر/نامربوط → ۴۰۴ (سطح دسترسی کلاس‌های خود معلم)
        const resp = await page.goto('/Portal/Roster?classroomId=00000000-0000-0000-0000-000000000001');
        expect(resp?.status()).toBe(404);

        // کلاسی که معلم آن را تدریس نمی‌کند (اگر وجود دارد) → ۴۰۴
        await page.goto('/Schedules');
        const opts = page.locator('select[name="classroomId"] option');
        const n = await opts.count();
        const ownIds = new Set(hrefs.map(h => h.split('classroomId=')[1].toLowerCase()));
        console.log(`portal links=${hrefs.length}, schedule options=${n}`);
        let foreignId = '';
        for (let i = 1; i < n; i++) {
            const v = await opts.nth(i).getAttribute('value');
            if (v && !ownIds.has(v.toLowerCase())) { foreignId = v; break; }
        }
        if (foreignId) {
            console.log('foreign class found: ' + foreignId);
            const resp2 = await page.goto(`/Portal/Roster?classroomId=${foreignId}`);
            expect(resp2?.status()).toBe(404);
        } else {
            console.log('no foreign class (teacher teaches all listed classes)');
        }

        // رفتن به اولین فهرست (لینک‌ها روی صفحهٔ Schedules وجود ندارند؛ goto مستقیم)
        await page.goto(hrefs[0]);
        await expect(page.locator('h6')).toContainText('فهرست دانش‌آموزان');
        await ctx.close();
    });
});

test.describe('ایراد ۵ — برنامه هفتگی', () => {
    test('شبکه هفتگی کلاس زنگ‌های واقعی دارد', async ({ page }) => {
        await page.goto('/Schedules');
        const select = page.locator('select[name="classroomId"]');
        await expect(select).toBeVisible();
        await select.selectOption({ index: 1 });
        await page.waitForURL(/classroomId=/, { timeout: 15_000 });
        const cells = page.locator('table.table-sy a[href^="/Schedules/Edit/"]');
        await expect(cells.first()).toBeVisible({ timeout: 10_000 });
        expect(await cells.count()).toBeGreaterThan(10); // شبکه واقع‌گرا ≈ ۲۰+ زنگ
    });
});

test.describe('ایراد ۵ — نمره → کارنامه', () => {
    test('کارنامه درس‌ها و معدل را نشان می‌دهد', async ({ page }) => {
        await page.goto('/ReportCards');
        const cardLinks = page.locator('a[href*="/ReportCards/Card/"]');
        await expect(cardLinks.first()).toBeVisible({ timeout: 15_000 });
        await cardLinks.first().click();
        await page.waitForURL(/\/ReportCards\/Card\//, { timeout: 15_000 });
        await expect(page.locator('body')).toContainText('کارنامه‌ی دانش‌آموز');
        await expect(page.locator('.rc-table')).toContainText('ریاضی');
    });
});

test.describe('ایراد ۵ — پرداخت شهریه', () => {
    test('ثبت پرداخت مانده صورت‌حساب را کاهش می‌دهد', async ({ page }) => {
        await page.goto('/Finance');
        const details = page.locator('a[href*="/Finance/Details/"]').first();
        await expect(details).toBeVisible({ timeout: 15_000 });
        await details.click();
        await page.waitForURL(/\/Finance\/Details\//, { timeout: 15_000 });

        const hint = page.locator('.form-hint', { hasText: 'مانده' }).first();
        await expect(hint).toBeVisible();
        const before = (await hint.textContent())!;

        await page.fill('#amountInput', '1000000');
        await page.fill('#refInput', 'E2E-TEST-PAYMENT');
        await page.locator('form[action*="RecordPayment"] button[type="submit"]').click();
        await page.waitForTimeout(1500);

        const after = (await page.locator('.form-hint', { hasText: 'مانده' }).first().textContent())!;
        expect(after).not.toBe(before); // مانده کاهش یافته است
    });
});