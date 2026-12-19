using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

// ===================== Phase 7.1.4: ارزیابی، مصاحبه و آزمون ورودی =====================
// تصمیم معماری: موجودیت موجود Exam مربوط به ارزشیابی درسی دانش‌آموزان (کلاس+درس) است و
// ParentMeetingRequest به جلسات اولیای دانش‌آموزان مشغول به تحصیل؛ هر دو دامنهٔ متفاوتی دارند.
// زیرسیستم پذیرش (متقاضیان) موجودیت‌های مستقل خود را دارد؛ تقویم (SchoolCalendarEvent/CalendarSyncService)
// و سرویس ثبت‌نام (FinalEnrollmentService) بازاستفاده می‌شوند (بدون مدل موازی).

/// <summary>نوع مرحلهٔ ارزیابی پذیرش (Phase 7.1.4 §2) — قابل تنظیم توسط مدرسه، بدون Hardcode.</summary>
public enum AdmissionAssessmentStageType
{
    /// <summary>مصاحبه دانش‌آموز</summary>
    StudentInterview = 0,
    /// <summary>مصاحبه والدین</summary>
    ParentInterview = 1,
    /// <summary>مصاحبه مشترک (دانش‌آموز و والدین)</summary>
    JointInterview = 2,
    /// <summary>آزمون علمی (ورودی)</summary>
    AcademicExam = 3,
    /// <summary>ارزیابی مهارت</summary>
    SkillsAssessment = 4,
    /// <summary>بررسی سوابق تحصیلی</summary>
    RecordsReview = 5,
    /// <summary>ارزیابی تکمیلی</summary>
    SupplementaryAssessment = 6,
    /// <summary>بررسی توسط کمیته پذیرش</summary>
    CommitteeReview = 7,
}

/// <summary>انواع مصاحبهٔ پذیرش (Phase 7.1.4 §4).</summary>
public enum AdmissionInterviewType
{
    /// <summary>مصاحبه با دانش‌آموز</summary>
    Student = 0,
    /// <summary>مصاحبه با والدین</summary>
    Parent = 1,
    /// <summary>مصاحبه مشترک</summary>
    Joint = 2,
}

/// <summary>نحوهٔ برگزاری مصاحبه (Phase 7.1.4 §4) — سرویس مستقل ویدئوکنفرانس ایجاد نمی‌شود.</summary>
public enum AdmissionInterviewMode
{
    /// <summary>حضوری</summary>
    InPerson = 0,
    /// <summary>آنلاین (لینک جلسه)</summary>
    Online = 1,
}

/// <summary>وضعیت نوبت مصاحبهٔ پذیرش (Phase 7.1.4 §4).</summary>
public enum AdmissionInterviewStatus
{
    /// <summary>در انتظار تعیین زمان</summary>
    PendingSchedule = 0,
    /// <summary>زمان‌بندی شده</summary>
    Scheduled = 1,
    /// <summary>تأیید شده</summary>
    Confirmed = 2,
    /// <summary>برگزار شده</summary>
    Held = 3,
    /// <summary>عدم حضور</summary>
    NoShow = 4,
    /// <summary>لغو شده</summary>
    Cancelled = 5,
    /// <summary>نیازمند تجدید نوبت</summary>
    NeedsReschedule = 6,
}

/// <summary>وضعیت ثبت ارزیابی مصاحبه (Phase 7.1.4 §5).</summary>
public enum AdmissionEvaluationStatus
{
    /// <summary>پیش‌نویس</summary>
    Draft = 0,
    /// <summary>ثبت نهایی</summary>
    Final = 1,
}

