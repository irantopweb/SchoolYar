using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

/// <summary>ردیف جدول ظرفیت (Phase 7.1.3 §2).</summary>
public sealed class CapacityRow
{
    public Guid ClassroomId { get; set; }
    public string ClassroomName { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public string GradeFa { get; set; } = string.Empty;
    public int Capacity { get; set; }
    public int Enrolled { get; set; }
    public int Reserved { get; set; }
    public int Remaining { get; set; }
    public int Occupancy { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public string? TeacherName { get; set; }
    public bool HasCapacity { get; set; }
}

/// <summary>گزینهٔ فیلتر کلاس در صفحهٔ مدیریت ظرفیت (وابسته به سال تحصیلی).</summary>
public sealed record ClassroomFilterOption(Guid Id, string Name, int GradeLevel);

/// <summary>کارت تخصیص کلاس در پروندهٔ متقاضی (Phase 7.1.3 §3).</summary>
public sealed class ClassAssignmentCard
{
    public Guid ClassroomId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public string GradeFa { get; set; } = string.Empty;
    public int Capacity { get; set; }
    public int Enrolled { get; set; }
    public int Reserved { get; set; }
    public int Remaining { get; set; }
    public int Occupancy { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = string.Empty;
    public string? TeacherName { get; set; }
    public bool IsAssigned { get; set; }
    public bool Selectable { get; set; }
}

/// <summary>ردیف لیست انتظار (Phase 7.1.3 §5).</summary>
public sealed class WaitlistRow
{
    public Guid Id { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public int Priority { get; set; }
    public int Position { get; set; }
    public string EntryDateJalali { get; set; } = string.Empty;
    public string WaitingFa { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string? Reason { get; set; }
}

/// <summary>ردیف رزرو ظرفیت (Phase 7.1.3 §4).</summary>
public sealed class ReservationRow
{
    public Guid Id { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string ClassroomName { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string ReservedJalali { get; set; } = string.Empty;
    public string? ExpiresJalali { get; set; }
    public bool IsEffectivelyActive { get; set; }
}

/// <summary>ردیف «ثبت‌نام ناقص» — درخواست آمادهٔ ثبت‌نام که هنوز ثبت‌نام نهایی نشده (Phase 7.1.3.2 §3).</summary>
public sealed class IncompleteEnrollmentRow
{
    public Guid AdmissionRequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public int DesiredGrade { get; set; }
    public string GradeFa { get; set; } = string.Empty;
    public string? ClassroomName { get; set; }
    public string StatusFa { get; set; } = string.Empty;
}

/// <summary>ردیف «پذیرفته‌شده بدون کلاس» (گزارش Phase 7.1.3 §10).</summary>
public sealed class AcceptedWithoutClassRow
{
    public Guid AdmissionRequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public int DesiredGrade { get; set; }
    public string StatusFa { get; set; } = string.Empty;
}

/// <summary>ردیف دانش‌آموز ثبت‌نام‌شده (گزارش Phase 7.1.3 §10).</summary>
public sealed class EnrolledStudentRow
{
    public Guid StudentId { get; set; }
    public string FileNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string ClassroomName { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
}

/// <summary>ViewModel صفحهٔ مدیریت ظرفیت (Phase 7.1.3 §2/§10).</summary>
public class CapacityPageViewModel
{
    public Guid? SelectedYearId { get; set; }
    public List<SelectListItem> YearOptions { get; set; } = [];
    public int? SelectedGrade { get; set; }
    public List<int> Grades { get; set; } = [];
    public Guid? SelectedClassroomId { get; set; }
    public List<CapacityRow> Rows { get; set; } = [];
    public int TotalCapacity { get; set; }
    /// <summary>دانش‌آموزان دارای تخصیص معتبر کلاس در این سال (مطابق جمع ستون «دانش‌آموزان کلاس» در جدول).</summary>
    public int TotalEnrolled { get; set; }
    /// <summary>ثبت‌نام قطعی از مسیر پذیرش (پروندهٔ دارای سال جاری و کلاس) — مطابق گزارش «ثبت‌نام‌های قطعی».</summary>
    public int RegisteredCount { get; set; }
    /// <summary>ناسازگاری احتمالی ثبت‌نام و تخصیص: دانش‌آموزان تخصیص‌یافته بدون ثبت‌نام جاری سال (TotalEnrolled − RegisteredCount).</summary>
    public int InconsistencyCount { get; set; }
    public int TotalReserved { get; set; }
    public int TotalRemaining { get; set; }
    /// <summary>گزینه‌های ComboBox کلاس (وابسته به سال انتخابی) برای فیلتر حرفه‌ای به‌جای ورود متن شناسه.</summary>
    public List<ClassroomFilterOption> ClassroomFilterOptions { get; set; } = [];
    public int WaitlistCount { get; set; }
    public List<WaitlistRow> Waitlist { get; set; } = [];
    /// <summary>گزارش‌های تفکیک‌شدهٔ رزرو (Phase 7.1.3.2 §3).</summary>
    public List<ReservationRow> ActiveReservations { get; set; } = [];
    public List<ReservationRow> ExpiredReservations { get; set; } = [];
    public List<ReservationRow> CancelledReservations { get; set; } = [];
    public List<ReservationRow> ConvertedReservations { get; set; } = [];
    public List<IncompleteEnrollmentRow> IncompleteEnrollments { get; set; } = [];
    public List<AcceptedWithoutClassRow> AcceptedWithoutClass { get; set; } = [];
    public List<EnrolledStudentRow> EnrolledStudents { get; set; } = [];
    public bool CanManage { get; set; }
}

/// <summary>ViewModel صفحهٔ نتیجهٔ ثبت‌نام نهایی (Phase 7.1.3 §9).</summary>
public class EnrollmentResultViewModel
{
    public required AdmissionRequest Request { get; init; }
    public required Student Student { get; init; }
    public string EnrollmentNumber { get; set; } = string.Empty;
    public string? PhotoUrl { get; set; }
    public string ClassroomName { get; set; } = string.Empty;
    public string YearTitle { get; set; } = string.Empty;
    public string GradeFa { get; set; } = string.Empty;
    public string EnrollmentDateJalali { get; set; } = string.Empty;
    public string DocumentStatusFa { get; set; } = string.Empty;
    public string StudentFileNumber { get; set; } = string.Empty;
    // ===== Phase 7.1.3.2 §4 — سربرگ رسید =====
    public string SchoolName { get; set; } = string.Empty;
    public string? SchoolLogoUrl { get; set; }
    public string RegistrarName { get; set; } = "—";
    public string TrackingCode { get; set; } = "—";
}