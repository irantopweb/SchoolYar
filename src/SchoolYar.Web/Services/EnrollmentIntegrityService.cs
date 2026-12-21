using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Services;

/// <summary>
/// سرویس میز کار یکپارچگی ثبت‌نام و تخصیص کلاس (OR-05 فاز B).
/// تشخیص ناسازگاری از دادهٔ واقعی؛ اصلاح فقط با اقدام صریح مدیر، تراکنشی و Auditشده.
/// منبع معتبر کلاس جاری (B04): فیلدهای جاری Student (ClassroomId/AcademicYearId) «وضعیت فعلی» هستند
/// و StudentEnrollment تاریخچه را نگه می‌دارد؛ هر اصلاح، هر دو را هم‌زمان و اتمی همگام می‌کند.
/// </summary>
public interface IEnrollmentIntegrityService
{
    Task<IntegrityWorkbenchViewModel> GetWorkbenchAsync(Guid schoolId, Guid? yearId, int? grade, Guid? classroomId, IntegrityIssueKind? issue, string? search, CancellationToken ct = default);
    Task<(IntegrityRow Row, List<EnrollmentHistoryLine> History)> GetCaseAsync(Guid schoolId, Guid studentId, Guid? yearId, CancellationToken ct = default);
    Task<(List<string> PreviewLines, List<string> ValidationLines, bool Ok)> BuildPreviewAsync(Guid schoolId, Guid studentId, Guid yearId, string action, Guid? targetClassroomId, CancellationToken ct = default);
    Task<(bool Ok, string MessageFa)> ApplyCorrectionAsync(Guid schoolId, Guid studentId, Guid yearId, string action, Guid? targetClassroomId, string reason, Guid actorUserId, CancellationToken ct = default);
    /// <summary>هم‌گام‌سازی کنترل‌شدهٔ ثبت‌نام جاری با وضعیت فعلی دانش‌آموز (مسیرهای ویرایش اداری — B04).</summary>
    Task SyncCurrentEnrollmentAsync(Student student, Guid yearId, Guid? classroomId, string noteFa, CancellationToken ct = default);
}

public class EnrollmentIntegrityService(SchoolYarDbContext db, AdmissionCapacityService capacity, IAuditService audit) : IEnrollmentIntegrityService
{
    /// <summary>نشان ثابت سوابق اصلاح‌شدهٔ این میز کار («موارد اصلاح‌شده» در گزارش).</summary>
    public const string FixMarker = "[OR-05]";

    private sealed class StudentLite
    {
        public Guid Id { get; init; }
        public string FileNumber { get; init; } = string.Empty;
        public string FullName { get; init; } = string.Empty;
        public StudentStatus Status { get; init; }
        public Guid? ClassroomId { get; init; }
        public Guid? AcademicYearId { get; init; }
    }