/// <summary>پیشنهاد ارزیاب (Phase 7.1.4 §5) — به‌تنهایی موجب پذیرش/رد خودکار نمی‌شود.</summary>
public enum AssessmentRecommendation
{
    /// <summary>بدون پیشنهاد</summary>
    None = 0,
    /// <summary>پیشنهاد پذیرش</summary>
    RecommendAdmission = 1,
    /// <summary>پذیرش مشروط</summary>
    ConditionalAdmission = 2,
    /// <summary>نیازمند ارزیابی بیشتر</summary>
    NeedsMoreAssessment = 3,
    /// <summary>پیشنهاد عدم پذیرش</summary>
    RecommendRejection = 4,
}

/// <summary>وضعیت آزمون ورودی (Phase 7.1.4 §6/§7).</summary>
public enum AdmissionExamStatus
{
    /// <summary>پیش‌نویس (در حال تعریف)</summary>
    Draft = 0,
    /// <summary>زمان‌بندی و اعلام‌شده</summary>
    Scheduled = 1,
    /// <summary>نتایج ثبت شده (قابل ویرایش)</summary>
    ResultsEntered = 2,
    /// <summary>نتایج تأیید و قفل شده (اصلاح فقط با مجوز و دلیل + Audit)</summary>
    Finalized = 3,
    /// <summary>لغو شده با دلیل (Phase 7.1.4.3)</summary>
    Cancelled = 4,
}

/// <summary>وضعیت حضور در آزمون — غیبت، «نمره ثبت‌نشده» و «نمره صفر» سه وضعیت متفاوت‌اند (Phase 7.1.4 §7).</summary>
public enum AdmissionExamAttendance
{
    /// <summary>هنوز تعیین نشده</summary>
    NotMarked = 0,
    /// <summary>حاضر</summary>
    Present = 1,
    /// <summary>غایب (بدون نمره — متفاوت از صفر)</summary>
    Absent = 2,
    /// <summary>غیبت موجه (Phase 7.1.4.3)</summary>
    JustifiedAbsent = 3,
    /// <summary>انصراف (Phase 7.1.4.3)</summary>
    Withdrawn = 4,
}

/// <summary>نتیجهٔ یک مرحلهٔ ارزیابی برای متقاضی (Phase 7.1.4 §8).</summary>
public enum AdmissionStageOutcome
{
    /// <summary>تکمیل شده با امتیاز</summary>
    Completed = 0,
    /// <summary>معاف شده طبق سیاست (با دلیل و مسئول)</summary>
    Exempt = 1,
}

/// <summary>تصمیم نهایی پذیرش (Phase 7.1.4 §10) — تصمیم ثبت می‌شود، دانش‌آموز ایجاد نمی‌شود.</summary>
public enum AdmissionDecisionType
{
    /// <summary>پذیرش</summary>
    Admit = 0,
    /// <summary>پذیرش مشروط (ثبت شرط الزامی)</summary>
    ConditionalAdmit = 1,
    /// <summary>نیازمند بررسی مجدد</summary>
    NeedsReview = 2,
    /// <summary>لیست انتظار</summary>
    Waitlist = 3,
    /// <summary>عدم پذیرش (ثبت دلیل الزامی)</summary>
    Reject = 4,
}
/// <summary>قواعد خالص ارزیابی پذیرش (قابل تست، بدون وابستگی به دیتابیس) — Phase 7.1.4 §8.</summary>
public static class AdmissionAssessmentRules
{
    /// <summary>نرمال‌سازی امتیاز خام به درصد (۰..۱۰۰) با گرد کردن به دو رقم اعشار.</summary>
    public static decimal NormalizePercent(decimal rawScore, decimal maxScore)
        => maxScore <= 0m ? 0m : Math.Clamp(Math.Round(rawScore / maxScore * 100m, 2), 0m, 100m);

    /// <summary>آیا این نوع مرحله از نوع مصاحبه است؟</summary>
    public static bool IsInterviewStage(AdmissionAssessmentStageType t) =>
        t is AdmissionAssessmentStageType.StudentInterview
            or AdmissionAssessmentStageType.ParentInterview
            or AdmissionAssessmentStageType.JointInterview;

