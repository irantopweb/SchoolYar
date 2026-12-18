# ۰۷ — چرخهٔ کار تکالیف

**وضعیت تکلیف:** Draft → Scheduled → Published → Closed → Archived (گارد `HomeworkRules.CanTransition`؛
بازگشایی Closed→Published مجاز است).

**وضعیت پاسخ دانش‌آموز:** NotSubmitted → Draft → Submitted/Late → UnderReview → Graded → PublishedResult
(و ReturnedForRevision برای درخواست اصلاح).

**قواعد:** تحویل فقط در Published/Closed؛ دیرهنگات در صورت `AllowLateSubmission`؛ ارسال مجدد فقط
در صورت `AllowResubmission` یا پس از درخواست اصلاح. نمره پیش‌نویس است تا «انتشار نتایج».
مهلت تکلیف خودکار در تقویم منعکس می‌شود (`ICalendarSyncService` با Dedupe `(Source=Homework, SourceId)`).