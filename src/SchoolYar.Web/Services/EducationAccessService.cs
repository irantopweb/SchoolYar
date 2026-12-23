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
    /// سیاست واحد دسترسی به تکالیف (OR-06.1 TASK 01): مالکیت (سازندهٔ تکلیف) یا تدریس واقعی جفت (درس، کلاس).
    /// این همان قاعده‌ای است که <see cref="CanManageHomeworkAsync"/> و فهرست‌ها/شمارنده‌ها باید از آن استفاده کنند.
    /// برای مدیر/کادر بدون محدودیت: همهٔ تکالیف حذف‌نشده.
    /// </summary>
    Task<HashSet<Guid>> AccessibleHomeworkIdsAsync(string activeRole, Guid? userId);

    /// <summary>نقشهٔ کلاس → شناسهٔ دروس تدریس‌شده در آن (برای وابستگی کلاس↔درس و انتخاب درس واقعی).</summary>
    Task<Dictionary<Guid, List<Guid>>> TaughtSubjectsByClassroomAsync(Guid staffId);

    /// <summary>مالکیت تکلیف: معلم فقط تکالیف کلاس/درسِ خود را مدیریت کند؛ مدیر/کادر همهٔ مدرسه را.</summary>
    Task<bool> CanManageHomeworkAsync(string activeRole, Guid? userId, Homework hw);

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
            .Select(h => new { h.Id, h.SubjectId, h.ClassroomIdsCsv, h.CreatedByUserId })
            .ToListAsync();

        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null)
            return all.Select(h => h.Id).ToHashSet();

        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId.Value && !s.IsDeleted)
            .Select(s => new { s.ClassroomId, s.SubjectId }).Distinct().ToListAsync();

        var ids = new HashSet<Guid>();
        foreach (var h in all)
        {
            // مالکیت (سازندهٔ تکلیف) — بدون اختلال برای صاحب تکلیف
            if (userId is Guid u && h.CreatedByUserId == u) { ids.Add(h.Id); continue; }
            // یا تدریس واقعی جفت (درس، کلاس) طبق برنامهٔ هفتگی
            if (slots.Any(sl => sl.SubjectId == h.SubjectId && h.ClassroomIdsCsv.Contains(sl.ClassroomId.ToString())))
                ids.Add(h.Id);
        }
        return ids;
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
        // OR-06.1 TASK 01: سیاست واحد — مالکیت (سازندهٔ تکلیف) یا تدریس جفت (درس، کلاس)
        if (hw.CreatedByUserId is Guid owner && userId is Guid me && owner == me) return true;

        var (isTeacher, staffId) = await GetTeacherScopeAsync(activeRole, userId);
        if (!isTeacher || staffId is null) return true; // مدیر/کادر: بدون محدودیت
        var classIds = hw.ClassroomIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
        return await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(s => s.TeacherStaffId == staffId.Value && !s.IsDeleted
                && s.SubjectId == hw.SubjectId && classIds.Contains(s.ClassroomId));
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