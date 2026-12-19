using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Web.Services;

/// <summary>نتیجهٔ ثبت‌نام نهایی (Phase 7.1.3 §7/§9).</summary>
public sealed record FinalEnrollmentResult(bool Success, string MessageFa, Guid? StudentId, string? StudentFileNumber, string? EnrollmentNumber, Guid? ClassroomId);

/// <summary>ردیف چک‌لیست «کنترل شرایط ثبت‌نام نهایی» (Phase 7.1.3 §6).</summary>
public sealed record ReadinessCheckItem(string Name, string StateFa, string StateClass, string? Reason, string? FixUrl);

/// <summary>سرویس مرکزی ثبت‌نام نهایی — تراکنشی (Serializable)، Idempotent و ایمن در برابر هم‌زمانی (Phase 7.1.3 §7/§8). منطق Transition موجود را یکپارچه می‌کند.</summary>
public class FinalEnrollmentService(
    SchoolYarDbContext db,
    AdmissionCapacityService capacity,
    IFileStorage fileStorage,
    IImageService imageService,
    IAuditService audit,
    IMessageService message,
    IAdmissionAssessmentService assessment)
{
    private static FinalEnrollmentResult Fail(string m) => new(false, m, null, null, null, null);
    public async Task<FinalEnrollmentResult> EnrollAsync(Guid admissionRequestId, Guid? classroomId, Guid actorUserId)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == admissionRequestId);
        if (request is null) return Fail("درخواست پذیرش یافت نشد.");
        // Idempotency — قبلاً ثبت‌نام شده؛ بدون ایجاد رکورد تکراری نتیجهٔ موجود برگردان
        if (request.Status == AdmissionStatus.Enrolled && request.StudentId is not null)
        {
            var prev = await db.Students.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.StudentId && !s.IsDeleted);
            return new FinalEnrollmentResult(true, "این درخواست قبلاً ثبت‌نام نهایی شده است.", request.StudentId, prev?.FileNumber, prev?.FileNumber, request.AssignedClassroomId);
        }
        var errors = AdmissionWorkflow.ValidateTransition(request, AdmissionStatus.Enrolled, classroomId);
        if (errors.Count > 0) return Fail(string.Join(" | ", errors));
        var ve = await ValidateEnrollmentAsync(request, classroomId!.Value);
        if (ve.Count > 0) return Fail(string.Join(" | ", ve));

        // حلقهٔ تلاش مجدد: در Deadlock/خطای گذرا یک بار تلاش مجدد (Idempotency از ثبت تکراری جلوگیری می‌کند)
        for (var attempt = 0; ; attempt++)
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                // کنترل ظرفیت داخل تراکنش (بررسی پیش از تراکنش کافی نیست)
                if (!await capacity.HasCapacityAsync(classroomId!.Value, excludeAdmissionRequestId: admissionRequestId))
                { await tx.RollbackAsync(); return Fail("ظرفیت این کلاس تکمیل شده است. کلاس دیگری انتخاب کنید یا به لیست انتظار منتقل شوید."); }

                Student student;
                if (request.ExistingStudentId is Guid eid)
                {
                    // ثبت‌نام مجدد: پروندهٔ قبلی حفظ و استفاده می‌شود (سوابق سال قبل بازنویسی نمی‌شود)
                    var ex = await db.Students.FirstOrDefaultAsync(s => s.Id == eid && s.SchoolId == request.SchoolId && !s.IsDeleted);
                    if (ex is null) { await tx.RollbackAsync(); return Fail("پروندهٔ دانش‌آموز متصل یافت نشد."); }
                    student = ex; student.ClassroomId = classroomId; student.AcademicYearId = request.AcademicYearId; student.Status = StudentStatus.Active;
                }
                else
                {
                    var created = await CreateStudentAsync(request, classroomId!.Value);
                    if (created.Error is not null) { await tx.RollbackAsync(); return Fail(created.Error); }
                    student = created.Student!;
                }
                request.StudentId = student.Id;

                var classroom = await db.Classrooms.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == classroomId);
                await EnsureCurrentEnrollmentAsync(request, student, classroom);

                await LinkGuardiansAsync(request, student);
                await TransferPhotoAsync(request, student);
                await LinkVerifiedDocumentsAsync(request, student);
                await ConvertReservationAsync(request, classroomId.Value);
                await MarkWaitlistEnrolledAsync(request, actorUserId);

                var from = request.Status;
                request.Status = AdmissionStatus.Enrolled; request.StatusChangedAt = DateTime.UtcNow; request.StatusChangedBy = actorUserId; request.AssignedClassroomId = classroomId;
                await db.SaveChangesAsync();

                var year = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => y.Id == request.AcademicYearId).Select(y => y.StartJalaliYear).FirstOrDefaultAsync();
                var enrollmentNumber = $"ENR-{year}-{student.FileNumber}";

                // Audit و اعلان هم‌زمان با تراکنش اصلی (اتومی) ثبت می‌شوند — ثبت‌نام هرگز بدون سابقهٔ معتبر باقی نمی‌ماند
                await audit.LogStatusChangeAsync(nameof(AdmissionRequest), admissionRequestId.ToString(), AdmissionWorkflow.ToFa(from), AdmissionWorkflow.ToFa(AdmissionStatus.Enrolled), summaryFa: $"ثبت‌نام نهایی «{request.ApplicantFirstName} {request.ApplicantLastName}» در کلاس «{classroom?.Name}» انجام شد (شمارهٔ ثبت‌نام {enrollmentNumber}).");
                await NotifyAdminsAsync(request, "ثبت‌نام نهایی انجام شد", $"درخواست پذیرش «{request.ApplicantFirstName} {request.ApplicantLastName}» ثبت‌نام نهایی شد.", $"/Admissions/EnrollmentResult/{admissionRequestId}", $"admission-enrolled-{admissionRequestId}");

                await tx.CommitAsync();
                return new FinalEnrollmentResult(true, "ثبت‌نام نهایی با موفقیت انجام شد.", student.Id, student.FileNumber, enrollmentNumber, classroomId);
            }
            catch (Exception ex)
            {
                try { await tx.RollbackAsync(); } catch { /* rollback پس از commit ناموفق — نادیده */ }
                if (IsTransientConcurrency(ex) && attempt < 1) continue; // Deadlock/خطای گذرا → یک بار تلاش مجدد
                return ex is DbUpdateException
                    ? Fail("تداخل هم‌زمان یا تکمیل ظرفیت هنگام ثبت‌نام نهایی؛ عملیات بازگردانی شد. لطفاً وضعیت کلاس را بررسی و دوباره تلاش کنید.")
                    : Fail("ثبت‌نام نهایی به دلیل خطایی انجام نشد و رکورد نیمه‌کاره‌ای باقی نماند. لطفاً دوباره تلاش کنید.");
            }
        }
    }

    /// <summary>آیا خطا هم‌زمانی/گذرا است (Deadlock) که ارزش تلاش مجدد دارد؟</summary>
    private static bool IsTransientConcurrency(Exception ex) =>
        ex.Message.Contains("deadlock", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("1205", StringComparison.Ordinal)
        || ex.Message.Contains("transient fault", StringComparison.OrdinalIgnoreCase);
    private async Task<(Student? Student, string? Error)> CreateStudentAsync(AdmissionRequest request, Guid classroomId)
    {
        if (!string.IsNullOrWhiteSpace(request.NationalId) &&
            await db.Students.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(s => s.SchoolId == request.SchoolId && s.NationalId == request.NationalId.Trim() && !s.IsDeleted))
            return (null, "دانش‌آموزی با این کد ملی پیش‌تر در این مدرسه ثبت‌نام شده است.");
        var maxFile = await db.Students.Where(s => s.SchoolId == request.SchoolId)
            .Select(s => s.FileNumber).OrderByDescending(f => f).FirstOrDefaultAsync();
        var nextNumber = int.TryParse(maxFile?.TrimStart('S'), out var n) ? n + 1 : 1001;
        var student = new Student
        {
            SchoolId = request.SchoolId,
            FileNumber = $"S{nextNumber}",
            FirstName = request.ApplicantFirstName,
            LastName = request.ApplicantLastName,
            NationalId = request.NationalId,
            BirthDate = request.BirthDate,
            Gender = request.Gender,
            Status = StudentStatus.Active,
            AcademicYearId = request.AcademicYearId,
            ClassroomId = classroomId,
            EnrollmentDate = PersianDateHelper.TodayInTimeZone(),
        };
        db.Students.Add(student);
        await db.SaveChangesAsync();
        return (student, null);
    }

    private async Task EnsureCurrentEnrollmentAsync(AdmissionRequest request, Student student, Classroom? classroom)
    {
        var cur = await db.StudentEnrollments.IgnoreQueryFilters().FirstOrDefaultAsync(e =>
            e.StudentId == student.Id && e.AcademicYearId == request.AcademicYearId && e.IsCurrent && !e.IsDeleted);
        if (cur is null)
            db.StudentEnrollments.Add(new StudentEnrollment
            {
                SchoolId = request.SchoolId,
                StudentId = student.Id,
                AcademicYearId = request.AcademicYearId,
                ClassroomId = classroom?.Id,
                GradeLevel = classroom?.GradeLevel,
                EnrollmentDate = student.EnrollmentDate ?? PersianDateHelper.TodayInTimeZone(),
                Status = EnrollmentStatus.Active,
                IsCurrent = true,
            });
        else { cur.ClassroomId = classroom?.Id; cur.GradeLevel = classroom?.GradeLevel; }
        await db.SaveChangesAsync();
    }

    /// <summary>اعتبارسنجی شروط ثبت‌نام سمت سرور (مستقل از UI) — Phase 7.1.3 §6/§8.</summary>
    private async Task<List<string>> ValidateEnrollmentAsync(AdmissionRequest request, Guid classroomId)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.ApplicantFirstName) || string.IsNullOrWhiteSpace(request.ApplicantLastName))
            errors.Add("نام و نام خانوادگی متقاضی کامل نیست.");
        if (string.IsNullOrWhiteSpace(request.NationalId) && request.BirthDate == default)
            errors.Add("اطلاعات هویتی الزامی (کد ملی یا تاریخ تولد) وارد نشده است.");
        if (string.IsNullOrWhiteSpace(request.GuardianMobile) || !System.Text.RegularExpressions.Regex.IsMatch(request.GuardianMobile.Trim(), @"^09\d{9}$"))
            errors.Add("سرپرست معتبر با شمارهٔ همراه وجود ندارد.");
        var requiredTypes = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == request.SchoolId && t.IsDefaultRequired && !t.IsDeleted).Select(t => t.Id).ToListAsync();
        if (requiredTypes.Count > 0)
        {
            var docs = await db.Documents.IgnoreQueryFilters().AsNoTracking()
                .Where(d => d.OwnerType == DocumentOwnerType.AdmissionRequest && d.OwnerId == request.Id && !d.IsDeleted).ToListAsync();
            foreach (var typeId in requiredTypes)
            {
                var doc = docs.FirstOrDefault(d => d.DocumentTypeId == typeId);
                if (doc is null || doc.ValidationStatus is not (DocumentValidationStatus.Approved or DocumentValidationStatus.Exempt))
                { errors.Add("همهٔ مدارک الزامی تأیید نشده‌اند."); break; }
            }
        }
        var dupStudentId = request.ExistingStudentId ?? request.StudentId;
        if (dupStudentId is Guid sid &&
            await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(e => e.StudentId == sid && e.AcademicYearId == request.AcademicYearId && e.Status == EnrollmentStatus.Active && e.IsCurrent && !e.IsDeleted))
            errors.Add("این دانش‌آموز پیش‌تر در سال تحصیلی انتخاب‌شده ثبت‌نام فعال دارد.");
        if (!await capacity.HasCapacityAsync(classroomId, excludeAdmissionRequestId: request.Id))
            errors.Add("ظرفیت کلاس انتخاب‌شده کافی نیست.");
        // Phase 7.1.4 §11 — کنترل سمت سرور: دور زدن ارزیابی الزامی با POST مستقیم ممکن نیست
        var assessReadiness = await assessment.CheckReadinessAsync(request);
        if (!assessReadiness.Ok) errors.AddRange(assessReadiness.Errors);
        return errors;
    }

    private async Task NotifyAdminsAsync(AdmissionRequest request, string title, string body, string link, string dedupeKey)
    {
        var admins = await db.UserSchoolRoles
            .Where(r => r.SchoolId == request.SchoolId && r.IsActive && (r.Role == AppRoles.SchoolAdmin || r.Role == AppRoles.DeputyEducation))
            .Select(r => r.UserId).Distinct().ToListAsync();
        foreach (var adminId in admins)
            await message.SendAsync(request.SchoolId, adminId, title, body, MessageType.Task, link, dedupeKey);
    }
    /// <summary>اتصال سرپرستان به پروندهٔ دانش‌آموز — بدون ایجاد تکراری (Phase 7.1.3 §7).</summary>
    private async Task LinkGuardiansAsync(AdmissionRequest request, Student student)
    {
        var primary = await EnsureGuardianAsync(request.SchoolId, request.GuardianFullName, request.GuardianMobile, null);
        if (!await db.StudentGuardians.IgnoreQueryFilters()
                .AnyAsync(l => l.StudentId == student.Id && l.GuardianId == primary.Id && !l.IsDeleted))
            db.StudentGuardians.Add(new StudentGuardian
            {
                SchoolId = request.SchoolId,
                StudentId = student.Id,
                GuardianId = primary.Id,
                Relationship = request.GuardianRelationship,
                IsPrimary = true,
            });
        var rows = await db.AdmissionGuardians.IgnoreQueryFilters()
            .Where(g => g.AdmissionRequestId == request.Id && !g.IsDeleted).ToListAsync();
        foreach (var row in rows)
        {
            var guardian = await EnsureGuardianAsync(request.SchoolId, row.FullName, row.Mobile, row.GuardianId);
            if (await db.StudentGuardians.IgnoreQueryFilters()
                    .AnyAsync(l => l.StudentId == student.Id && l.GuardianId == guardian.Id && !l.IsDeleted))
                continue;
            db.StudentGuardians.Add(new StudentGuardian
            {
                SchoolId = request.SchoolId,
                StudentId = student.Id,
                GuardianId = guardian.Id,
                Relationship = row.Relationship,
                IsPrimary = false,
                ContactPriority = row.ContactPriority,
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// یافت یا ایجاد سرپرست — Phase 7.1.3.1 §4.
    /// شمارهٔ موبایل به‌تنهایی شناسهٔ قطعی یک شخص نیست (پدر/مادر با شمارهٔ مشترک، اشخاص متفاوت با شمارهٔ تکراری)؛
    /// بنابراین ادغام خودکار فقط با تطبیق «موبایل + نام دقیق» انجام می‌شود. در موارد مبهم سرپرست جدید ایجاد می‌شود
    /// (یا اتصال صریح از طریق linkedGuardianId که انتخاب/تأیید کاربر مجاز است). سوابق و ارتباطات قبلی والدین تغییر نمی‌کنند.
    /// </summary>
    private async Task<Guardian> EnsureGuardianAsync(Guid schoolId, string fullName, string mobile, Guid? linkedGuardianId)
    {
        // ۱) اتصال صریح به سرپرست موجود (انتخاب/تأیید کاربر مجاز) — اولویت بالاتر
        if (linkedGuardianId is Guid gid)
        {
            var linked = await db.Guardians.IgnoreQueryFilters().FirstOrDefaultAsync(g => g.Id == gid && !g.IsDeleted);
            if (linked is not null) return linked;
        }
        var first = fullName.Contains(' ') ? fullName.Split(' ')[0] : fullName;
        var last = fullName.Contains(' ') ? fullName.Split(' ')[^1] : string.Empty;
        // ۲) تطبیق ایمن: موبایل + نام دقیق (جلوگیری از ادغام نادرست اشخاص متفاوت با شمارهٔ مشترک)
        var existing = await db.Guardians.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(g => g.SchoolId == schoolId && g.Mobile == mobile
                && g.FirstName == first && g.LastName == last && !g.IsDeleted);
        if (existing is not null) return existing;
        // ۳) در غیر این صورت سرپرست جدید ایجاد می‌شود (بدون تغییر سوابق قبلی)
        var created = new Guardian
        {
            SchoolId = schoolId,
            FirstName = first,
            LastName = last,
            Mobile = mobile,
            IsActive = true,
        };
        db.Guardians.Add(created);
        await db.SaveChangesAsync();
        return created;
    }

    /// <summary>کپی تصویر متقاضی به پروندهٔ دانش‌آموز در ثبت‌نام نهایی (Phase 7.1.3 §7).</summary>
    private async Task TransferPhotoAsync(AdmissionRequest request, Student student)
    {
        if (string.IsNullOrEmpty(request.PhotoPath) || !string.IsNullOrEmpty(student.PhotoPath)) return;
        var stream = await fileStorage.OpenReadAsync(request.PhotoPath);
        if (stream is null) return;
        var stored = await fileStorage.SaveAsync(stream, "photo.jpg", "photos/Student", request.SchoolId, 4 * 1024 * 1024);
        student.PhotoPath = stored.RelativePath;
        if (!string.IsNullOrEmpty(request.PhotoThumbnailPath))
        {
            var ts = await fileStorage.OpenReadAsync(request.PhotoThumbnailPath);
            if (ts is not null)
            {
                var t = await fileStorage.SaveAsync(ts, "thumb.jpg", "photos-thumbs/Student", request.SchoolId, 1024 * 1024);
                student.PhotoThumbnailPath = t.RelativePath;
            }
        }
    }

    /// <summary>انتقال مدارک تأییدشدهٔ درخواست به پروندهٔ دانش‌آموز (Phase 7.1.3 §7).</summary>
    private async Task LinkVerifiedDocumentsAsync(AdmissionRequest request, Student student)
    {
        var docs = await db.Documents.IgnoreQueryFilters()
            .Where(d => d.OwnerType == DocumentOwnerType.AdmissionRequest && d.OwnerId == request.Id
                && d.ValidationStatus == DocumentValidationStatus.Approved && !d.IsDeleted)
            .ToListAsync();
        foreach (var d in docs) { d.OwnerType = DocumentOwnerType.Student; d.OwnerId = student.Id; }
        if (docs.Count > 0) await db.SaveChangesAsync();
    }

    /// <summary>تبدیل رزرو فعال به ثبت‌نام قطعی — رزرو تبدیل‌شده ظرفیت را اشغال نمی‌کند (بدون کاهش دوباره).</summary>
    private async Task ConvertReservationAsync(AdmissionRequest request, Guid classroomId)
    {
        var reservation = await db.CapacityReservations.IgnoreQueryFilters().FirstOrDefaultAsync(r =>
            r.AdmissionRequestId == request.Id && r.Status == CapacityReservationStatus.Active && !r.IsDeleted);
        if (reservation is not null) { reservation.Status = CapacityReservationStatus.Converted; reservation.ClassroomId = classroomId; }
    }

    /// <summary>علامت‌گذاری ورود لیست انتظار به‌عنوان ثبت‌نام‌شده (Phase 7.1.3 §5/§7).</summary>
    private async Task MarkWaitlistEnrolledAsync(AdmissionRequest request, Guid actorUserId)
    {
        var entry = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().FirstOrDefaultAsync(w =>
            w.AdmissionRequestId == request.Id && w.Status != WaitlistEntryStatus.Removed && !w.IsDeleted);
        if (entry is not null)
        {
            entry.Status = WaitlistEntryStatus.Enrolled;
            entry.DecidedByUserId = actorUserId;
            entry.DecidedAtUtc = DateTime.UtcNow;
            entry.DecisionNoteFa = "تبدیل به ثبت‌نام نهایی";
        }
    }
    /// <summary>چک‌لیست «کنترل شرایط ثبت‌نام نهایی» — وضعیت هر شرط از داده‌های واقعی (Phase 7.1.3 §6).</summary>
    public async Task<List<ReadinessCheckItem>> BuildReadinessAsync(AdmissionRequest request, Guid? targetClassroomId)
    {
        var items = new List<ReadinessCheckItem>();
        var cid = targetClassroomId ?? request.AssignedClassroomId;

        var approvedStatuses = new[] { AdmissionStatus.DocumentsVerified, AdmissionStatus.AssessmentPending, AdmissionStatus.Approved, AdmissionStatus.Waitlisted, AdmissionStatus.ReadyForEnrollment, AdmissionStatus.Enrolled };
        items.Add(Make("تأیید درخواست پذیرش", approvedStatuses.Contains(request.Status), "درخواست باید به وضعیت «مدارک تأییدشده» یا بالاتر برسد.", "#tab-documents"));

        var identityOk = !string.IsNullOrWhiteSpace(request.ApplicantFirstName) && !string.IsNullOrWhiteSpace(request.ApplicantLastName)
            && (!string.IsNullOrWhiteSpace(request.NationalId) || request.BirthDate != default);
        items.Add(Make("تکمیل اطلاعات هویتی الزامی", identityOk, "نام/نام خانوادگی و (کد ملی یا تاریخ تولد) الزامی است.", "#tab-info"));

        var guardianOk = !string.IsNullOrWhiteSpace(request.GuardianMobile)
            && System.Text.RegularExpressions.Regex.IsMatch(request.GuardianMobile.Trim(), @"^09\d{9}$");
        items.Add(Make("وجود سرپرست معتبر", guardianOk, "سرپرست با شمارهٔ همراه معتبر الزامی است.", "#tab-guardians"));

        var requiredTypes = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == request.SchoolId && t.IsDefaultRequired && !t.IsDeleted).CountAsync();
        var approvedDocs = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.OwnerType == DocumentOwnerType.AdmissionRequest && d.OwnerId == request.Id
                && (d.ValidationStatus == DocumentValidationStatus.Approved || d.ValidationStatus == DocumentValidationStatus.Exempt) && !d.IsDeleted)
            .Select(d => d.DocumentTypeId).Distinct().CountAsync();
        var docsOk = requiredTypes == 0 || approvedDocs >= requiredTypes;
        items.Add(new ReadinessCheckItem("تأیید مدارک الزامی", docsOk ? "تأیید شده" : "ناقص", docsOk ? "stage-done" : "stage-fix",
            docsOk ? null : $"از {requiredTypes} مدرک الزامی، {approvedDocs} مورد تأیید/معاف شده است.", docsOk ? null : "#tab-documents"));

        items.Add(Make("تعیین سال تحصیلی", request.AcademicYearId != Guid.Empty, "سال تحصیلی باید تعیین شود.", "#tab-info"));
        items.Add(Make("تعیین پایه", request.DesiredGrade > 0, "پایهٔ درخواستی باید تعیین شود.", "#tab-info"));
        items.Add(Make("تعیین کلاس", cid is Guid, "برای ثبت‌نام نهایی باید کلاس تعیین شود.", "#class-assignment"));

        var capacityOk = cid is Guid gcid && await capacity.HasCapacityAsync(gcid, excludeAdmissionRequestId: request.Id);
        items.Add(new ReadinessCheckItem("تأیید ظرفیت",
            cid is Guid ? (capacityOk ? "تأیید شده" : "ناقص") : "نیازمند بررسی",
            cid is Guid ? (capacityOk ? "stage-done" : "stage-fix") : "stage-waiting",
            cid is Guid ? (capacityOk ? null : "ظرفیت کلاس انتخاب‌شده کافی نیست.") : "ابتدا کلاس تعیین شود.",
            "#class-assignment"));

        // Phase 7.1.4 §11 — شرط ارزیابی به سیاست واقعی متصل است (نه «غیرضروری» ثابت)
        var assessmentScore = await assessment.ComputeAssessmentAsync(request);
        var assessmentReadiness = await assessment.CheckReadinessAsync(request);
        string assessStateFa, assessStateClass; string? assessReason; string? assessFix;
        if (!assessmentScore.HasPolicy)
        { assessStateFa = "غیرضروری"; assessStateClass = "stage-skipped"; assessReason = "مدرسه برای این سال/پایه ارزیابی الزامی تعریف نکرده است."; assessFix = null; }
        else if (assessmentReadiness.Ok)
        { assessStateFa = "تأیید شده"; assessStateClass = "stage-done"; assessReason = assessmentReadiness.SummaryFa; assessFix = null; }
        else
        { assessStateFa = "ناقص"; assessStateClass = "stage-fix"; assessReason = string.Join(" | ", assessmentReadiness.Errors); assessFix = "#tab-assessment"; }
        items.Add(new ReadinessCheckItem("ارزیابی و مصاحبه طبق سیاست", assessStateFa, assessStateClass, assessReason, assessFix));
        items.Add(new ReadinessCheckItem("تأیید مالی در صورت الزام", "غیرضروری", "stage-skipped", "الزام مالی تنظیم‌شده‌ای وجود ندارد (بدهی ساختگی ایجاد نمی‌شود).", null));

        bool dupOk = true;
        var dupSid = request.ExistingStudentId ?? request.StudentId;
        if (dupSid is Guid s)
            dupOk = !await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(e => e.StudentId == s && e.AcademicYearId == request.AcademicYearId && e.Status == EnrollmentStatus.Active && e.IsCurrent && !e.IsDeleted);
        items.Add(new ReadinessCheckItem("عدم وجود ثبت‌نام تکراری", dupOk ? "تأیید شده" : "ناقص", dupOk ? "stage-done" : "stage-fix",
            dupOk ? null : "این دانش‌آموز پیش‌تر در این سال تحصیلی ثبت‌نام فعال دارد.", dupOk ? null : "#tab-info"));

        return items;
    }

    private static ReadinessCheckItem Make(string name, bool ok, string reason, string? fixUrl)
        => new(name, ok ? "تأیید شده" : "ناقص", ok ? "stage-done" : "stage-fix", ok ? null : reason, ok ? null : fixUrl);
}