    public static string ToFa(AdmissionAssessmentStageType t) => t switch
    {
        AdmissionAssessmentStageType.StudentInterview => "مصاحبه دانش‌آموز",
        AdmissionAssessmentStageType.ParentInterview => "مصاحبه والدین",
        AdmissionAssessmentStageType.JointInterview => "مصاحبه مشترک",
        AdmissionAssessmentStageType.AcademicExam => "آزمون علمی",
        AdmissionAssessmentStageType.SkillsAssessment => "ارزیابی مهارت",
        AdmissionAssessmentStageType.RecordsReview => "بررسی سوابق تحصیلی",
        AdmissionAssessmentStageType.SupplementaryAssessment => "ارزیابی تکمیلی",
        AdmissionAssessmentStageType.CommitteeReview => "بررسی کمیته پذیرش",
        _ => t.ToString(),
    };

    public static string ToFa(AdmissionInterviewType t) => t switch
    {
        AdmissionInterviewType.Student => "دانش‌آموز",
        AdmissionInterviewType.Parent => "والدین",
        AdmissionInterviewType.Joint => "مشترک",
        _ => t.ToString(),
    };

    public static string ToFa(AdmissionInterviewMode m) => m switch
    {
        AdmissionInterviewMode.InPerson => "حضوری",
        AdmissionInterviewMode.Online => "آنلاین",
        _ => m.ToString(),
    };

    public static string ToFa(AdmissionInterviewStatus s) => s switch
    {
        AdmissionInterviewStatus.PendingSchedule => "در انتظار تعیین زمان",
        AdmissionInterviewStatus.Scheduled => "زمان‌بندی شده",
        AdmissionInterviewStatus.Confirmed => "تأیید شده",
        AdmissionInterviewStatus.Held => "برگزار شده",
        AdmissionInterviewStatus.NoShow => "عدم حضور",
        AdmissionInterviewStatus.Cancelled => "لغو شده",
        AdmissionInterviewStatus.NeedsReschedule => "نیازمند تجدید نوبت",
        _ => s.ToString(),
    };

    public static string ToFa(AdmissionEvaluationStatus s) => s switch
    {
        AdmissionEvaluationStatus.Draft => "پیش‌نویس",
        AdmissionEvaluationStatus.Final => "ثبت نهایی",
        _ => s.ToString(),
    };

    public static string ToFa(AssessmentRecommendation r) => r switch
    {
        AssessmentRecommendation.None => "بدون پیشنهاد",
        AssessmentRecommendation.RecommendAdmission => "پیشنهاد پذیرش",
        AssessmentRecommendation.ConditionalAdmission => "پذیرش مشروط",
        AssessmentRecommendation.NeedsMoreAssessment => "نیازمند ارزیابی بیشتر",
        AssessmentRecommendation.RecommendRejection => "پیشنهاد عدم پذیرش",
        _ => r.ToString(),
    };

    public static string ToFa(AdmissionExamStatus s) => s switch
    {
        AdmissionExamStatus.Draft => "پیش‌نویس",
        AdmissionExamStatus.Scheduled => "زمان‌بندی شده",
        AdmissionExamStatus.ResultsEntered => "نتایج ثبت شده",
        AdmissionExamStatus.Finalized => "تأیید نهایی",
        AdmissionExamStatus.Cancelled => "لغو شده",
        _ => s.ToString(),
    };

    public static string ToFa(AdmissionExamAttendance a) => a switch
    {
        AdmissionExamAttendance.NotMarked => "تعیین‌نشده",
        AdmissionExamAttendance.Present => "حاضر",
        AdmissionExamAttendance.Absent => "غایب",
        AdmissionExamAttendance.JustifiedAbsent => "غیبت موجه",
        AdmissionExamAttendance.Withdrawn => "انصراف",
        _ => a.ToString(),
    };

