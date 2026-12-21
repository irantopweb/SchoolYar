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

/// <summary>وضعیت چرخهٔ انتشار آزمون در دفتر نمرات.</summary>
public enum ExamStatus
{
    /// <summary>پیش‌نویس — هنوز نمره‌ای ثبت نشده و نتایج برای دانش‌آموز/والد قابل مشاهده نیست.</summary>
    Draft = 0,
    /// <summary>آمادهٔ ثبت نمره — نمرات ثبت شده ولی منتشر نشده‌اند.</summary>
    ScoreReady = 1,
    /// <summary>منتشرشده — نتایج برای دانش‌آموز و والد قابل مشاهده است.</summary>
    Published = 2,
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
    /// <summary>شناسهٔ درس از موجودیت واقعی درس (Selection از Subjectها؛ برای آزمون‌های قدیمی ممکن است null باشد).</summary>
    public Guid? SubjectId { get; set; }
    /// <summary>نام درس (نمایش و سازگاری با دادهٔ قدیمی).</summary>
    public string Subject { get; set; } = string.Empty;
    public ExamType Type { get; set; } = ExamType.Continuous;
    /// <summary>تاریخ برگزاری (روز تقویمی؛ در صورت وجود، ساعت نیز ذخیره می‌شود).</summary>
    public DateTime Date { get; set; }
    /// <summary>نمره کامل (پیش‌فرض ۲۰).</summary>
    public decimal MaxScore { get; set; } = 20m;
    /// <summary>وضعیت انتشار: پیش‌نویس، آمادهٔ ثبت نمره، منتشرشده.</summary>
    public ExamStatus Status { get; set; } = ExamStatus.Draft;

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

    public static string ToFa(ExamStatus status) => status switch
    {
        ExamStatus.Draft => "پیش‌نویس",
        ExamStatus.ScoreReady => "آمادهٔ ثبت نمره",
        ExamStatus.Published => "منتشرشده",
        _ => status.ToString(),
    };
}