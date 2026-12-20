// ============================================================
// مدرسه‌یار — اسکریپت مشترک پوسته
// تم، منو، نوار توضیح، Datepicker شمسی، ضدارسال مجدد (بند 09.09)
// ============================================================
(function () {
    'use strict';

    // ---------- تم روشن/تاریک (بند 06.10) ----------
    const html = document.documentElement;
    const applyTheme = (theme) => {
        html.setAttribute('data-bs-theme', theme);
        localStorage.setItem('sy-theme', theme);
    };
    const savedTheme = localStorage.getItem('sy-theme');
    if (savedTheme) html.setAttribute('data-bs-theme', savedTheme);
    const themeToggle = document.getElementById('themeToggle');
    if (themeToggle) {
        themeToggle.addEventListener('click', () => {
            const current = html.getAttribute('data-bs-theme') === 'dark' ? 'light' : 'dark';
            applyTheme(current);
            // ذخیره در پروفایل کاربر (بهترین تلاش؛ خطای شبکه مانع تغییر تم محلی نمی‌شود)
            const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
            if (token) {
                fetch('/Account/SaveTheme', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/x-www-form-urlencoded', 'RequestVerificationToken': token },
                    body: 'theme=' + encodeURIComponent(current),
                }).catch(() => {});
            }
        });
    }

    // ---------- منوی کناری موبایل ----------
    const sidebar = document.getElementById('appSidebar');
    const backdrop = document.getElementById('sidebarBackdrop');
    const toggle = document.getElementById('sidebarToggle');
    if (toggle && sidebar) {
        toggle.addEventListener('click', () => {
            sidebar.classList.toggle('open');
            backdrop?.classList.toggle('show');
        });
        backdrop?.addEventListener('click', () => {
            sidebar.classList.remove('open');
            backdrop.classList.remove('show');
        });
    }

    // ---------- گروه‌های باز/بسته منو با حفظ وضعیت (بند 07.11) ----------
    document.querySelectorAll('.nav-group-toggle').forEach((btn) => {
        const group = btn.closest('.nav-group');
        const key = 'sy-nav-' + (group?.dataset.group || '');
        if (localStorage.getItem(key) === 'open') group?.classList.add('open');
        btn.addEventListener('click', () => {
            group?.classList.toggle('open');
            localStorage.setItem(key, group?.classList.contains('open') ? 'open' : 'closed');
            btn.setAttribute('aria-expanded', group?.classList.contains('open') ? 'true' : 'false');
        });
    });

    // ---------- جستجوی فوری منو (بند 07.02) ----------
    const menuSearch = document.getElementById('menuSearch');
    if (menuSearch) {
        menuSearch.addEventListener('input', () => {
            const q = menuSearch.value.trim();
            document.querySelectorAll('#sidebarNav .nav-item, #sidebarNav .nav-subitem').forEach((el) => {
                const key = (el.dataset.key || '') + ' ' + (el.textContent || '');
                const show = q === '' || key.includes(q);
                el.style.display = show ? '' : 'none';
            });
            // نمایش گروه‌هایی که زیرمنوی قابل مشاهده دارند
            document.querySelectorAll('.nav-group').forEach((g) => {
                const anyVisible = [...g.querySelectorAll('.nav-subitem')].some((s) => s.style.display !== 'none');
                g.style.display = q === '' || anyVisible ? '' : 'none';
                if (q !== '' && anyVisible) g.classList.add('open');
            });
        });
    }

    // ---------- هایلایت آیتم فعال منو ----------
    const path = window.location.pathname;
    document.querySelectorAll('#sidebarNav a[href]').forEach((a) => {
        const href = a.getAttribute('href');
        if (href === '/' ) {
            if (path === '/' || path === '') a.classList.add('active');
        } else if (path === href || path.startsWith(href + '/')) {
            a.classList.add('active');
            a.closest('.nav-group')?.classList.add('open');
        }
    });

    // ---------- نوار توضیح صفحه: بستن با حفظ (بند 06.17) ----------
    const infoBar = document.getElementById('pageInfoBar');
    const infoClose = document.querySelector('.page-info-close');
    if (infoBar && infoClose) {
        const pageKey = 'sy-info-hidden-' + (infoBar.dataset.page || 'default');
        if (localStorage.getItem(pageKey) === '1') infoBar.classList.add('hidden');
        infoClose.addEventListener('click', () => {
            infoBar.classList.add('hidden');
            localStorage.setItem(pageKey, '1');
        });
        // راهنمای دوباره‌دستی از طریق منو: کلید میان‌بر «؟»
        document.addEventListener('keydown', (e) => {
            if (e.key === '?' && e.shiftKey && infoBar.classList.contains('hidden')) {
                infoBar.classList.remove('hidden');
                localStorage.removeItem(pageKey);
            }
        });
    }

    // ---------- Datepicker شمسی (بند 09.11) ----------
    document.querySelectorAll('input[data-pdatepicker]').forEach((input) => {
        try {
            $(input).pDatepicker({
                format: 'YYYY/MM/DD',
                observer: true,
                autoClose: true,
                initialValue: false, // TASK 01: فیلد تاریخِ بدون مقدار نباید به‌صورت پیش‌فرض با «امروز» پر شود؛ فقط مقدار موجود پارس شود
                // مقدار input شمسی است («1405-09-25»)؛ بدون این گزینه کتابخانه آن را
                // میلادی پارس کرده و به شمسی ۷۸۴ بازنویسی می‌کند (باگ تاریخ حضور).
                initialValueType: 'persian',
                // ارقام input لاتین بماند تا سمت سرور قابل پارس باشد.
                persianDigit: false,
            });
        } catch (e) {
            console.warn('datepicker init failed', e);
        }
    });

    // ---------- جلوگیری از ارسال مجدد فرم (بند 09.09) ----------
    document.querySelectorAll('form[method="post"]').forEach((form) => {
        form.addEventListener('submit', () => {
            form.querySelectorAll('button[type="submit"], input[type="submit"]').forEach((btn) => {
                btn.disabled = true;
                setTimeout(() => { btn.disabled = false; }, 4000);
            });
        });
    });

    // ---------- Phase 6.2 §2: «سال نمایشی» انتخاب‌شده توسط کاربر ----------
    // انتخاب سال در کوکی (با دامنه path=/ و مدت یک‌ساله) ذخیره می‌شود تا در درخواست‌های بعدی و
    // پس از Refresh حفظ شود؛ کاربر در همان صفحه می‌ماند (reload، بدون تغییر سال فعال مدرسه).
    window.sySetDisplayYear = function (value) {
        if (!value) return;
        document.cookie = 'sy-display-year=' + encodeURIComponent(value) + ';path=/;max-age=31536000;samesite=lax';
        window.location.reload();
    };

    // ---------- هشدار تغییرات ذخیره‌نشده (بند 09.10) ----------
    document.querySelectorAll('form[data-dirty-guard]').forEach((form) => {
        let dirty = false;
        form.addEventListener('input', () => { dirty = true; });
        form.addEventListener('submit', () => { dirty = false; });
        window.addEventListener('beforeunload', (e) => {
            if (dirty) {
                e.preventDefault();
                e.returnValue = '';
            }
        });
    });
})();