// ویجت تصویر دانش‌آموز/کارمند — Phase 3.1
// انتخاب، Drag & Drop، پیش‌نمایش، برش (Crop)، نسبت تصویر، چرخش،
// ذخیرهٔ base64 در فیلد پنهان (سرور: پردازش امن + Thumbnail + حذف Metadata).
(function () {
    'use strict';

    function init(options) {
        var root = document.getElementById(options.containerId);
        if (!root) return;
        var hidden = document.getElementById(options.hiddenInputId);
        var removeInput = options.removeInputId ? document.getElementById(options.removeInputId) : null;
        var dropzone = root.querySelector('[data-pw-drop]');
        var fileInput = root.querySelector('[data-pw-file]');
        var previewWrap = root.querySelector('[data-pw-preview]');
        var img = root.querySelector('[data-pw-img]');
        var rotateL = root.querySelector('[data-pw-rotl]');
        var rotateR = root.querySelector('[data-pw-rotr]');
        var aspectSel = root.querySelector('[data-pw-aspect]');
        var applyBtn = root.querySelector('[data-pw-apply]');
        var removeBtn = root.querySelector('[data-pw-remove]');
        var statusEl = root.querySelector('[data-pw-status]');
        var MAX_BYTES = 4 * 1024 * 1024;

        var sourceImage = null;
        var rotation = 0;

        function setStatus(text, isError) {
            if (!statusEl) return;
            statusEl.textContent = text || '';
            statusEl.className = 'small pw-status ' + (isError ? 'text-danger' : 'text-muted');
        }

        function loadFile(file) {
            if (!file) return;
            if (!/^image\/(jpeg|png|webp)$/i.test(file.type) && !/\.(jpg|jpeg|png|webp)$/i.test(file.name)) {
                setStatus('فقط JPEG، PNG و WebP مجاز است (نوع واقعی سمت سرور نیز بررسی می‌شود).', true);
                return;
            }
            if (file.size > MAX_BYTES) {
                setStatus('حجم تصویر بیش از ۴ مگابایت است.', true);
                return;
            }
            var reader = new FileReader();
            reader.onload = function () {
                var im = new Image();
                im.onload = function () {
                    sourceImage = im;
                    rotation = 0;
                    if (hidden) hidden.value = '';
                    showSourcePreview();
                    setStatus('تصویر بارگذاری شد — با «اعمال تصویر» نهایی کنید.');
                };
                im.onerror = function () { setStatus('تصویر معتبر نیست یا خراب است.', true); };
                im.src = reader.result;
            };
            reader.onerror = function () { setStatus('خواندن فایل ممکن نبود.', true); };
            reader.readAsDataURL(file);
        }

        function showSourcePreview() {
            if (!img || !sourceImage) return;
            img.src = sourceImage.src;
            img.style.transform = 'rotate(' + rotation + 'deg)';
            if (previewWrap) previewWrap.classList.remove('d-none');
        }
        // برش مرکزی با نسبت انتخابی + چرخش → خروجی JPEG (حداکثر ۸۰۰px)
        function applyCrop() {
            if (!sourceImage) { setStatus('ابتدا یک تصویر انتخاب کنید.', true); return; }
            var aspect = aspectSel ? aspectSel.value : '1:1';
            var sw = sourceImage.naturalWidth, sh = sourceImage.naturalHeight;
            var ratio = aspect === '3:4' ? 0.75 : aspect === '4:3' ? 1.3333 : 1;
            var cw, ch;
            if (sw / sh > ratio) { ch = sh; cw = Math.round(sh * ratio); }
            else { cw = sw; ch = Math.round(sw / ratio); }
            var sx = Math.round((sw - cw) / 2), sy = Math.round((sh - ch) / 2);

            var outW = Math.min(cw, 800);
            var outH = Math.max(1, Math.round(outW / ratio));
            var canvas = document.createElement('canvas');
            canvas.width = outW;
            canvas.height = outH;
            var ctx = canvas.getContext('2d');
            ctx.imageSmoothingQuality = 'high';
            ctx.translate(outW / 2, outH / 2);
            ctx.rotate(rotation * Math.PI / 180);
            var drawW = (rotation === 90 || rotation === 270) ? outH : outW;
            var drawH = (rotation === 90 || rotation === 270) ? outW : outH;
            ctx.drawImage(sourceImage, sx, sy, cw, ch, -drawW / 2, -drawH / 2, drawW, drawH);
            var dataUrl = canvas.toDataURL('image/jpeg', 0.85);
            if (hidden) hidden.value = dataUrl;
            if (img) { img.src = dataUrl; img.style.transform = ''; }
            setStatus('تصویر آمادهٔ ارسال است (~' + Math.round(dataUrl.length * 0.75 / 1024) + ' کیلوبایت) — با «ذخیره» ثبت شود.');
        }

        function bind() {
            if (dropzone) {
                dropzone.addEventListener('click', function () { if (fileInput) fileInput.click(); });
                dropzone.addEventListener('dragover', function (e) { e.preventDefault(); dropzone.classList.add('pw-dragover'); });
                dropzone.addEventListener('dragleave', function () { dropzone.classList.remove('pw-dragover'); });
                dropzone.addEventListener('drop', function (e) {
                    e.preventDefault();
                    dropzone.classList.remove('pw-dragover');
                    if (e.dataTransfer && e.dataTransfer.files && e.dataTransfer.files.length > 0) loadFile(e.dataTransfer.files[0]);
                });
            }
            if (fileInput) fileInput.addEventListener('change', function () {
                if (fileInput.files && fileInput.files.length > 0) loadFile(fileInput.files[0]);
            });
            if (rotateL) rotateL.addEventListener('click', function () { if (!sourceImage) return; rotation = (rotation + 270) % 360; showSourcePreview(); });
            if (rotateR) rotateR.addEventListener('click', function () { if (!sourceImage) return; rotation = (rotation + 90) % 360; showSourcePreview(); });
            if (applyBtn) applyBtn.addEventListener('click', applyCrop);
            if (removeBtn) removeBtn.addEventListener('click', function () {
                if (!confirm('آیا از حذف تصویر مطمئن هستید؟ (با «ذخیره» غیرقابل بازگشت می‌شود)')) return;
                if (removeInput) removeInput.value = 'true';
                if (hidden) hidden.value = '';
                sourceImage = null;
                if (img) img.src = '/images/default-avatar.svg';
                if (previewWrap) previewWrap.classList.remove('d-none');
                setStatus('تصویر با «ذخیره» حذف خواهد شد.');
            });
        }

        // تصویر فعلی (حالت ویرایش)
        if (options.currentPhotoUrl && img) {
            img.src = options.currentPhotoUrl;
            if (previewWrap) previewWrap.classList.remove('d-none');
            if (removeBtn) removeBtn.classList.remove('d-none');
        }
        bind();
    }

    window.SchoolYarPhotoWidget = { init: init };
})();