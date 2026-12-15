import { defineConfig, devices } from '@playwright/test';

/**
 * کانفیگ تست‌های E2E مدرسه‌یار
 * پیش‌نیاز: برنامه روی http://localhost:5007 در حال اجرا باشد.
 */
export default defineConfig({
    testDir: './tests',
    timeout: 60_000,
    fullyParallel: false,
    workers: 1,
    retries: 0,
    reporter: [
        ['list'],
        ['html', { outputFolder: 'playwright-report', open: 'never' }],
    ],
    use: {
        baseURL: 'http://localhost:5007',
        viewport: { width: 1440, height: 900 },
        locale: 'fa-IR',
        actionTimeout: 15_000,
        screenshot: 'only-on-failure',
        video: 'retain-on-failure',
        trace: 'retain-on-failure',
    },
    projects: [
        {
            name: 'setup',
            testMatch: /auth\.setup\.ts/,
        },
        {
            name: 'anonymous',
            testMatch: /login-page\.spec\.ts/,
        },
        {
            name: 'chromium',
            use: {
                ...devices['Desktop Chrome'],
                storageState: '.auth/user.json',
            },
            dependencies: ['setup'],
            // تست صفحه ورود فقط در پروژه anonymous اجرا می‌شود (اینجا کاربر لاگین است)
            testIgnore: /login-page\.spec\.ts/,
        },
    ],
});