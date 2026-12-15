import { Page } from '@playwright/test';

/** ثبت اسکرین‌شات در پوشه screenshots برای بازبینی بصری */
export async function shot(page: Page, name: string) {
    await page.screenshot({ path: `screenshots/${name}.png` });
}

/** بررسی بارگذاری بودن فونت آیکون/وزیرمتن در مرورگر */
export async function fontLoaded(page: Page, family: string, size = '1rem'): Promise<boolean> {
    return page.evaluate(
        ([f, s]) => (document as any).fonts.check(`${s} "${f}"`),
        [family, size] as const,
    );
}