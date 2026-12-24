using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Web.Services;

/// <summary>
/// OR-07.2.3 TASK 04: سازندهٔ محتوای «صورت‌جلسهٔ جلسهٔ والد–معلم» برای PDF/چاپ با <see cref="IPdfReportService"/>.
/// یک نقطهٔ مشترک به‌ازای هر دو نسخه (عمومی خانواده / داخلی مدرسه) تا تفکیک محرمانگی در یک جا کنترل شود.
/// نسخهٔ عمومی هرگز یادداشت محرمانه، یادداشت داخلی یا سوابق اصلاحات را شامل نمی‌شود.
/// </summary>
public static class MeetingMinutesReportBuilder
{
    public static PersianReportInput Build(
        ReportSchoolHeader school,
        ParentMeetingRequest m,
        IReadOnlyList<MeetingFollowUpAction> actions,
        bool internalVersion,
        string? requesterDisplayFa = null)
    {
        var nowUtc = DateTime.UtcNow;
        var sections = new List<ReportSection>();

        // اطلاعات پایه
        var baseLines = new List<string>
        {
            $"دانش‌آموز: {m.Student?.FirstName} {m.Student?.LastName} — کلاس: {m.Student?.Classroom?.Name ?? "—"}",
            $"معلم: {(m.TeacherStaff is null ? "—" : m.TeacherStaff.FirstName + " " + m.TeacherStaff.LastName)}",
            $"نوع برگزاری: {ParentMeetingRequest.ModeFa(m.Mode)} — وضعیت: {ParentMeetingRequest.ToFa(m.Status)}",
            $"وضعیت کامل بودن: {ParentMeetingCompletenessRules.ToFa(ParentMeetingCompletenessRules.Classify(m, nowUtc, actions))}",
            m.ActualStartUtc is DateTime actS && m.ActualEndUtc is DateTime actE
                ? $"زمان واقعی برگزاری: {PersianDateHelper.ToJalaliDateTimeString(actS)} تا {PersianDateHelper.ToJalaliDateTimeString(actE)}"
                : (m.ScheduledStartUtc is DateTime sch
                    ? $"زمان برنامه‌ریزی‌شده: {PersianDateHelper.ToJalaliDateTimeString(sch)} — زمان واقعی ثبت نشده است"
                    : "زمان برگزاری ثبت نشده است"),
            $"حضور: معلم {ParentMeetingRequest.AttendanceFa(m.TeacherAttendance)} | والد {ParentMeetingRequest.AttendanceFa(m.ParentAttendance)} | دانش‌آموز {ParentMeetingRequest.AttendanceFa(m.StudentAttendance)}",
        };
        sections.Add(new ReportSection("مشخصات جلسه", baseLines));

        if (!string.IsNullOrWhiteSpace(m.OutcomeFa))
            sections.Add(new ReportSection("نتیجه و صورت‌جلسه", new List<string> { m.OutcomeFa! }));
        if (!string.IsNullOrWhiteSpace(m.MinutesTopicsFa))
            sections.Add(new ReportSection("موضوعات مطرح‌شده", new List<string> { m.MinutesTopicsFa! }));
        if (!string.IsNullOrWhiteSpace(m.MinutesIssuesFa))
            sections.Add(new ReportSection("مسائل شناسایی‌شده", new List<string> { m.MinutesIssuesFa! }));
        if (!string.IsNullOrWhiteSpace(m.MinutesDecisionsFa))
            sections.Add(new ReportSection("مصوبات و تصمیمات", new List<string> { m.MinutesDecisionsFa! }));
        if (!string.IsNullOrWhiteSpace(m.MinutesSuggestionsFa))
            sections.Add(new ReportSection("پیشنهادهای معلم", new List<string> { m.MinutesSuggestionsFa! }));
        if (!string.IsNullOrWhiteSpace(m.MinutesAgreementsFa))
            sections.Add(new ReportSection("توافقات مدرسه و خانواده", new List<string> { m.MinutesAgreementsFa! }));
        if (!string.IsNullOrWhiteSpace(m.SharedSummaryFa))
            sections.Add(new ReportSection("خلاصهٔ قابل انتشار خانواده", new List<string> { m.SharedSummaryFa! }));

        // OR-07.2.3 TASK 04: تفکیک محرمانگی در خود تولید سند (نه فقط در UI)
        if (internalVersion)
        {
            if (!string.IsNullOrWhiteSpace(m.InternalNoteFa))
                sections.Add(new ReportSection("یادداشت محرمانهٔ مدرسه (داخلی)", new List<string> { m.InternalNoteFa! }));
            if (!string.IsNullOrWhiteSpace(m.ResponseNote))
                sections.Add(new ReportSection("یادداشت ثبت‌کننده / پاسخ", new List<string> { m.ResponseNote! }));
            sections.Add(new ReportSection("مشخصات ثبت", new List<string>
            {
                $"ثبت‌کننده: {requesterDisplayFa ?? "—"}",
            }));
        }

        // جدول مصوبات (اقدامات پیگیری)
        ReportTable? table = null;
        if (actions.Count > 0)
        {
            var rows = actions.Where(a => !a.IsDeleted).Select(a => new[]
            {
                a.TitleFa,
                MeetingFollowUpAction.OwnerKindFa(a.OwnerKind),
                a.DueAtUtc is DateTime dd ? PersianDateHelper.ToJalaliString(dd) : "—",
                MeetingFollowUpAction.ToFa(a.Status) + (a.IsOverdue(nowUtc) && !FollowUpWorkflow.IsFinal(a.Status) ? " (معوق)" : ""),
            }).ToList();
            table = new ReportTable(new[] { "مصوبه", "مسئول", "مهلت", "وضعیت اجرا" }, rows, new[] { 40f, 20f, 20f, 20f });
        }

        var notes = new List<string>
        {
            "این سند از سامانه‌یار تولید شده است.",
            internalVersion ? "نسخهٔ داخلی مدرسه — محرمانه." : "نسخهٔ قابل ارائه به خانواده.",
        };

        return new PersianReportInput(
            school,
            string.IsNullOrWhiteSpace(m.TitleFa) ? (m.ReasonFa ?? "صورت‌جلسهٔ جلسهٔ والد–معلم") : m.TitleFa!,
            $"شمارهٔ جلسه: {m.Id.ToString()[..8]} — تاریخ تولید: {PersianDateHelper.ToJalaliDateTimeString(nowUtc)}",
            new ReportDocumentStyle(Landscape: false, A5: false, DocumentNumber: m.Id.ToString()[..8], IssuedAtUtc: nowUtc),
            sections,
            table,
            null,
            "امضای معلم / مسئول مدرسه: .......................    امضای والدین: .......................",
            notes);
    }
}
