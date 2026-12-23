using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Web.Services;

/// <summary>
/// سیاست مشترک کنترل دسترسی آموزشی (TASK 02):
/// بر اساس مدرسه، نقش کاربر، تخصیص واقعی تدریس (برنامهٔ هفتگی)، کلاس، درس،
/// مالکیت تکلیف/آزمون و مجوزها. توسط HomeworkController، TeacherPortalController،
/// GradingController و FilesController استفاده می‌شود تا همهٔ مسیرهای GET/POST یکسان کنترل شوند.
/// توجه: کنترل تطابق مدرسه (SchoolId) هنگام بارگذاری موجودیت توسط خود کنترلرها اعمال می‌شود.
/// </summary>
public interface IEducationAccessService
{
    /// <summary>آیا کاربر در نقش معلم است و پرسنل فعال دارد؟ (در این صورت محدودهٔ تدریس فعال می‌شود.)</summary>
    Task<(bool IsTeacherScoped, Guid? StaffId)> GetTeacherScopeAsync(string activeRole, Guid? userId);

    /// <summary>شناسهٔ کلاس‌هایی که معلم طبق برنامهٔ هفتگی تدریس می‌کند.</summary>
    Task<List<Guid>> TaughtClassroomIdsAsync(Guid staffId);

    /// <summary>
    /// سیاست واحد دسترسی به تکالیف (OR-06.2 TASK 01): تدریس واقعی جفت (درس، کلاس) در برنامهٔ هفتگی
    /// یا تفویض صریح مؤثر تصحیح (<see cref="HomeworkGradingDelegation"/>).
    /// صرف سازنده/<em>مالک</em> بودن تکلیف یا صرف حضور معلم در آن کلاس، مجوز نیست.
    /// این قاعدهٔ مرجع برای <see cref="CanManageHomeworkAsync"/>، فهرست‌ها و شمارنده‌ها است.
    /// برای مدیر/کادر بدون محدودیت: همهٔ تکالیف حذف‌نشده.
    /// </summary>
    Task<HashSet<Guid>> AccessibleHomeworkIdsAsync(string activeRole, Guid? userId);

    /// <summary>نقشهٔ کلاس → شناسهٔ دروس تدریس‌شده در آن (برای وابستگی کلاس↔درس و انتخاب درس واقعی).</summary>
    Task<Dictionary<Guid, List<Guid>>> TaughtSubjectsByClassroomAsync(Guid staffId);

    /// <summary>
    /// مجوز مدیریت/تصحیح/انتشار تکلیف (OR-06.2 TASK 01):
    ///  - مدیر/کادر (نقش غیرمعلم یا معلم بدون پرسنل فعال): بدون محدودیت.
    ///  - معلم: صرفاً با تدریس واقعی جفت (درس، کلاس) در برنامهٔ هفتگی یا تفویض مؤثر تصحیح همان تکلیف.
    ///  - مالکیت (سازندهٔ تکلیف) به‌تنهایی مجوز نیست.
    /// </summary>
    Task<bool> CanManageHomeworkAsync(string activeRole, Guid? userId, Homework hw);

    /// <summary>
    /// ارائهٔ گفت‌وگو/مستند تفویض: آیا برای این تکلیف، به این معلم، تفویض مؤثری (فعال + بدون انقضا) وجود دارد؟
    /// دلیل در Audit ثبت می‌شود؛ اعتبارسنجی سمت سرور در هر مسیر عمومی/پستی انجام می‌شود.
    /// </summary>
    Task<bool> HasEffectiveGradingDelegationAsync(string activeRole, Guid? userId, Guid homeworkId);

    /// <summary>مالکیت آزمون: معلم فقط آزمون‌های کلاس/درسِ خود را مدیریت کند؛ مدیر/کادر همه را.</summary>
    Task<bool> CanManageExamAsync(string activeRole, Guid? userId, Exam exam);

    /// <summary>دسترسی به کلاس: معلم فقط کلاس‌های تحت تدریس خود؛ مدیر/کادر همه.</summary>
    Task<bool> CanAccessClassroomAsync(string activeRole, Guid? userId, Guid classroomId);

    /// <summary>
    /// اعتبارسنجی سمت سرور تخصیص تکلیف (TASK 01): درس انتخاب‌شده باید در «همهٔ» کلاس‌های انتخاب‌شده
    /// تدریس شود (اشتراک دروس، نه اجتماع). در صورت نبود درس مشترک، پیام فارسی برمی‌گردد.
    /// </summary>
    Task<string?> ValidateHomeworkAssignmentAsync(string activeRole, Guid? userId, Guid subjectId, List<Guid> classroomIds);
}

