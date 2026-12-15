using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>نوع ارزشیابی.</summary>
public enum ExamType
{
    /// <summary>ماهانه</summary>
    Monthly = 0,
    /// <summary>میان‌ترم</summary>
    Midterm = 1,
    /// <summary>پایانی (ترم/سال)</summary>
    Final = 2,
    /// <summary>کوییز</summary>
    Quiz = 3,
    /// <summary>ارزشیابی مستمر</summary>
    Continuous = 4,
}

/// <summary>
/// یک آزمون/ارزشیابی برای یک درس در یک کلاس. نمرات دانش‌آموزان در <see cref="Score"/> ثبت می‌شود.
/// </summary>
public class Exam : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom Classroom { get; set; } = null!;
    public Guid? AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }

    /// <summary>عنوان آزمون، مثلاً «آزمون میان‌ترم ریاضی».</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>نام درس.</summary>
    public string Subject { get; set; } = string.Empty;
    public ExamType Type { get; set; } = ExamType.Continuous;
    /// <summary>تاریخ برگزاری (روز تقویمی).</summary>
    public DateTime Date { get; set; }
    /// <summary>نمره کامل (پیش‌فرض ۲۰).</summary>
    public decimal MaxScore { get; set; } = 20m;

    public ICollection<Score> Scores { get; set; } = new List<Score>();

    public static string ToFa(ExamType type) => type switch
    {
        ExamType.Monthly => "ماهانه",
        ExamType.Midterm => "میان‌ترم",
        ExamType.Final => "پایانی",
        ExamType.Quiz => "کوییز",
        ExamType.Continuous => "مستمر",
        _ => type.ToString(),
    };
}