    private sealed class ClassLite
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public int GradeLevel { get; init; }
        public Guid? AcademicYearId { get; init; }
    }

    private sealed class YearLite
    {
        public Guid Id { get; init; }
        public string Title { get; init; } = string.Empty;
        public bool IsCurrent { get; init; }
    }

    private sealed class EnrollLite
    {
        public Guid StudentId { get; init; }
        public Guid AcademicYearId { get; init; }
        public Guid? ClassroomId { get; init; }
        public int? GradeLevel { get; init; }
        public EnrollmentStatus Status { get; init; }
        public bool IsCurrent { get; init; }
        public DateTime EnrollmentDate { get; init; }
        public string? Notes { get; init; }
    }

    /// <summary>نتیجهٔ تحلیل خالص یک پرونده.</summary>
    private sealed record Analysis(IntegrityIssueKind Issue, string ReasonFa, bool AutoFixable, string SuggestionFa);

    private static string IssueFa(IntegrityIssueKind k) => k switch
    {
        IntegrityIssueKind.None => "ساختار سالم",
        IntegrityIssueKind.MissingCurrentEnrollment => "بدون ثبت‌نام سال جاری",
        IntegrityIssueKind.EnrollmentWithoutClass => "ثبت‌نام بدون کلاس",
        IntegrityIssueKind.YearMismatch => "مغایرت سال کلاس/ثبت‌نام",
        IntegrityIssueKind.GradeMismatch => "مغایرت پایه",
        IntegrityIssueKind.Duplicate => "رکورد تکراری",
        IntegrityIssueKind.NeedsDecision => "نیازمند تصمیم مدیر",
        _ => k.ToString(),
    };

    /// <summary>تحلیل خالص یک پرونده از دادهٔ واقعی — بدون Side Effect.</summary>
    private static Analysis Analyze(
        StudentLite s, IReadOnlyList<EnrollLite> allEnrolls,
        IReadOnlyDictionary<Guid, ClassLite> classById,
        Guid yearId, string yearTitle, string? studentYearTitle)
    {
        var yearEnrolls = allEnrolls.Where(e => e.AcademicYearId == yearId).ToList();
        var activeCurrent = yearEnrolls.Where(e => e.Status == EnrollmentStatus.Active && e.IsCurrent).ToList();

        // ۱) تکراری: بیش از یک ثبت‌نام فعال/جاری در سال هدف — همیشه نیازمند تصمیم مدیر
        if (activeCurrent.Count > 1)
            return new Analysis(IntegrityIssueKind.Duplicate,
                $"{activeCurrent.Count} رکورد ثبت‌نام فعال/جاری تکراری برای سال «{yearTitle}» یافت شد.",
                false, "رکوردها بدون تأیید مدیر ادغام/حذف نمی‌شوند؛ پروندهٔ ۳۶۰ را بررسی کنید.");

        // ۲) تخصیص کلاس دارد
        if (s.ClassroomId is Guid cid)
        {
            if (!classById.TryGetValue(cid, out var cls))
                return new Analysis(IntegrityIssueKind.NeedsDecision,
                    "کلاس تخصیص‌یافته در داده‌های معتبر یافت نشد (رکورد کلاس حذف یا نامعتبر است).",
                    false, "کلاس معتبر را در ویزارد انتخاب و با اقدام «انتخاب کلاس» اصلاح کنید.");

            if (activeCurrent.Count == 1)
            {
                var e = activeCurrent[0];
                // مغایرت سال: کلاسِ ثبت‌نام به سال دیگری تعلق دارد
                if (e.ClassroomId is Guid ecid && classById.TryGetValue(ecid, out var ecls)
                    && ecls.AcademicYearId is Guid ecy && ecy != yearId)
                    return new Analysis(IntegrityIssueKind.YearMismatch,
                        $"ثبت‌نام جاری به کلاس «{ecls.Name}» مربوط به سال دیگر اشاره دارد.",
                        false, "سال/کلاس صحیح را مدیر تعیین کند (اقدام «انتخاب کلاس»).");
                // مغایرت پایه
                if (e.GradeLevel is int gl && cls.GradeLevel != gl)
                    return new Analysis(IntegrityIssueKind.GradeMismatch,
                        $"پایهٔ ثبت‌نام ({gl}) با پایهٔ کلاس تخصیص‌یافته («{cls.Name}»، پایهٔ {cls.GradeLevel}) متفاوت است.",
                        true, "هم‌گام‌سازی با «تأیید ثبت‌نام سال جاری» (اصلاح فیلدهای ثبت‌نام مطابق کلاس).");
                return new Analysis(IntegrityIssueKind.None, "ثبت‌نام فعال/جاری مطابق کلاس و سال وجود دارد.", false, "—");
            }

            if (yearEnrolls.Count > 0)
                return new Analysis(IntegrityIssueKind.NeedsDecision,
                    "رکورد سال تحصیلی هدف وجود دارد اما فعال/جاری نیست (انتقال/انصراف یا نبود نشان جاری).",
                    false, "وضعیت واقعی را مدیر تعیین کند؛ تغییر خودکار انجام نمی‌شود.");

            // نبود ثبت‌نام سال جاری — شایع‌ترین ناسازگاری عملیاتی (۲۷ مورد)
            var staleNote = s.AcademicYearId is Guid sy && sy != yearId
                ? $" علاوه بر آن، سال مندرج در پرونده «{studentYearTitle ?? "—"}» است (نه سال «{yearTitle}»)."
                : string.Empty;
            var fixable = s.Status == StudentStatus.Active && cls.AcademicYearId == yearId;
            return new Analysis(IntegrityIssueKind.MissingCurrentEnrollment,
                $"دانش‌آموز به کلاس «{cls.Name}» (پایهٔ {cls.GradeLevel}) تخصیص یافته اما ثبت‌نام فعال/جاری برای سال «{yearTitle}» وجود ندارد.{staleNote}",
                fixable,
                fixable ? "تأیید ثبت‌نام سال جاری: ایجاد/هم‌گام‌سازی رکورد ثبت‌نام و تنظیم سال پرونده مطابق کلاس."
                        : "پرونده باید توسط مدیر بررسی شود (کلاس یا سال تخصیص نامعتبر است).");
        }

        // ۳) بدون تخصیص کلاس
        if (activeCurrent.Count == 1 && activeCurrent[0].ClassroomId is null)
            return new Analysis(IntegrityIssueKind.EnrollmentWithoutClass,
                "ثبت‌نام فعال/جاری سال جاری وجود دارد ولی کلاس آن خالی است.",
                false, "کلاس معتبر را با اقدام «انتخاب کلاس» تخصیص دهید.");
        if (s.Status == StudentStatus.Active)
            return new Analysis(IntegrityIssueKind.NeedsDecision,
                "دانش‌آموز فعال است اما هیچ کلاسی تخصیص نیافته است.",
                false, "کلاس مقصد را مدیر تعیین کند.");
        return new Analysis(IntegrityIssueKind.None, "خارج از جمعیت هدف (غیرفعال).", false, "—");
    }
    public async Task<IntegrityWorkbenchViewModel> GetWorkbenchAsync(
        Guid schoolId, Guid? yearId, int? grade, Guid? classroomId, IntegrityIssueKind? issue, string? search, CancellationToken ct = default)
    {
        var model = new IntegrityWorkbenchViewModel { SelectedYearId = yearId, SelectedGrade = grade, SelectedClassroomId = classroomId, SelectedIssue = issue, Search = search };

        var years = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.SchoolId == schoolId && !y.IsDeleted)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent }).ToListAsync(ct);
        var yearLites = years.Select(y => new YearLite { Id = y.Id, Title = y.Title, IsCurrent = y.IsCurrent }).ToList();
        var currentYear = yearLites.FirstOrDefault(y => y.IsCurrent);
        var targetYearOpt = yearId ?? currentYear?.Id;
        if (targetYearOpt is null) return model; // بدون سال تحصیلی معتبر — میز کار خالی
        Guid targetYearId = targetYearOpt.Value;
        var targetYear = yearLites.First(y => y.Id == targetYearId);
        model.TargetYearTitle = targetYear.Title;
        model.YearOptions = yearLites.Select(y => new FilterOptionEx { Id = y.Id, Title = y.Title, Selected = y.Id == targetYearId }).ToList();

        // همهٔ کلاس‌های مدرسه (همهٔ سال‌ها — برای تشخیص مغایرت سال/پایه)
        var classRows = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == schoolId && !c.IsDeleted)
            .Select(c => new { c.Id, c.Name, c.GradeLevel, c.AcademicYearId }).ToListAsync(ct);
        var classById = classRows.ToDictionary(c => c.Id,
            c => new ClassLite { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel, AcademicYearId = c.AcademicYearId });
        var yearClassroomIds = classRows.Where(c => c.AcademicYearId == targetYearId).Select(c => c.Id).ToList();
        model.ClassroomOptions = classRows.Where(c => c.AcademicYearId == targetYearId)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new FilterOptionEx { Id = c.Id, Title = c.Name + " (پایه " + c.GradeLevel + ")", Selected = c.Id == classroomId, GradeLevel = c.GradeLevel }).ToList();
        model.Grades = classRows.Where(c => c.AcademicYearId == targetYearId).Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToList();

        // جمعیت هدف: متصل به کلاس‌های سال هدف ∪ دارندگان ثبت‌نام سال هدف
        var students = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == schoolId && !s.IsDeleted
                        && ((s.ClassroomId != null && yearClassroomIds.Contains(s.ClassroomId.Value))
                            || db.StudentEnrollments.IgnoreQueryFilters().Any(e => e.StudentId == s.Id && e.AcademicYearId == targetYearId && !e.IsDeleted)))
            .OrderBy(s => s.FileNumber)
            .Select(s => new { s.Id, s.FileNumber, s.FirstName, s.LastName, s.Status, s.ClassroomId, s.AcademicYearId })
            .ToListAsync(ct);
        var studentIds = students.Select(s => s.Id).ToList();
        var studentLites = students.Select(s => new StudentLite
        {
            Id = s.Id, FileNumber = s.FileNumber, FullName = s.FirstName + " " + s.LastName,
            Status = s.Status, ClassroomId = s.ClassroomId, AcademicYearId = s.AcademicYearId,
        }).ToList();

        var enrollRows = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .Where(e => studentIds.Contains(e.StudentId) && !e.IsDeleted)
            .Select(e => new { e.StudentId, e.AcademicYearId, e.ClassroomId, e.GradeLevel, e.Status, e.IsCurrent, e.EnrollmentDate, e.Notes })
            .ToListAsync(ct);
        var enrollByStudent = enrollRows.GroupBy(e => e.StudentId).ToDictionary(g => g.Key,
            g => g.Select(e => new EnrollLite
            {
                StudentId = e.StudentId, AcademicYearId = e.AcademicYearId, ClassroomId = e.ClassroomId,
                GradeLevel = e.GradeLevel, Status = e.Status, IsCurrent = e.IsCurrent, EnrollmentDate = e.EnrollmentDate, Notes = e.Notes,
            }).ToList());
        var yearTitleById = yearLites.ToDictionary(y => y.Id, y => y.Title);

        // ===== شاخص‌های گزارش مدیریتی (B05) — کل جمعیت سال هدف، مستقل از فیلترهای جزئی =====
        foreach (var s in studentLites)
        {
            var enrolls = enrollByStudent.GetValueOrDefault(s.Id, []);
            var st = s.AcademicYearId is Guid sy ? yearTitleById.GetValueOrDefault(sy) : null;
            var a = Analyze(s, enrolls, classById, targetYearId, targetYear.Title, st);
            switch (a.Issue)
            {
                case IntegrityIssueKind.None: model.ValidEnrollmentCount++; break;
                case IntegrityIssueKind.MissingCurrentEnrollment: model.WithoutCurrentEnrollmentCount++; break;
                case IntegrityIssueKind.EnrollmentWithoutClass: model.EnrollmentWithoutClassCount++; break;
                case IntegrityIssueKind.YearMismatch: model.YearMismatchCount++; break;
                case IntegrityIssueKind.GradeMismatch: model.GradeMismatchCount++; break;
                case IntegrityIssueKind.Duplicate: model.DuplicateCount++; break;
                case IntegrityIssueKind.NeedsDecision: model.NeedsDecisionCount++; break;
            }
        }
        model.TotalAssigned = studentLites.Count;
        model.FixedCount = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(e => e.SchoolId == schoolId && !e.IsDeleted && e.Notes != null && e.Notes.Contains(FixMarker), ct);

        // ===== ردیف‌های نمایشی با اعمال فیلترها =====
        foreach (var s in studentLites)
        {
            var enrolls = enrollByStudent.GetValueOrDefault(s.Id, []);
            var st = s.AcademicYearId is Guid sy2 ? yearTitleById.GetValueOrDefault(sy2) : null;
            var an = Analyze(s, enrolls, classById, targetYearId, targetYear.Title, st);
            ClassLite? cls = s.ClassroomId is Guid cid2 ? classById.GetValueOrDefault(cid2) : null;
            var row = new IntegrityRow
            {
                StudentId = s.Id, FileNumber = s.FileNumber, FullName = s.FullName,
                Status = (int)s.Status, StatusFa = StudentStatusFa(s.Status),
                ClassroomId = s.ClassroomId, ClassName = cls?.Name, ClassroomGrade = cls?.GradeLevel,
                ClassroomYearId = cls?.AcademicYearId,
                ClassroomYearTitle = cls?.AcademicYearId is Guid cy ? yearTitleById.GetValueOrDefault(cy) : null,
                StudentYearId = s.AcademicYearId, StudentYearTitle = st,
                TargetYearId = targetYearId, TargetYearTitle = targetYear.Title,
                Issue = an.Issue, IssueFa = IssueFa(an.Issue), ReasonFa = an.ReasonFa,
                SuggestionFa = an.SuggestionFa, AutoFixable = an.AutoFixable,
                EnrollmentCount = enrolls.Count,
                EnrollmentSummaryFa = enrolls.Count == 0 ? null : string.Join(" | ", enrolls
                    .OrderByDescending(e => e.AcademicYearId).Take(3)
                    .Select(e => $"{yearTitleById.GetValueOrDefault(e.AcademicYearId, "—")} — {(e.ClassroomId is Guid ec ? classById.GetValueOrDefault(ec)?.Name ?? "بدون کلاس" : "بدون کلاس")}{(e.IsCurrent ? " (جاری)" : "")}")),
                PreviouslyFixed = enrolls.Any(e => e.Notes != null && e.Notes.Contains(FixMarker)),
            };
            (row.SeverityFa, row.SeverityClass) = an.Issue switch
            {
                IntegrityIssueKind.None => ("—", "text-success"),
                IntegrityIssueKind.YearMismatch or IntegrityIssueKind.GradeMismatch => ("متوسط", "text-warning"),
                _ => ("بالا", "text-danger"),
            };
            if (grade is int g && row.ClassroomGrade != g) continue;
            if (classroomId is Guid cf && row.ClassroomId != cf) continue;
            if (issue is IntegrityIssueKind ik && row.Issue != ik) continue;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                if (!row.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) && !row.FileNumber.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            }
            model.Rows.Add(row);
        }
        return model;
    }

    private static string StudentStatusFa(StudentStatus st) => st switch
    {
        StudentStatus.Pending => "در انتظار پذیرش",
        StudentStatus.Active => "مشغول به تحصیل",
        StudentStatus.Transferred => "منتقل‌شده",
        StudentStatus.Graduated => "فارغ‌التحصیل",
        StudentStatus.Withdrawn => "انصراف",
        _ => st.ToString(),
    };
    public async Task<(IntegrityRow Row, List<EnrollmentHistoryLine> History)> GetCaseAsync(
        Guid schoolId, Guid studentId, Guid? yearId, CancellationToken ct = default)
    {
        var sRaw = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == studentId && x.SchoolId == schoolId && !x.IsDeleted, ct);
        if (sRaw is null) return (null!, []);

        var years = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.SchoolId == schoolId && !y.IsDeleted)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent }).ToListAsync(ct);
        var yearLites = years.Select(y => new YearLite { Id = y.Id, Title = y.Title, IsCurrent = y.IsCurrent }).ToList();
        var targetYearOpt = yearId ?? yearLites.FirstOrDefault(y => y.IsCurrent)?.Id;
        if (targetYearOpt is null) return (null!, []);
        Guid targetYearId = targetYearOpt.Value;
        var targetYear = yearLites.First(y => y.Id == targetYearId);
        var yearTitleById = yearLites.ToDictionary(y => y.Id, y => y.Title);

        var classRows = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == schoolId && !c.IsDeleted)
            .Select(c => new { c.Id, c.Name, c.GradeLevel, c.AcademicYearId }).ToListAsync(ct);
        var classById = classRows.ToDictionary(c => c.Id,
            c => new ClassLite { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel, AcademicYearId = c.AcademicYearId });

        var enrollRows = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.StudentId == studentId && !e.IsDeleted)
            .OrderByDescending(e => e.EnrollmentDate)
            .Select(e => new { e.StudentId, e.AcademicYearId, e.ClassroomId, e.GradeLevel, e.Status, e.IsCurrent, e.EnrollmentDate, e.Notes })
            .ToListAsync(ct);
        var enrolls = enrollRows.Select(e => new EnrollLite
        {
            StudentId = e.StudentId, AcademicYearId = e.AcademicYearId, ClassroomId = e.ClassroomId,
            GradeLevel = e.GradeLevel, Status = e.Status, IsCurrent = e.IsCurrent, EnrollmentDate = e.EnrollmentDate, Notes = e.Notes,
        }).ToList();

        var s = new StudentLite
        {
            Id = sRaw.Id, FileNumber = sRaw.FileNumber, FullName = sRaw.FirstName + " " + sRaw.LastName,
            Status = sRaw.Status, ClassroomId = sRaw.ClassroomId, AcademicYearId = sRaw.AcademicYearId,
        };
        var an = Analyze(s, enrolls, classById, targetYearId, targetYear.Title,
            s.AcademicYearId is Guid sy ? yearTitleById.GetValueOrDefault(sy) : null);
        ClassLite? cls = s.ClassroomId is Guid cid ? classById.GetValueOrDefault(cid) : null;

        var row = new IntegrityRow
        {
            StudentId = s.Id, FileNumber = s.FileNumber, FullName = s.FullName,
            Status = (int)s.Status, StatusFa = StudentStatusFa(s.Status),
            ClassroomId = s.ClassroomId, ClassName = cls?.Name, ClassroomGrade = cls?.GradeLevel,
            ClassroomYearId = cls?.AcademicYearId,
            ClassroomYearTitle = cls?.AcademicYearId is Guid cy ? yearTitleById.GetValueOrDefault(cy) : null,
            StudentYearId = s.AcademicYearId,
            StudentYearTitle = s.AcademicYearId is Guid sy2 ? yearTitleById.GetValueOrDefault(sy2) : null,
            TargetYearId = targetYearId, TargetYearTitle = targetYear.Title,
            Issue = an.Issue, IssueFa = IssueFa(an.Issue), ReasonFa = an.ReasonFa,
            SuggestionFa = an.SuggestionFa, AutoFixable = an.AutoFixable,
            EnrollmentCount = enrolls.Count, PreviouslyFixed = enrolls.Any(e => e.Notes != null && e.Notes.Contains(FixMarker)),
        };
        (row.SeverityFa, row.SeverityClass) = an.Issue switch
        {
            IntegrityIssueKind.None => ("—", "text-success"),
            IntegrityIssueKind.YearMismatch or IntegrityIssueKind.GradeMismatch => ("متوسط", "text-warning"),
            _ => ("بالا", "text-danger"),
        };

        var history = enrollRows.Select(e => new EnrollmentHistoryLine
        {
            YearTitle = yearTitleById.GetValueOrDefault(e.AcademicYearId, "—"),
            ClassName = e.ClassroomId is Guid hc ? classById.GetValueOrDefault(hc)?.Name : null,
            GradeLevel = e.GradeLevel,
            StatusFa = StudentEnrollment.ToFa(e.Status),
            IsCurrent = e.IsCurrent,
            EnrollmentDateJalali = PersianDateHelper.ToJalaliString(e.EnrollmentDate),
            Notes = e.Notes,
        }).ToList();
        return (row, history);
    }

    public async Task<(List<string> PreviewLines, List<string> ValidationLines, bool Ok)> BuildPreviewAsync(
        Guid schoolId, Guid studentId, Guid yearId, string action, Guid? targetClassroomId, CancellationToken ct = default)
    {
        var preview = new List<string>();
        var validation = new List<string>();
        var ok = true;
        void Check(bool cond, string passLine, string failLine)
        {
            validation.Add((cond ? "✓ " : "✗ ") + (cond ? passLine : failLine));
            if (!cond) ok = false;
        }

        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == studentId && x.SchoolId == schoolId && !x.IsDeleted, ct);
        if (student is null) return ([], ["✗ دانش‌آموز یافت نشد یا حذف شده است."], false);

        var year = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.Id == yearId && y.SchoolId == schoolId && !y.IsDeleted)
            .Select(y => new { y.Title }).FirstOrDefaultAsync(ct);
        if (year is null) return ([], ["✗ سال تحصیلی هدف معتبر نیست."], false);

        var dupCount = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(e => e.StudentId == studentId && e.AcademicYearId == yearId && !e.IsDeleted
                             && e.Status == EnrollmentStatus.Active && e.IsCurrent, ct);
        Check(dupCount <= 1, "رکورد تکراری ثبت‌نام جاری وجود ندارد.",
            $"رکوردهای تکراری ({dupCount}) ابتدا باید توسط مدیر ادغام/تصمیم‌گیری شوند — این اقدام خودکار انجام نمی‌شود.");

        if (action == "confirm")
        {
            Check(student.Status == StudentStatus.Active, "دانش‌آموز فعال است.", "دانش‌آموز غیرفعال است؛ تأیید ثبت‌نام مجاز نیست.");
            if (student.ClassroomId is not Guid cid)
                return (preview, validation.Append("✗ دانش‌آموز کلاس تخصیص‌یافته ندارد؛ از اقدام «انتخاب کلاس» استفاده کنید.").ToList(), false);
            var cls = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == cid && c.SchoolId == schoolId && !c.IsDeleted, ct);
            Check(cls is not null && cls.IsActive, $"کلاس «{cls?.Name}» فعال است.", "کلاس تخصیص‌یافته نامعتبر/غیرفعال است.");
            Check(cls is not null && cls.AcademicYearId == yearId,
                $"کلاس به سال «{year.Title}» تعلق دارد.", "کلاس تخصیص‌یافته به سال دیگری تعلق دارد؛ نیازمند تصمیم مدیر.");
            if (ok)
            {
                var curYearTitle = student.AcademicYearId is Guid sy3
                    ? await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => y.Id == sy3).Select(y => y.Title).FirstOrDefaultAsync(ct)
                    : null;
                preview.Add($"اقدام: تأیید ثبت‌نام سال جاری («{year.Title}») در کلاس «{cls!.Name}» (پایهٔ {cls.GradeLevel}).");
                preview.Add(student.AcademicYearId == yearId
                    ? "سال پرونده پیش‌تر صحیح است؛ فقط رکورد ثبت‌نام ایجاد/هم‌گام‌سازی می‌شود."
                    : $"سال پرونده از «{curYearTitle ?? "—"}» به «{year.Title}» تنظیم می‌شود.");
                preview.Add("رکورد StudentEnrollment جدید (جاری/فعال) با پایه و کلاس مطابقت داده می‌شود؛ سوابق سایر سال‌ها دست‌نخورده می‌مانند.");
                preview.Add("نشان اصلاح " + FixMarker + " در یادداشت ثبت‌نام درج می‌شود (برای گزارش «موارد اصلاح‌شده»).");
            }
        }
        else if (action == "reassign")
        {
            Check(targetClassroomId is Guid tid, "کلاس مقصد انتخاب شده است.", "کلاس مقصد باید صریحاً انتخاب شود.");
            if (targetClassroomId is Guid tcid2)
            {
                var tcls = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == tcid2 && c.SchoolId == schoolId && !c.IsDeleted, ct);
                Check(tcls is not null && tcls.IsActive, $"کلاس مقصد «{tcls?.Name}» فعال است.", "کلاس مقصد نامعتبر/غیرفعال است.");
                Check(tcls is not null && tcls.AcademicYearId == yearId,
                    $"کلاس مقصد به سال «{year.Title}» تعلق دارد.", "کلاس مقصد به سال دیگری تعلق دارد؛ تغییر سال با این اقدام مجاز نیست.");
                Check(student.ClassroomId != tcid2, "کلاس فعلی با مقصد متفاوت است.", "دانش‌آموز هم‌اکنون در همین کلاس است؛ نیازی به انتقال نیست.");
                if (ok && tcls is not null)
                {
                    var hasRoom = await capacity.HasCapacityAsync(tcid2, extra: 1);
                    Check(hasRoom, "ظرفیت کلاس مقصد پس از انتقال کافی است.", "ظرفیت کلاس مقصد تکمیل است (پس از احتساب انتقال).");
                    if (ok)
                    {
                        preview.Add($"اقدام: انتخاب کلاس «{tcls.Name}» (پایهٔ {tcls.GradeLevel}) به‌جای کلاس فعلی.");
                        preview.Add("فیلدهای جاری Student (کلاس/سال) و ثبت‌نام جاری هم‌زمان همگام می‌شوند (B04).");
                        preview.Add("سوابق آموزشی و ثبت‌نام کلاس قبلی بازنویسی نمی‌شوند.");
                    }
                }
            }
        }
        else
        {
            return (preview, ["✗ اقدام انتخاب‌شده معتبر نیست (confirm یا reassign)."], false);
        }

        return (preview, validation, ok);
    }

    public async Task<(bool Ok, string MessageFa)> ApplyCorrectionAsync(
        Guid schoolId, Guid studentId, Guid yearId, string action, Guid? targetClassroomId, string reason, Guid actorUserId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "ثبت دلیل اصلاح الزامی است.");
        // کنترل‌های سمت سرور، دوباره در زمان اجرا (مستقل از پیش‌نمایش)
        var (_, validationLines, okPre) = await BuildPreviewAsync(schoolId, studentId, yearId, action, targetClassroomId, ct);
        if (!okPre)
        {
            var fails = validationLines.Where(v => v.StartsWith("✗")).Select(v => v.Substring(2)).ToList();
            return (false, fails.Count > 0 ? string.Join(" | ", fails) : "شرایط اصلاح برقرار نیست.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        try
        {
            var student = await db.Students.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == studentId && x.SchoolId == schoolId && !x.IsDeleted, ct);
            if (student is null) { await tx.RollbackAsync(ct); return (false, "دانش‌آموز یافت نشد."); }
            var finalClassroomId = action == "reassign" ? targetClassroomId!.Value : student.ClassroomId!.Value;
            var cls = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == finalClassroomId && !c.IsDeleted, ct);

            var before = new { student.ClassroomId, student.AcademicYearId };
            student.ClassroomId = finalClassroomId;
            if (student.AcademicYearId != yearId) student.AcademicYearId = yearId;

            // هم‌گام‌سازی اتمی ثبت‌نام جاری (B04) — Idempotent: ایجاد یا اصلاح، بدون رکورد تکراری
            var enroll = await db.StudentEnrollments.IgnoreQueryFilters()
                .FirstOrDefaultAsync(e => e.StudentId == studentId && e.AcademicYearId == yearId && !e.IsDeleted, ct);
            var stamp = $"{FixMarker} {DateTime.UtcNow:yyyy-MM-dd HH:mm}Z — {reason.Trim()}";
            bool created;
            Guid keepId;
            if (enroll is null)
            {
                var fresh = new StudentEnrollment
                {
                    SchoolId = schoolId, StudentId = studentId, AcademicYearId = yearId,
                    ClassroomId = finalClassroomId, GradeLevel = cls?.GradeLevel,
                    EnrollmentDate = student.EnrollmentDate ?? PersianDateHelper.TodayInTimeZone(),
                    Status = EnrollmentStatus.Active, IsCurrent = true, Notes = stamp,
                };
                db.StudentEnrollments.Add(fresh);
                keepId = fresh.Id;
                created = true;
            }
            else
            {
                keepId = enroll.Id;
                enroll.ClassroomId = finalClassroomId;
                enroll.GradeLevel = cls?.GradeLevel;
                if (enroll.Status != EnrollmentStatus.Active || !enroll.IsCurrent)
                { enroll.Status = EnrollmentStatus.Active; enroll.IsCurrent = true; }
                enroll.Notes = enroll.Notes is null
                    ? stamp
                    : (enroll.Notes.Contains(FixMarker) ? enroll.Notes : enroll.Notes + " | " + stamp);
                created = false;
            }
            // نشان جاری یکتا — سوابق سایر سال‌ها حفظ می‌شوند (همراستا با قاعدهٔ ویرایش پرونده: بستن با دلیل)
            var others = await db.StudentEnrollments.IgnoreQueryFilters()
                .Where(e => e.StudentId == studentId && e.IsCurrent && e.Id != keepId && !e.IsDeleted).ToListAsync(ct);
            foreach (var o in others)
            {
                o.IsCurrent = false;
                o.LeaveDate ??= PersianDateHelper.TodayInTimeZone();
                o.ReasonFa ??= "هم‌گام‌سازی با اصلاح میز کار یکپارچگی ثبت‌نام";
            }

            await db.SaveChangesAsync(ct);
            await audit.LogAsync(nameof(StudentEnrollment), studentId.ToString(),
                created ? AuditAction.Create : AuditAction.Update,
                summaryFa: $"اصلاح یکپارچگی ثبت‌نام ({(action == "confirm" ? "تأیید ثبت‌نام سال جاری" : "انتخاب کلاس")}) برای «{student.FirstName} {student.LastName}» ({student.FileNumber}) — دلیل: {reason.Trim()}",
                schoolId: schoolId);
            if (before.ClassroomId != student.ClassroomId || before.AcademicYearId != student.AcademicYearId)
                await audit.LogAsync(nameof(Student), studentId.ToString(), AuditAction.Update,
                    AuditService.Diff(before, new { student.ClassroomId, student.AcademicYearId }),
                    summaryFa: "تغییر کلاس/سال دانش‌آموز در میز کار یکپارچگی ثبت‌نام.", schoolId: schoolId);
            await tx.CommitAsync(ct);
            return (true, created ? "ثبت‌نام سال جاری ایجاد و با وضعیت فعلی هم‌گام‌سازی شد." : "رکورد ثبت‌نام موجود اصلاح و هم‌گام‌سازی شد.");
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch { /* rollback پس از خطا */ }
            return (false, "خطا در اجرای اصلاح؛ تراکنش بازگردانی شد و رکورد ناقصی باقی نماند.");
        }
    }

    public async Task SyncCurrentEnrollmentAsync(Student student, Guid yearId, Guid? classroomId, string noteFa, CancellationToken ct = default)
    {
        int? grade = null;
        if (classroomId is Guid cid)
            grade = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.Id == cid && !c.IsDeleted).Select(c => (int?)c.GradeLevel).FirstOrDefaultAsync(ct);

        var enroll = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(e => e.StudentId == student.Id && e.AcademicYearId == yearId && e.IsCurrent && !e.IsDeleted, ct);
        if (enroll is null)
        {
            if (classroomId is null) return; // بدون کلاس و بدون رکورد — از ایجاد ثبت‌نام خالی خودداری می‌شود
            db.StudentEnrollments.Add(new StudentEnrollment
            {
                SchoolId = student.SchoolId, StudentId = student.Id, AcademicYearId = yearId,
                ClassroomId = classroomId, GradeLevel = grade,
                EnrollmentDate = student.EnrollmentDate ?? PersianDateHelper.TodayInTimeZone(),
                Status = EnrollmentStatus.Active, IsCurrent = true, Notes = noteFa,
            });
        }
        else
        {
            var tracked = await db.StudentEnrollments.IgnoreQueryFilters().AsTracking()
                .FirstOrDefaultAsync(e => e.Id == enroll.Id, ct);
            if (tracked is not null)
            {
                if (classroomId is not null && tracked.ClassroomId != classroomId)
                { tracked.ClassroomId = classroomId; tracked.GradeLevel = grade; }
                if (!string.IsNullOrWhiteSpace(noteFa) && (tracked.Notes is null || !tracked.Notes.Contains(noteFa)))
                    tracked.Notes = tracked.Notes is null ? noteFa : tracked.Notes + " | " + noteFa;
            }
        }
        // نشان جاری یکتا به‌ازای هر دانش‌آموز: رکوردهای جاری سایر سال‌ها غیرجاری می‌شوند (تاریخچه حفظ می‌شود)
        var others = await db.StudentEnrollments.IgnoreQueryFilters()
            .Where(e => e.StudentId == student.Id && e.IsCurrent && e.AcademicYearId != yearId && !e.IsDeleted).ToListAsync(ct);
        foreach (var o in others)
        {
            o.IsCurrent = false;
            o.LeaveDate ??= PersianDateHelper.TodayInTimeZone();
            o.ReasonFa ??= "هم‌گام‌سازی با وضعیت جاری دانش‌آموز";
        }
        await db.SaveChangesAsync(ct);
    }
}