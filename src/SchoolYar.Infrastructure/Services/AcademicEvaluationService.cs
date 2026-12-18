using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Infrastructure.Services;

/// <summary>نتیجهٔ ارزیابی آموزشی یک دانش‌آموز (Phase 4 §4).</summary>
public sealed record AcademicEvaluationResult
{
    public List<SubjectReport> Subjects { get; init; } = [];
    /// <summary>معدل کل از ۲۰ — null یعنی «محاسبه نشده» (فقدان نمرهٔ معتبر)، نه صفر.</summary>
    public double? Gpa { get; init; }
    /// <summary>رتبه در کلاس — null یعنی «محاسبه نشده» (فقدان نمرهٔ معتبر).</summary>
    public int? Rank { get; init; }
    public int ClassSize { get; init; }
    public bool HasValidScores => Subjects.Count > 0;
    /// <summary>توضیح شفاف فارسی دربارهٔ فقدان نمره یا بستر سال تحصیلی.</summary>
    public string? ReasonFa { get; init; }
    public Guid? YearId { get; init; }
    public string? YearTitle { get; init; }
}

/// <summary>
/// سرویس مرکزی محاسبات آموزشی (Phase 4 §4): نمرات معتبر، تفکیک سال تحصیلی،
/// معدل درس/کل، رتبه، تشخیص نقص نمرات و تفاوت «صفر واقعی» با «فقدان نمره».
/// همهٔ صفحات (پرتال‌ها، کارنامه، PDF و گزارش‌ها) برای قواعد یکسان از این سرویس استفاده می‌کنند.
/// </summary>
public interface IAcademicEvaluationService
{
    Task<AcademicEvaluationResult> EvaluateAsync(
        Guid studentId, Guid schoolId, Guid? yearId = null, CancellationToken ct = default);
}

public class AcademicEvaluationService(SchoolYarDbContext db) : IAcademicEvaluationService
{
    public async Task<AcademicEvaluationResult> EvaluateAsync(
        Guid studentId, Guid schoolId, Guid? yearId = null, CancellationToken ct = default)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == studentId && !s.IsDeleted, ct);

        // ---------- تعیین سال تحصیلی هدف (پارامتر ← سال دانش‌آموز ← سال جاری) ----------
        var resolvedYearId = yearId ?? student?.AcademicYearId;
        if (resolvedYearId is null)
            resolvedYearId = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
                .Where(y => y.SchoolId == schoolId && y.IsCurrent && !y.IsDeleted)
                .Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);

        var year = resolvedYearId is Guid yid
            ? await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(y => y.Id == yid && !y.IsDeleted, ct)
            : null;

        // ---------- نمرات معتبر (حذف‌نشده، آزمون حذف‌نشده، در محدودهٔ سال) ----------
        var scoresQuery = db.Scores.IgnoreQueryFilters().AsNoTracking()
            .Where(sc => sc.SchoolId == schoolId && sc.StudentId == studentId && !sc.IsDeleted);
        if (resolvedYearId is Guid ry)
            scoresQuery = scoresQuery.Where(sc => !sc.Exam.IsDeleted && sc.Exam.AcademicYearId == ry);

        var raw = await scoresQuery
            .Select(sc => new ScoreEntry(sc.Exam.Subject, sc.ScoreValue, sc.Exam.MaxScore))
            .ToListAsync(ct);

        var subjects = ReportCardRules.BuildSubjectReports(raw);
        var gpa = ReportCardRules.OverallGpaOrNull(subjects);
        // ---------- شفاف‌سازی: اگر در سال هدف نمره نیست ولی در سال دیگر هست ----------
        string? reason = null;
        if (subjects.Count == 0)
        {
            var otherYears = await db.Scores.IgnoreQueryFilters().AsNoTracking()
                .Where(sc => sc.SchoolId == schoolId && sc.StudentId == studentId && !sc.IsDeleted && !sc.Exam.IsDeleted
                             && (resolvedYearId == null || sc.Exam.AcademicYearId != resolvedYearId))
                .Select(sc => sc.Exam.AcademicYearId)
                .Distinct().ToListAsync(ct);
            var otherYearTitles = new List<string>();
            foreach (var oy in otherYears.Where(o => o.HasValue).Select(o => o!.Value).Take(3))
            {
                var t = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
                    .Where(y => y.Id == oy).Select(y => y.Title).FirstOrDefaultAsync(ct);
                if (!string.IsNullOrWhiteSpace(t)) otherYearTitles.Add(t);
            }
            reason = otherYearTitles.Count > 0
                ? $"نمرهٔ معتبری در سال تحصیلی «{year?.Title ?? "—"}» ثبت نشده است؛ نمره‌های این دانش‌آموز در سال «{string.Join("»، «", otherYearTitles)}» است."
                : "برای این دانش‌آموز در این سال تحصیلی نمرهٔ معتبری ثبت نشده است (نمرهٔ صفر با فقدان نمره متفاوت است).";
        }

        // ---------- رتبه در کلاس: فقط بین دانش‌آموزان دارای نمرهٔ معتبر ----------
        int? rank = null;
        var classSize = 0;
        if (student?.ClassroomId is Guid cid)
        {
            var classmates = await db.Students.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == schoolId && s.ClassroomId == cid && s.Status == StudentStatus.Active && !s.IsDeleted)
                .Select(s => s.Id).ToListAsync(ct);
            classSize = classmates.Count;

            var classScoresQuery = db.Scores.IgnoreQueryFilters().AsNoTracking()
                .Where(sc => sc.SchoolId == schoolId && classmates.Contains(sc.StudentId) && !sc.IsDeleted && !sc.Exam.IsDeleted);
            if (resolvedYearId is Guid ry2)
                classScoresQuery = classScoresQuery.Where(sc => sc.Exam.AcademicYearId == ry2);
            var classRaw = await classScoresQuery
                .Select(sc => new { sc.StudentId, sc.Exam.Subject, sc.ScoreValue, sc.Exam.MaxScore })
                .ToListAsync(ct);
            var classGpas = classRaw.GroupBy(x => x.StudentId)
                .Select(g => ReportCardRules.OverallGpaOrNull(
                    ReportCardRules.BuildSubjectReports(g.Select(x => new ScoreEntry(x.Subject, x.ScoreValue, x.MaxScore)))))
                .ToList();
            rank = ReportCardRules.ComputeRankOrNull(gpa, classGpas);
        }

        return new AcademicEvaluationResult
        {
            Subjects = subjects,
            Gpa = gpa,
            Rank = rank,
            ClassSize = classSize,
            ReasonFa = reason,
            YearId = resolvedYearId,
            YearTitle = year?.Title,
        };
    }
}