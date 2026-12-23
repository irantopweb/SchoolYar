namespace SchoolYar.Domain.Security;

/// <summary>
/// مجوزها بر اساس «عملیات + موجودیت» (بند 04.06).
/// الگو: &lt;موجودیت&gt;.&lt;عملیات&gt; مثل students.view / students.create / students.export
/// </summary>
public static class Permissions
{
    // مدارس و تنظیمات
    public const string SchoolManage = "school.manage";
    public const string AcademicYearManage = "academicYear.manage";
    public const string UserManage = "user.manage";
    public const string RoleAssign = "role.assign";
    public const string ErrorPanelView = "errors.view";
    public const string AuditView = "audit.view";

    // دانش‌آموز
    public const string StudentView = "student.view";
    public const string StudentCreate = "student.create";
    public const string StudentEdit = "student.edit";
    public const string StudentDelete = "student.delete";
    public const string StudentExport = "student.export";
    public const string StudentSensitiveView = "student.sensitive.view";
    /// <summary>مشاهده سوابق انضباطی/تشویقی دانش‌آموز (Phase 6 §7).</summary>
    public const string StudentDisciplineView = "student.discipline.view";
    /// <summary>ثبت/پیگیری/بستن سوابق انضباطی/تشویقی دانش‌آموز (Phase 6 §7).</summary>
    public const string StudentDisciplineManage = "student.discipline.manage";

    // والدین
    public const string GuardianView = "guardian.view";
    public const string GuardianCreate = "guardian.create";
    public const string GuardianEdit = "guardian.edit";
    public const string GuardianDelete = "guardian.delete";

    // کلاس و سال تحصیلی
    public const string ClassroomView = "classroom.view";
    public const string ClassroomManage = "classroom.manage";

    // پذیرش
    public const string AdmissionView = "admission.view";
    public const string AdmissionCreate = "admission.create";
    public const string AdmissionProcess = "admission.process";

    // ---------- Phase 7.1.4: ارزیابی، مصاحبه و آزمون ورودی ----------
    /// <summary>مشاهدهٔ میز کار ارزیابی پذیرش و گزارش‌ها</summary>
    public const string AdmissionAssessmentView = "admission.assessment.view";
    /// <summary>مدیریت سیاست ارزیابی پذیرش</summary>
    public const string AdmissionAssessmentPolicyManage = "admission.assessment.policy";
    /// <summary>زمان‌بندی مصاحبهٔ پذیرش</summary>
    public const string AdmissionInterviewSchedule = "admission.interview.schedule";
    /// <summary>انجام مصاحبه و ثبت ارزیابی</summary>
    public const string AdmissionInterviewConduct = "admission.interview.conduct";
    /// <summary>مدیریت آزمون ورودی (تعریف، دروس، ثبت متقاضیان)</summary>
    public const string AdmissionExamManage = "admission.exam.manage";
    /// <summary>ثبت نمرات آزمون ورودی</summary>
    public const string AdmissionExamScoreEntry = "admission.exam.score";
    /// <summary>تأیید و قفل نتایج آزمون</summary>
    public const string AdmissionExamResultApprove = "admission.exam.approve";
    /// <summary>اصلاح نتایج تأییدشدهٔ آزمون (با دلیل + Audit)</summary>
    public const string AdmissionExamResultCorrect = "admission.exam.correct";
    /// <summary>ثبت تصمیم نهایی پذیرش</summary>
    public const string AdmissionDecisionMake = "admission.decision";
    /// <summary>مجوز مستقل عدول مجاز از حداقل‌های سیاست ارزیابی (Phase 7.1.4.4 §11).</summary>
    public const string AdmissionDecisionWaive = "admission.decision.waive";

    // کارکنان
    public const string StaffView = "staff.view";
    public const string StaffManage = "staff.manage";

    // حضور و غیاب
    public const string AttendanceView = "attendance.view";
    public const string AttendanceManage = "attendance.manage";

    // ارزشیابی و نمرات
    public const string GradingView = "grading.view";
    public const string GradingManage = "grading.manage";

    // مالی: شهریه/پرداخت و گردش هزینه
    public const string FinanceView = "finance.view";
    public const string FinanceManage = "finance.manage";
    public const string ExpenseApprove = "expense.approve";

    // برنامه هفتگی و دروس (فاز ۳)
    public const string ScheduleView = "schedule.view";
    public const string ScheduleManage = "schedule.manage";