    public static string ToFa(AdmissionStageOutcome o) => o switch
    {
        AdmissionStageOutcome.Completed => "تکمیل شده",
        AdmissionStageOutcome.Exempt => "معاف شده",
        _ => o.ToString(),
    };

    public static string ToFa(AdmissionDecisionType d) => d switch
    {
        AdmissionDecisionType.Admit => "پذیرش",
        AdmissionDecisionType.ConditionalAdmit => "پذیرش مشروط",
        AdmissionDecisionType.NeedsReview => "نیازمند بررسی مجدد",
        AdmissionDecisionType.Waitlist => "لیست انتظار",
        AdmissionDecisionType.Reject => "عدم پذیرش",
        _ => d.ToString(),
    };
}

// ===================== موجودیت‌های سیاست ارزیابی (Phase 7.1.4 §2) =====================

/// <summary>
/// سیاست ارزیابی پذیرش — قابل تعریف بر اساس مدرسه/سال تحصیلی/پایه/نوع درخواست. مدرسه تعیین می‌کند
/// چه مراحل ارزیابی الزامی‌اند. بدون Hardcode. تغییر سیاست، نتایج تاریخی را بازنویسی نمی‌کند (Version).
/// </summary>
public class AdmissionAssessmentPolicy : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
    /// <summary>پایهٔ هدف (null = همهٔ پایه‌ها).</summary>
    public int? GradeLevel { get; set; }
    /// <summary>نوع درخواست پذیرش (null = همهٔ انواع).</summary>
    public AdmissionApplicationType? ApplicationType { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    /// <summary>نسخهٔ سیاست — با هر تغییر افزایش می‌یابد؛ نتایج تاریخی به نسخهٔ خود ارجاع دارند.</summary>
    public int Version { get; set; } = 1;
    /// <summary>توضیحات سیاست (اختیاری) — Phase 7.1.4.2.</summary>
    public string? DescriptionFa { get; set; }
    /// <summary>حداقل امتیاز نهایی قبولی بر مقیاس ۰..۱۰۰ (null = بدون حد نهایی) — Phase 7.1.4.2. سیاست‌های قبلی با مقدار null معتبر می‌مانند.</summary>
    public decimal? MinFinalScore { get; set; }
    /// <summary>آیا عدول مجاز از حداقل‌های قبولی (با مجوز مستقل و ثبت دلیل) در این سیاست ممکن است؟ (Phase 7.1.4.4 §5)</summary>
    public bool AllowMinScoreWaiver { get; set; }
    public ICollection<AdmissionAssessmentPolicyStage> Stages { get; set; } = new List<AdmissionAssessmentPolicyStage>();
}

