using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Web.Services;

/// <summary>شاخص‌های ظرفیت یک کلاس (Phase 7.1.3 §2).</summary>
public sealed record ClassroomCapacityInfo(
    Guid ClassroomId,
    string ClassroomName,
    int GradeLevel,
    int Capacity,
    int EnrolledCount,
    int ActiveReservations,
    int Remaining,
    int OccupancyPercent,
    ClassroomCapacityStatus Status,
    bool IsActive,
    string? TeacherName);

/// <summary>
/// محاسبهٔ ظرفیت از داده‌های واقعی (Phase 7.1.3 §2/§8). ظرفیت نامحدود فرض نمی‌شود؛
/// کلاس بدون ظرفیت مصوب «تعریف نشده» است و رزرو منقضی/لغوشده ظرفیت را اشغال نمی‌کند.
/// </summary>
public class AdmissionCapacityService(SchoolYarDbContext db)
{
    /// <summary>قاعدهٔ خالص تعیین وضعیت ظرفیت (قابل تست بدون EF).</summary>
    public static ClassroomCapacityStatus ComputeStatus(int capacity, int occupied, bool isActive)
    {
        if (capacity <= 0) return ClassroomCapacityStatus.NotDefined;
        if (!isActive) return ClassroomCapacityStatus.Closed;
        if (occupied > capacity) return ClassroomCapacityStatus.OverCapacity;
        var remaining = capacity - occupied;
        if (remaining <= 0) return ClassroomCapacityStatus.Full;
        var occupancy = (int)Math.Round(100.0 * occupied / capacity);
        return occupancy >= ClassroomCapacityRules.NearFullThresholdPercent
            ? ClassroomCapacityStatus.NearFull
            : ClassroomCapacityStatus.Available;
    }

    /// <summary>تعداد ثبت‌نام‌های نهایی (دانش‌آموزان فعلی) در یک کلاس.</summary>
    public async Task<int> GetEnrolledCountAsync(Guid classroomId)
        => await db.Students.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(s => s.ClassroomId == classroomId && !s.IsDeleted);

    /// <summary>رزروهای فعالِ عمدهای (منقضی‌نشده) یک کلاس.</summary>
    public async Task<int> GetActiveReservationCountAsync(Guid classroomId)
    {
        var now = DateTime.UtcNow;
        return await db.CapacityReservations.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(r => r.ClassroomId == classroomId && !r.IsDeleted
                && r.Status == CapacityReservationStatus.Active
                && (r.ExpiresAtUtc == null || r.ExpiresAtUtc > now));
    }

    /// <summary>ردیف‌های ظرفیت همهٔ کلاس‌های یک سال (خوشه‌بندی‌شده، بدون N+1) — Phase 7.1.3 §2/§17.</summary>
    public async Task<List<ClassroomCapacityInfo>> GetYearCapacityAsync(Guid schoolId, Guid yearId, int? grade = null, Guid? classroomId = null)
    {
        var q = db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == schoolId && c.AcademicYearId == yearId && !c.IsDeleted);
        if (grade is int g) q = q.Where(c => c.GradeLevel == g);
        if (classroomId is Guid cid) q = q.Where(c => c.Id == cid);
        var classrooms = await q.OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ToListAsync();
        if (classrooms.Count == 0) return [];

        var ids = classrooms.Select(c => c.Id).ToList();
        var now = DateTime.UtcNow;
        var enrolled = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId != null && ids.Contains(s.ClassroomId.Value) && !s.IsDeleted)
            .GroupBy(s => s.ClassroomId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count);
        var reserved = await db.CapacityReservations.IgnoreQueryFilters().AsNoTracking()
            .Where(r => ids.Contains(r.ClassroomId) && !r.IsDeleted
                && r.Status == CapacityReservationStatus.Active
                && (r.ExpiresAtUtc == null || r.ExpiresAtUtc > now))
            .GroupBy(r => r.ClassroomId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count);
        var teacherIds = classrooms.Where(c => c.TeacherUserId != null).Select(c => c.TeacherUserId!.Value).Distinct().ToList();
        var teachers = teacherIds.Count > 0
            ? await db.Users.AsNoTracking().Where(u => teacherIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName)
            : new Dictionary<Guid, string>();

        var result = new List<ClassroomCapacityInfo>(classrooms.Count);
        foreach (var c in classrooms)
        {
            var e = enrolled.GetValueOrDefault(c.Id);
            var r = reserved.GetValueOrDefault(c.Id);
            var occupied = e + r;
            var capacity = c.Capacity;
            var remaining = capacity - occupied;
            var occupancy = capacity > 0 ? (int)Math.Round(100.0 * occupied / capacity) : 0;
            result.Add(new ClassroomCapacityInfo(c.Id, c.Name, c.GradeLevel, capacity, e, r,
                remaining, occupancy, ComputeStatus(capacity, occupied, c.IsActive), c.IsActive,
                c.TeacherUserId is Guid tid ? teachers.GetValueOrDefault(tid) : null));
        }
        return result;
    }

    /// <summary>آیا ظرفیت کافی برای یک ثبت‌نام جدید وجود دارد؟ (باید داخل تراکنش صدا زده شود).
    /// رزرو فعالِ خودِ درخواست (excludeAdmissionRequestId) شمرده نمی‌شود چون به ثبت‌نام قطعی تبدیل می‌شود.</summary>
    public async Task<bool> HasCapacityAsync(Guid classroomId, int extra = 1, Guid? excludeAdmissionRequestId = null)
    {
        var classroom = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == classroomId && !c.IsDeleted);
        if (classroom is null || classroom.Capacity <= 0 || !classroom.IsActive) return false;
        var e = await GetEnrolledCountAsync(classroomId);
        var now = DateTime.UtcNow;
        var resQ = db.CapacityReservations.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.ClassroomId == classroomId && !r.IsDeleted
                && r.Status == CapacityReservationStatus.Active
                && (r.ExpiresAtUtc == null || r.ExpiresAtUtc > now));
        if (excludeAdmissionRequestId is Guid ex) resQ = resQ.Where(r => r.AdmissionRequestId != ex);
        var rCount = await resQ.CountAsync();
        return (e + rCount + extra) <= classroom.Capacity;
    }
}