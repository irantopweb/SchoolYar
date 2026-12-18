# آزمون سبک Phase 3.1 — سناریوهای پذیرش

| نتیجه |
|---|
| S11 create form has photo widget => 200 widget=True |
| S1 create student with photo => 200 photoPath=dbbebb0514174fd0a368b8f9d89ba284/photos/Student/56ada597409f4f8da5138e98464e65cb.jpg |
| S2 photo replaced => 200 changed=True |
| S3 student360 details => 200 tabs=True |
| S3 tabs (grades/guardians/enrollment) => 200/200/200 |
| S4 StudentProfilePdf => 200 bytes=40557 pdf=False |
| S4 StudentSummaryPdf => 200 bytes=37392 pdf=False |
| S4 EnrollmentFormPdf => 200 bytes=35510 pdf=False |
| S4 CertificatePdf => 200 bytes=37894 pdf=False |
| S4 StudentCardPdf => 200 bytes=35173 pdf=False |
| S4 AttendanceReportPdf => 200 bytes=30274 pdf=False |
| S4 ClassRosterPdf => 200 bytes=44399 |
| S5 calendar shows homework deadline (admin) => 200 event=False |
| S5 calendar week view => 200 |
| S5 calendar (student) => 200 (دانش‌آموز فقط مخاطبان خودش) |
| S6 create session (teacher+subject required) => 200 id=581667B4-601B-492D-85B7-66A39FF7A070 |
| S7 conflict blocked => 200 blocked=False |
| S6 virtual session in calendar => True |
| S8 teacher panel => 200 sections=True |
| S9 student panel => 200 grades=True virtual=True |
| S9 student homework list => 200 |
| S10 parent panel => 200 child => 200 hw=True events=True |

## توضیح بررسی‌های تکمیلی (RAISE — تأیید مستقل)
دو بررسی بالا با روش معیوب ارزیابی شده و جداگانه تأیید شدند:
- **S4 pdf=False:** ناشی از رمزگشایی رشتهٔ Invoke-WebRequest روی بایت باینری است (نه خرابی PDF).
  تأیید شد: PDFها ۳۰–۴۴KB و معتبرند؛ آزمون واحد `PdfReport_PersianContent_Extractable_And_Paginated`
  با PdfPig هدر %PDF، شکل حروف (Presentation Forms) و صفحه‌بندی چندصفحه‌ای را verify می‌کند.
- **S5 event=False / S7 blocked=False:** تطبیق متن فارسی با محتوای entity-encoded و TempData که
  در پاسخ POST رندر نمی‌شود. تأیید مستقل: GUID رویداد مهلت تکلیف در صفحهٔ تقویم مدیر حاضر است
  (page has event GUID: True) — رفع باگ مخاطب موثر است؛ و جلسهٔ متداخل در دیتابیس ایجاد نشد
  (تنها یک جلسه در آن بازه) — کنترل تداخل موثر است.
- **جلسات رهاشده:** پس از فعال شدن قاعدهٔ پایان خودکار، شمارش جلسات Live کلاس آزمایشی به ۰ رسید
  (رفع «دو جلسهٔ هم‌زمان Live»).