/// <summary>مرحلهٔ ارزیابی در یک سیاست — عنوان، ترتیب، فعال/الزامی، امتیاز، وزن، حد قبولی، تجدید، مسئول.</summary>
public class AdmissionAssessmentPolicyStage : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid PolicyId { get; set; }
    public AdmissionAssessmentPolicy? Policy { get; set; }
    public AdmissionAssessmentStageType StageType { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    /// <summary>ترتیب انجام مرحله.</summary>
    public int OrderNo { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsRequired { get; set; }
    /// <summary>حداکثر امتیاز خام مرحله (پیش‌فرض ۲۰ — قابل تنظیم، فرض ثابت نیست).</summary>
    public decimal MaxScore { get; set; } = 20m;
    /// <summary>وزن مرحله در امتیاز نهایی (درصد؛ مجموع وزن مراحل مؤثر باید ۱۰۰ باشد).</summary>
    public decimal Weight { get; set; }
    /// <summary>حداکثر/حداقل امتیاز قبولی خام (null = بدون حد قبولی).</summary>
    public decimal? MinPassScore { get; set; }
    /// <summary>آیا تجدید ارزیابی برای این مرحله مجاز است؟</summary>
    public bool AllowsRetake { get; set; }
    /// <summary>مسئول ارزیابی (عنوان نقش/سمت — آزاد).</summary>
    public string? ResponsibleRoleFa { get; set; }
    public string? DescriptionFa { get; set; }
    public ICollection<AdmissionAssessmentCriterion> Criteria { get; set; } = new List<AdmissionAssessmentCriterion>();
}

/// <summary>معیار ارزیابی مصاحبه — توسط مدرسه تعریف می‌شود (Phase 7.1.4 §5). بدون معیار تبعیض‌آمیز.</summary>
public class AdmissionAssessmentCriterion : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid PolicyStageId { get; set; }
    public AdmissionAssessmentPolicyStage? PolicyStage { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    /// <summary>راهنمای ارزیاب.</summary>
    public string? GuidanceFa { get; set; }
    public decimal MaxScore { get; set; } = 20m;
    /// <summary>وزن معیار در جمع مرحله‌ای (نسبی — نرمال می‌شود).</summary>
    public decimal Weight { get; set; } = 1m;
    public string? DescriptionFa { get; set; }
    public bool IsRequired { get; set; } = true;
}

// ===================== زمان‌بندی مصاحبه (Phase 7.1.4 §4) =====================

/// <summary>
/// نوبت مصاحبهٔ پذیرش. تداخل زمانی مصاحبه‌کننده و محل برگزاری کنترل می‌شود.
/// برای جلسات آنلاین از لینک جلسه استفاده می‌شود (سرویس مستقل ویدئوکنفرانس ایجاد نمی‌شود).
/// </summary>
public class AdmissionInterviewSession : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest? AdmissionRequest { get; set; }
    /// <summary>مرحلهٔ مصاحبهٔ مرتبط در سیاست (اختیاری).</summary>
    public Guid? PolicyStageId { get; set; }
    public AdmissionAssessmentPolicyStage? PolicyStage { get; set; }
    public AdmissionInterviewType InterviewType { get; set; } = AdmissionInterviewType.Student;
    public AdmissionInterviewMode Mode { get; set; } = AdmissionInterviewMode.InPerson;
    /// <summary>تاریخ و ساعت شروع (UTC) — null یعنی هنوز زمان تعیین نشده.</summary>
    public DateTime? ScheduledAtUtc { get; set; }
    public int DurationMinutes { get; set; } = 30;
    public string? LocationFa { get; set; }
    /// <summary>لینک جلسهٔ آنلاین در صورت نیاز (از زیرساخت جلسهٔ موجود یا لینک واردشده).</summary>
    public string? OnlineMeetingLink { get; set; }
    public Guid? InterviewerUserId { get; set; }
    public AdmissionInterviewStatus Status { get; set; } = AdmissionInterviewStatus.PendingSchedule;
    public string? CancellationReasonFa { get; set; }
    public string? NotesFa { get; set; }
    // ===== Phase 7.1.4.2 — حضور و غیبت و توضیحات =====
    /// <summary>زمان واقعی شروع و پایان مصاحبه (UTC) — متفاوت از زمان برنامه‌ریزی‌شده.</summary>
    public DateTime? ActualStartUtc { get; set; }
    public DateTime? ActualEndUtc { get; set; }
    /// <summary>دلیل غیبت (برای غایب/غیبت موجه).</summary>
    public string? AbsenceReasonFa { get; set; }
    /// <summary>یادداشت مسئول مصاحبه — محرمانه.</summary>
    public string? StaffNotesFa { get; set; }
    /// <summary>آیا غیبت موجه است؟ (وضعیت NoShow همراه با دلیل موجه).</summary>
    public bool IsJustifiedAbsence { get; set; }
    /// <summary>توضیحات قابل ارائه به خانواده (برخلاف یادداشت داخلی).</summary>
    public string? FamilyNotesFa { get; set; }
}

// ===================== فرم ارزیابی مصاحبه (Phase 7.1.4 §5) =====================

