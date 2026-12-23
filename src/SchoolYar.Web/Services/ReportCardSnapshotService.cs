using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Web.Services;

/// <summary>نهایی‌سازی کارنامهٔ رسمی و نگهداری نسخه‌های تاریخی (OR-06 TASK 07).</summary>
public interface IReportCardSnapshotService
{
    /// <summary>صدور (یا صدور مجدد با دلیل) نسخهٔ نهایی کارنامه و بایگانی نسخهٔ قبلی.</summary>
    Task<ReportCardSnapshot> FinalizeAsync(Guid schoolId, Guid studentId, Guid? yearId, string? reasonFa,
        string issuedByUserId, string issuedByNameFa, CancellationToken ct = default);

    /// <summary>فهرست نسخه‌های کارنامهٔ یک دانش‌آموز (نمایش جدیدترین ابتدا).</summary>
    Task<List<ReportCardSnapshot>> ListAsync(Guid studentId, Guid? yearId, CancellationToken ct = default);

    Task<ReportCardSnapshot?> GetAsync(Guid snapshotId, CancellationToken ct = default);

    Task<ReportCardSnapshot?> GetFinalAsync(Guid studentId, Guid? yearId, CancellationToken ct = default);

    List<ReportCardSnapshotRow> ReadRows(ReportCardSnapshot snapshot);
}

public sealed class ReportCardSnapshotService(
    SchoolYarDbContext db,
    IAcademicEvaluationService evaluation,
    IAuditService audit) : IReportCardSnapshotService
{
    public async Task<ReportCardSnapshot> FinalizeAsync(Guid schoolId, Guid studentId, Guid? yearId, string? reasonFa,
        string issuedByUserId, string issuedByNameFa, CancellationToken ct = default)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom)
            .FirstOrDefaultAsync(s => s.Id == studentId && s.SchoolId == schoolId && !s.IsDeleted, ct)
            ?? throw new InvalidOperationException("دانش‌آموز یافت نشد.");

        var eval = await evaluation.EvaluateAsync(studentId, schoolId, yearId, ct);

        var rows = eval.Subjects.Select(s => new ReportCardSnapshotRow(
            s.Subject,
            (decimal)Math.Round(s.Average, 2),
            eval.SubjectCoefficients.GetValueOrDefault(s.Subject, 1m),
            s.ExamCount,
            s.Description,
            s.Passed)).ToList();

        var existing = await db.ReportCardSnapshots.IgnoreQueryFilters()
            .Where(x => x.SchoolId == schoolId && x.StudentId == studentId
                        && x.AcademicYearId == eval.YearId && !x.IsDeleted)
            .ToListAsync(ct);

        var currentFinal = existing.FirstOrDefault(x => x.Status == ReportCardSnapshotStatus.Final);
        var version = ReportCardSnapshotRules.NextVersion(existing);

        if (currentFinal is not null)
        {
            currentFinal.Status = ReportCardSnapshotStatus.Superseded;
            currentFinal.UpdatedAt = DateTime.UtcNow;
        }

        var snap = new ReportCardSnapshot
        {
            SchoolId = schoolId,
            StudentId = studentId,
            AcademicYearId = eval.YearId,
            AcademicYearTitle = eval.YearTitle ?? "—",
            StudentName = student.FirstName + " " + student.LastName,
            FileNumber = student.FileNumber,
            ClassName = student.Classroom?.Name,
            GradeLevel = student.Classroom?.GradeLevel ?? 0,
            Version = version,
            Status = ReportCardSnapshotStatus.Final,
            Gpa = eval.Gpa is double g ? (decimal)Math.Round(g, 2) : null,
            WeightedGpa = eval.WeightedGpa is double wg ? (decimal)Math.Round(wg, 2) : null,
            Rank = eval.Rank,
            ClassSize = eval.ClassSize,
            PayloadJson = JsonSerializer.Serialize(rows),
            PolicyNoteFa = "معدل ساده: میانگین معدل دروس؛ معدل وزنی: میانگین وزنی بر اساس ضریب هر درس؛ نمرات پیش‌نویس در محاسبه لحاظ نمی‌شوند.",
            IssuedByUserId = issuedByUserId,
            IssuedByNameFa = issuedByNameFa,
            IssuedAtUtc = DateTime.UtcNow,
            CorrectionReasonFa = string.IsNullOrWhiteSpace(reasonFa) ? null : reasonFa.Trim(),
            SupersedesSnapshotId = currentFinal?.Id,
        };

        db.ReportCardSnapshots.Add(snap);
        await db.SaveChangesAsync(ct);

        await audit.LogAsync(nameof(ReportCardSnapshot), snap.Id.ToString(), AuditAction.Create,
            summaryFa: $"کارنامهٔ رسمی «{snap.StudentName}» (نسخهٔ {snap.Version} — {ReportCardSnapshotRules.StatusFa(snap.Status)}) برای سال {snap.AcademicYearTitle} نهایی شد."
                       + (snap.CorrectionReasonFa is null ? "" : $" دلیل: {snap.CorrectionReasonFa}"));

        return snap;
    }

    public async Task<List<ReportCardSnapshot>> ListAsync(Guid studentId, Guid? yearId, CancellationToken ct = default)
    {
        var q = db.ReportCardSnapshots.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.StudentId == studentId && !x.IsDeleted);
        if (yearId is Guid y) q = q.Where(x => x.AcademicYearId == y);
        return await q.OrderByDescending(x => x.Version).ToListAsync(ct);
    }

    public async Task<ReportCardSnapshot?> GetAsync(Guid snapshotId, CancellationToken ct = default)
        => await db.ReportCardSnapshots.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == snapshotId && !x.IsDeleted, ct);

    public async Task<ReportCardSnapshot?> GetFinalAsync(Guid studentId, Guid? yearId, CancellationToken ct = default)
    {
        var q = db.ReportCardSnapshots.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.StudentId == studentId && !x.IsDeleted && x.Status == ReportCardSnapshotStatus.Final);
        if (yearId is Guid y) q = q.Where(x => x.AcademicYearId == y);
        return await q.OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
    }

    public List<ReportCardSnapshotRow> ReadRows(ReportCardSnapshot snapshot)
    {
        try
        {
            return JsonSerializer.Deserialize<List<ReportCardSnapshotRow>>(snapshot.PayloadJson) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
