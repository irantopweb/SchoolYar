using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>
/// OR-06.1 TASK 04: حضور و غیاب «هر جلسه/زنگ» — تفکیک از حضور روزانه (AttendanceRecord).
/// حضور روزانه (AttendanceRecord) مبنای درصد حضور و گزارش‌های رسمی است؛ این جدول
/// فقط برای ثبت وضعیت دانش‌آموز در همان جلسهٔ درسی (زنگ) به‌کار می‌رود و در آمار روزانه
/// شمرده نمی‌شود تا شمارش تکراری رخ ندهد.
/// </summary>
public class LessonAttendanceRecord : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
    /// <summary>روز تقویمی (بدون ساعت).</summary>
    public DateTime Date { get; set; }
    /// <summary>شمارهٔ زنگ/جلسه در الگوی مؤثر مدرسه.</summary>
    public int PeriodIndex { get; set; }
    public AttendanceStatus Status { get; set; }
    public string? Note { get; set; }
    /// <summary>کاربر ثبت‌کننده.</summary>
    public Guid? RecordedByUserId { get; set; }
    public DateTime? RecordedAt { get; set; }
}