/// <summary>
/// ارزیابی مصاحبهٔ پذیرش — فرم پویا بر اساس معیارهای سیاست. پیشنهاد ارزیاب به‌تنهایی
/// موجب پذیرش/رد خودکار نمی‌شود. یادداشت‌های محرمانهٔ کارشناسان در اسناد ارائه به خانواده چاپ نمی‌شوند.
/// </summary>
public class AdmissionInterviewEvaluation : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest? AdmissionRequest { get; set; }
    public Guid? SessionId { get; set; }
    public AdmissionInterviewSession? Session { get; set; }
    public Guid? PolicyStageId { get; set; }
    public AdmissionAssessmentPolicyStage? PolicyStage { get; set; }
    public Guid? EvaluatorUserId { get; set; }
    public AdmissionEvaluationStatus Status { get; set; } = AdmissionEvaluationStatus.Draft;
    public string? StrengthsFa { get; set; }
    public string? EducationalNeedsFa { get; set; }
    /// <summary>یادداشت محرمانهٔ کارشناسان — هرگز در اسناد ارائه به خانواده چاپ نمی‌شود.</summary>
    public string? ExpertNotesFa { get; set; }
    public AssessmentRecommendation Recommendation { get; set; } = AssessmentRecommendation.None;
    /// <summary>امتیاز کلی مرحله (مقیاس MaxScore مرحله) — برای مراحل سیاست که معیار جزئی ندارند؛ null = ثبت‌نشده (متفاوت از صفر).</summary>
    public decimal? OverallScore { get; set; }
    public DateTime? FinalizedAtUtc { get; set; }
    public ICollection<AdmissionEvaluationScore> Scores { get; set; } = new List<AdmissionEvaluationScore>();
}

/// <summary>امتیاز هر معیار در یک ارزیابی مصاحبه.</summary>
public class AdmissionEvaluationScore : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid EvaluationId { get; set; }
    public AdmissionInterviewEvaluation? Evaluation { get; set; }
    public Guid CriterionId { get; set; }
    public AdmissionAssessmentCriterion? Criterion { get; set; }
    /// <summary>امتیاز خام (null = ثبت نشده — متفاوت از صفر).</summary>
    public decimal? Score { get; set; }
    public string? CommentFa { get; set; }
}

// ===================== آزمون ورودی (Phase 7.1.4 §6) =====================

/// <summary>
/// آزمون ورودی پذیرش — هدف: مدیریت برگزاری و ثبت نتایج (آزمون آنلاین/بانک سؤال/تصحیح خودکار خارج از دامنه).
/// چند درس/بخش با حداکثر نمره، حد قبولی، ضریب و وزن قابل تعریف است (بدون فرض ثابت ۲۰ یا ۱۰۰).
/// </summary>
public class AdmissionEntranceExam : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
    /// <summary>مرحلهٔ «آزمون علمی» مرتبط در سیاست (اختیاری) — در صورت اتصال، نتیجه به موتور امتیازدهی می‌رسد.</summary>
    public Guid? PolicyStageId { get; set; }
    public AdmissionAssessmentPolicyStage? PolicyStage { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    /// <summary>پایهٔ هدف (null = همهٔ پایه‌ها).</summary>
    public int? TargetGradeLevel { get; set; }
    public DateTime? ExamAtUtc { get; set; }
    public int DurationMinutes { get; set; } = 90;
    public string? LocationFa { get; set; }
    /// <summary>ظرفیت جلسه (null = بدون محدودیت).</summary>
    public int? SeatCapacity { get; set; }
    public Guid? ResponsibleUserId { get; set; }
    public AdmissionExamStatus Status { get; set; } = AdmissionExamStatus.Draft;
    public string? DescriptionFa { get; set; }
    public ICollection<AdmissionExamSubject> Subjects { get; set; } = new List<AdmissionExamSubject>();
    public ICollection<AdmissionExamRegistration> Registrations { get; set; } = new List<AdmissionExamRegistration>();
}