public class EducationAccessService(SchoolYarDbContext db) : IEducationAccessService
{
    public async Task<(bool IsTeacherScoped, Guid? StaffId)> GetTeacherScopeAsync(string activeRole, Guid? userId)
    {
        if (activeRole != AppRoles.Teacher || userId is null) return (false, null);
        var staff = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId.Value && !s.IsDeleted);
        return staff is null ? (false, null) : (true, staff.Id);
    }

    public async Task<List<Guid>> TaughtClassroomIdsAsync(Guid staffId) =>
        await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId && !s.IsDeleted)
            .Select(s => s.ClassroomId).Distinct().ToListAsync();

    public async Task<HashSet<Guid>> AccessibleHomeworkIdsAsync(string activeRole, Guid? userId)
    {
        var all = await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Where(h => !h.IsDeleted)
            .Select(h => new { h.Id, h.SubjectId, h.ClassroomIdsCsv })
            .ToListAsync();

        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null)
            return all.Select(h => h.Id).ToHashSet();

        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId.Value && !s.IsDeleted)
            .Select(s => new { s.ClassroomId, s.SubjectId }).Distinct().ToListAsync();

        // OR-06.2 TASK 01: تفویض‌های فعال/مؤثر برای همین معلم (خود سرویس مؤثربودن را با IsEffective می‌سنجد)
        var delegations = await db.HomeworkGradingDelegations.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.DelegateStaffId == staffId.Value && !x.IsDeleted)
            .ToListAsync();

        // تصمیم‌گیری خالص و قابل تست در Domain — هم‌راستا با CanManageHomeworkAsync
        return HomeworkAccessRules.AccessibleHomeworkIds(
            all.Select(h => (h.Id, h.SubjectId, h.ClassroomIdsCsv)),
            slots.Select(s => (s.SubjectId, s.ClassroomId)),
            delegations, staffId.Value, DateTime.UtcNow);
    }

    public async Task<Dictionary<Guid, List<Guid>>> TaughtSubjectsByClassroomAsync(Guid staffId)
    {
        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId && !s.IsDeleted)
            .Select(s => new { s.ClassroomId, s.SubjectId }).Distinct().ToListAsync();
        return slots.GroupBy(s => s.ClassroomId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.SubjectId).Distinct().ToList());
    }

    public async Task<bool> CanManageHomeworkAsync(string activeRole, Guid? userId, Homework hw)
    {
        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null) return true; // مدیر/کادر: بدون محدودیت

        // OR-06.2 TASK 01: مالکیت (سازندهٔ تکلیف) به‌تنهایی مجوز نیست؛
        // مجوز عادی فقط با «تدریس واقعی جفت (درس، کلاس)» در برنامهٔ هفتگی است.
        var classIds = HomeworkAccessRules.SplitIds(hw.ClassroomIdsCsv);
        var taughtPairs = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId.Value && !s.IsDeleted)
            .Select(s => new { s.SubjectId, s.ClassroomId })
            .ToListAsync();
        var delegations = await db.HomeworkGradingDelegations.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.HomeworkId == hw.Id && x.DelegateStaffId == staffId.Value && !x.IsDeleted)
            .ToListAsync();

        // تصمیم نهایی از قواعد خالص (قابل تست) — هم‌راستا با AccessibleHomeworkIds
        return HomeworkAccessRules.TeacherCanManageHomework(
            hw.SubjectId, classIds,
            taughtPairs.Select(p => (p.SubjectId, p.ClassroomId)),
            delegations, staffId.Value, DateTime.UtcNow);
    }

    public async Task<bool> HasEffectiveGradingDelegationAsync(string activeRole, Guid? userId, Guid homeworkId)
    {
        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null) return false;
        var now = DateTime.UtcNow;
        return await db.HomeworkGradingDelegations.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(x => x.HomeworkId == homeworkId && x.DelegateStaffId == staffId.Value
                           && !x.IsDeleted && x.IsActive
                           && (x.ExpiresAtUtc == null || x.ExpiresAtUtc > now));
    }

    public async Task<bool> CanManageExamAsync(string activeRole, Guid? userId, Exam exam)
    {
        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null) return true; // مدیر/کادر: بدون محدودیت
        var taughtSubjectIds = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId.Value && !s.IsDeleted && s.ClassroomId == exam.ClassroomId)
            .Select(s => s.SubjectId).Distinct().ToListAsync();
        if (exam.SubjectId is Guid examSubjectId)
            return taughtSubjectIds.Contains(examSubjectId);
        // آزمون قدیمی (بدون SubjectId): تطبیق از طریق نام درس
        var taughtSubjectNames = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
            .Where(s => taughtSubjectIds.Contains(s.Id) && !s.IsDeleted)
            .Select(s => s.Name).ToListAsync();
        return taughtSubjectNames.Contains(exam.Subject);
    }

    public async Task<bool> CanAccessClassroomAsync(string activeRole, Guid? userId, Guid classroomId)
    {
        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null) return true; // مدیر/کادر: بدون محدودیت
        var taught = await TaughtClassroomIdsAsync(staffId.Value);
        return taught.Contains(classroomId);
    }

    public async Task<string?> ValidateHomeworkAssignmentAsync(string activeRole, Guid? userId, Guid subjectId, List<Guid> classroomIds)
    {
        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null) return null; // مدیر/کادر: بدون محدودیت
        if (classroomIds.Count == 0) return "حداقل یک کلاس الزامی است.";
        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId.Value && !s.IsDeleted)
            .Select(s => new { s.ClassroomId, s.SubjectId }).Distinct().ToListAsync();
        var myClasses = slots.Select(s => s.ClassroomId).ToHashSet();
        if (classroomIds.Any(c => !myClasses.Contains(c)))
            return "یکی از کلاس‌های انتخاب‌شده در محدودهٔ تدریس شما نیست.";
        // TASK 01: اشتراک دروس — درس باید در «همهٔ» کلاس‌های انتخاب‌شده تدریس شود (نه حداقل یکی)
        var subjectClassrooms = slots.Where(s => s.SubjectId == subjectId)
            .Select(s => s.ClassroomId).ToHashSet();
        if (!classroomIds.All(c => subjectClassrooms.Contains(c)))
            return classroomIds.Count > 1
                ? "هیچ درس مشترکی بین تمام کلاس‌های انتخاب‌شده وجود ندارد؛ درس انتخاب‌شده باید در همهٔ کلاس‌های هدف تدریس شود. ترکیب کلاس و درس را اصلاح کنید."
                : "درس انتخاب‌شده در کلاس انتخاب‌شده توسط شما تدریس نمی‌شود.";
        return null;
    }
}