    // ---------- Phase 3: بلوغ محصول ----------
    /// <summary>مشاهده مدارک و فایل‌های مرتبط</summary>
    public const string DocumentView = "document.view";
    /// <summary>مدیریت مدارک (بارگذاری/تأیید/رد/نسخه‌ها)</summary>
    public const string DocumentManage = "document.manage";
    /// <summary>تعریف/تصحیح تکالیف و انتشار نتایج</summary>
    public const string HomeworkManage = "homework.manage";
    /// <summary>
    /// OR-06.2 TASK 01: مجوز مستقل «تفویض تصحیح تکلیف» — مدیر/کادر می‌تواند برای یک تکلیف مشخص،
    /// معلمی را که آن درس/کلاس را تدریس نمی‌کند ولی مجاز به تصحیح است، به‌صورت صریح و محدود
    /// (با تاریخ انقضا و دلیل + Audit) تفویض کند. این مجوز فقط ثبت تفویض را کنترل می‌کند؛
    /// معلمِ تفویض‌گرفته اجازهٔ تصحیح همان تکلیف را دارد و همین در Audit ثبت می‌شود.
    /// </summary>
    public const string HomeworkGradeDelegate = "homework.grade.delegate";
    /// <summary>انتشار و مدیریت محتوای آموزشی</summary>
    public const string ContentManage = "content.manage";
    /// <summary>مدیریت جلسات کلاس مجازی (معلم: جلسات خود؛ مدیر: همه)</summary>
    public const string VirtualClassManage = "virtualclass.manage";
    /// <summary>مدیریت تنظیمات سرورهای کلاس مجازی (فنی)</summary>
    public const string VirtualClassServerManage = "virtualclass.server.manage";
    /// <summary>مشاهده تقویم مدرسه</summary>
    public const string CalendarView = "calendar.view";
    /// <summary>مدیریت رویدادهای تقویم</summary>
    public const string CalendarManage = "calendar.manage";
    /// <summary>تولید گزارش‌ها و چاپ/PDF</summary>
    public const string ReportPrint = "report.print";

    /// <summary>نگاشت پیش‌فرض نقش→مجوزها؛ قابل تغییر از پنل مدیریت (Seed اولیه).</summary>
    public static Dictionary<string, string[]> DefaultRolePermissions => new()
    {
        [AppRoles.SchoolAdmin] =
        [
            SchoolManage, AcademicYearManage, UserManage, RoleAssign, ErrorPanelView, AuditView, ScheduleManage, ScheduleView,
            StudentView, StudentCreate, StudentEdit, StudentDelete, StudentExport, StudentSensitiveView,
            StudentDisciplineView, StudentDisciplineManage,
            GuardianView, GuardianCreate, GuardianEdit, GuardianDelete,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            StaffView, StaffManage,
            AttendanceView, AttendanceManage, GradingView, GradingManage,
            FinanceView, FinanceManage, ExpenseApprove,
            DocumentView, DocumentManage, HomeworkManage, HomeworkGradeDelegate, ContentManage,
            VirtualClassManage, VirtualClassServerManage, CalendarView, CalendarManage, ReportPrint,
            AdmissionAssessmentView, AdmissionAssessmentPolicyManage, AdmissionInterviewSchedule, AdmissionInterviewConduct,
            AdmissionExamManage, AdmissionExamScoreEntry, AdmissionExamResultApprove, AdmissionExamResultCorrect, AdmissionDecisionMake, AdmissionDecisionWaive,
        ],
        [AppRoles.Principal] =
        [
            SchoolManage, AcademicYearManage, AuditView, ScheduleManage, ScheduleView,
            StudentView, StudentCreate, StudentEdit, StudentExport, StudentSensitiveView,
            StudentDisciplineView, StudentDisciplineManage,
            GuardianView, GuardianCreate, GuardianEdit,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            StaffView,
            AttendanceView, AttendanceManage, GradingView, GradingManage,
            FinanceView, FinanceManage, ExpenseApprove,
            DocumentView, DocumentManage, HomeworkManage, HomeworkGradeDelegate, ContentManage,
            VirtualClassManage, CalendarView, CalendarManage, ReportPrint,
            AdmissionAssessmentView, AdmissionInterviewConduct, AdmissionDecisionMake, AdmissionDecisionWaive,
        ],
        [AppRoles.DeputyEducation] =
        [
            ScheduleManage, ScheduleView,
            StudentView, StudentCreate, StudentEdit, StudentExport,
            GuardianView, GuardianCreate, GuardianEdit,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            AttendanceView, AttendanceManage, GradingView, GradingManage,
            DocumentView, DocumentManage, HomeworkManage, HomeworkGradeDelegate, ContentManage,
            VirtualClassManage, CalendarView, CalendarManage, ReportPrint,
            AdmissionAssessmentView, AdmissionAssessmentPolicyManage, AdmissionInterviewSchedule, AdmissionInterviewConduct,
            AdmissionExamManage, AdmissionExamScoreEntry, AdmissionExamResultApprove, AdmissionDecisionMake,
        ],
        [AppRoles.DeputyDisciplinary] =
        [
            StudentView, GuardianView, ClassroomView, AttendanceView,
            DocumentView, CalendarView,
            StudentDisciplineView, StudentDisciplineManage,
        ],
        [AppRoles.Teacher] =
        [
            StudentView, ClassroomView, AttendanceView, AttendanceManage, GradingView, GradingManage, ScheduleView,
            DocumentView, HomeworkManage, ContentManage, VirtualClassManage, CalendarView, ReportPrint,
        ],
        [AppRoles.Counselor] =
        [
            StudentView, StudentSensitiveView, GuardianView, AttendanceView,
            DocumentView, CalendarView,
            StudentDisciplineView,
            AdmissionAssessmentView, AdmissionInterviewConduct,
        ],
        [AppRoles.FinancialOfficer] =
        [
            StudentView, GuardianView, GuardianCreate, GuardianEdit,
            FinanceView, FinanceManage,
            DocumentView, ReportPrint,
        ],
        [AppRoles.ExecutiveStaff] =
        [
            StudentView, GuardianView, ClassroomView, AttendanceView,
            DocumentView, CalendarView, ReportPrint,
        ],
        [AppRoles.Parent] = [],
        [AppRoles.Student] = [],
    };
}