/// <summary>درس/بخش آزمون ورودی — حداکثر نمره، حد قبولی، ضریب، وزن، الزامی/اختیاری.</summary>
public class AdmissionExamSubject : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid ExamId { get; set; }
    public AdmissionEntranceExam? Exam { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public decimal MaxScore { get; set; } = 20m;
    public decimal? MinPassScore { get; set; }
    /// <summary>ضریب درس — تنها عامل وزن‌دهی در محاسبهٔ امتیاز آزمون (Phase 7.1.4.3). وزن مرحلهٔ آزمون در سیاست پذیرش مفهومی کاملاً مستقل است.</summary>
    public decimal Coefficient { get; set; } = 1m;
    /// <summary>تعداد ارقام اعشار مجاز نمرهٔ این درس.</summary>
    public byte DecimalPlaces { get; set; } = 2;
    /// <summary>فیلد تاریخی — در محاسبهٔ امتیاز آزمون استفاده نمی‌شود (جلوگیری از اعمال دوگانهٔ وزن؛ وزن‌دهی داخلی آزمون صرفاً با ضریب است).</summary>
    public decimal Weight { get; set; }
    public bool IsRequired { get; set; } = true;
    public int OrderNo { get; set; }
}

/// <summary>ثبت‌متقاضی در آزمون ورودی + وضعیت حضور (حاضر/غایب/تعیین‌نشده).</summary>
public class AdmissionExamRegistration : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid ExamId { get; set; }
    public AdmissionEntranceExam? Exam { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest? AdmissionRequest { get; set; }
    /// <summary>شماره داوطلبی یکتا در این آزمون (Phase 7.1.4.3).</summary>
    public string? ExamNumber { get; set; }
    public AdmissionExamAttendance AttendanceStatus { get; set; } = AdmissionExamAttendance.NotMarked;
    public string? NotesFa { get; set; }
    public ICollection<AdmissionExamScore> Scores { get; set; } = new List<AdmissionExamScore>();
}

/// <summary>نمرهٔ هر درس برای یک ثبت‌متقاضی — نمره ثبت‌نشده (null) با نمرهٔ صفر متفاوت است.</summary>
public class AdmissionExamScore : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid RegistrationId { get; set; }
    public AdmissionExamRegistration? Registration { get; set; }
    public Guid SubjectId { get; set; }
    public AdmissionExamSubject? Subject { get; set; }
    /// <summary>نمرهٔ خام (null = ثبت نشده).</summary>
    public decimal? Score { get; set; }
    public string? CommentFa { get; set; }
}

// ===================== معافیت و نتیجهٔ مرحله (Phase 7.1.4 §8/§11) =====================

/// <summary>معافیت مجاز از یک مرحلهٔ ارزیابی — ثبت دلیل و مسئول الزامی است.</summary>
public class AdmissionStageExemption : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public Guid PolicyStageId { get; set; }
    public string ReasonFa { get; set; } = string.Empty;
    public Guid? ExemptedByUserId { get; set; }
    public DateTime ExemptedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// نتیجهٔ نهایی یک مرحلهٔ ارزیابی برای متقاضی — ورودی یکنواخت موتور امتیازدهی از
/// مصاحبه (ارزیابی نهایی)، آزمون (نتایج تأییدشده) یا ثبت دستی مراحل Other.
/// امتیاز خام روی مقیاس MaxScore همان مرحله ذخیره می‌شود و توسط موتور نرمال‌سازی می‌گردد.
/// </summary>
public class AdmissionStageResult : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public Guid PolicyStageId { get; set; }
    public decimal? Score { get; set; }
    public AdmissionStageOutcome Outcome { get; set; } = AdmissionStageOutcome.Completed;
    /// <summary>منبع نتیجه (مثلاً «مصاحبه»، «آزمون ورودی»، «ثبت کارشناس»).</summary>
    public string? SourceFa { get; set; }
    public string? NoteFa { get; set; }
    public Guid? RecordedByUserId { get; set; }
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;
}

