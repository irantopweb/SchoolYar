// ============================================================
// مدرسه‌یار — نمایش اعداد با ارقام فارسی (۰ تا ۹)
// فقط متن «نمایشی» تبدیل می‌شود؛ مقدار فیلدهای فرم (value) و
// اسکریپت‌ها دست‌نخورده می‌مانند تا سرور ارقام لاتین را دریافت کند.
// برای استثنا: افزودن ویژگی data-no-convert به المان.
// ============================================================
(function () {
    'use strict';

    const FA_DIGITS = '۰۱۲۳۴۵۶۷۸۹';
    const HAS_LATIN_DIGIT = /[0-9]/;

    const toFa = (value) => String(value).replace(/[0-9]/g, (d) => FA_DIGITS[d.charCodeAt(0) - 48]);

    // در دسترس برای سایر اسکریپت‌ها (مثل Chart.js)
    window.SY = window.SY || {};
    window.SY.toPersianDigits = toFa;

    const SKIP_TAGS = new Set(['SCRIPT', 'STYLE', 'NOSCRIPT', 'TEXTAREA']);

    const shouldSkip = (el) =>
        !el || SKIP_TAGS.has(el.tagName) || !!el.closest('[data-no-convert]');

    function convertTextNode(node) {
        const value = node.nodeValue;
        if (value && HAS_LATIN_DIGIT.test(value)) node.nodeValue = toFa(value);
    }

    function walkAndConvert(root) {
        if (!root) return;
        if (root.nodeType === Node.TEXT_NODE) {
            if (!shouldSkip(root.parentElement)) convertTextNode(root);
            return;
        }
        const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
            acceptNode(node) {
                if (!node.nodeValue || !HAS_LATIN_DIGIT.test(node.nodeValue)) return NodeFilter.FILTER_SKIP;
                if (shouldSkip(node.parentElement)) return NodeFilter.FILTER_REJECT;
                return NodeFilter.FILTER_ACCEPT;
            }
        });
        const pending = [];
        let current;
        while ((current = walker.nextNode())) pending.push(current);
        for (const node of pending) convertTextNode(node);
    }

    function start() {
        if (!document.body) return;
        walkAndConvert(document.body);

        // پوشش محتوای پویا (فیلترها، AJAX، رندرهای بعدی)
        const observer = new MutationObserver((mutations) => {
            for (const mutation of mutations) {
                for (const node of mutation.addedNodes) {
                    if (node.nodeType === Node.ELEMENT_NODE) walkAndConvert(node);
                    else if (node.nodeType === Node.TEXT_NODE && !shouldSkip(node.parentElement)) convertTextNode(node);
                }
            }
        });
        observer.observe(document.body, { childList: true, subtree: true });
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start);
    else start();
})();