// ===================== تصمیم نهایی پذیرش (Phase 7.1.4 §10) =====================

/// <summary>
/// تصمیم نهایی پذیرش — توسط کاربر دارای مجوز ثبت می‌شود و در Audit ثبت می‌گردد.
/// امتیاز سیستم فقط ابزار پشتیبان تصمیم است؛ تصمیم مستقیماً دانش‌آموز یا ثبت‌نام قطعی ایجاد نمی‌کند
/// (ثبت‌نام قطعی همچنان از طریق FinalEnrollmentService موجود انجام می‌شود).
/// </summary>
public class AdmissionDecision : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest? AdmissionRequest { get; set; }
    public AdmissionDecisionType DecisionType { get; set; }
    /// <summary>شروط پذیرش (برای پذیرش مشروط — الزامی).</summary>
    public string? ConditionsFa { get; set; }
    /// <summary>دلیل (برای مشروط/عدم پذیرش — الزامی).</summary>
    public string? ReasonFa { get; set; }
    public string? NotesFa { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public DateTime DecidedAtUtc { get; set; } = DateTime.UtcNow;
    /// <summary>اسنپ‌شات امتیاز وزنی هنگام تصمیم — تغییر سیاست بعدی نتایج تاریخی را بازنویسی نمی‌کند.</summary>
    public string? AssessmentSnapshotFa { get; set; }
    /// <summary>زمان تحقق شروط پذیرش مشروط (کنترل در چک‌لیست ثبت‌نام نهایی).</summary>
    public DateTime? ConditionsMetAtUtc { get; set; }
    public Guid? ConditionsMetByUserId { get; set; }
    /// <summary>عدول مجاز از حداقل‌های سیاست (فقط با فعال بودن در تنظیمات سیاست + مجوز مستقل + دلیل).</summary>
    public bool MinScoreWaived { get; set; }
    /// <summary>توضیحات قابل ارائه به خانواده (جدا از دلایل و یادداشت‌های داخلی).</summary>
    public string? FamilyNotesFa { get; set; }
}

/// <summary>وضعیت شرط پذیرش مشروط (Phase 7.1.4.4 §6) — انقضا هرگز موجب حذف/رد خودکار متقاضی نمی‌شود.</summary>
public enum AdmissionConditionStatus
{
    /// <summary>در انتظار</summary>
    Pending = 0,
    /// <summary>انجام‌شده (به‌وسط توسط متقاضی یا مسئول پیگیری)</summary>
    Fulfilled = 1,
    /// <summary>تأییدشده (توسط کاربر مجاز — مانع ثبت‌نام تا این مرحله برداشته می‌شود)</summary>
    Verified = 2,
    /// <summary>ردشده (با دلیل)</summary>
    Rejected = 3,
    /// <summary>منقضی‌شده (فقط informational)</summary>
    Expired = 4,
    /// <summary>لغوشده (با دلیل)</summary>
    Cancelled = 5,
}

/// <summary>شرط ساختاریافتهٔ پذیرش مشروط (Phase 7.1.4.4 §6) — به تصمیم متصل، مستقل از متن آزاد ConditionsFa.</summary>
public class AdmissionDecisionCondition : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionDecisionId { get; set; }
    public AdmissionDecision? AdmissionDecision { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest? AdmissionRequest { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public string? DescriptionFa { get; set; }
    public DateTime? DeadlineUtc { get; set; }
    public Guid? ResponsibleUserId { get; set; }
    public bool IsRequired { get; set; }
    public AdmissionConditionStatus Status { get; set; } = AdmissionConditionStatus.Pending;
    public DateTime? FulfilledAtUtc { get; set; }
    public Guid? FulfilledByUserId { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
    public Guid? VerifiedByUserId { get; set; }
    public string? VerificationNotesFa { get; set; }
}