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

    /// <summary>نگاشت پیش‌فرض نقش→مجوزها؛ قابل تغییر از پنل مدیریت (Seed اولیه).</summary>
    public static Dictionary<string, string[]> DefaultRolePermissions => new()
    {
        [AppRoles.SchoolAdmin] =
        [
            SchoolManage, AcademicYearManage, UserManage, RoleAssign, ErrorPanelView, AuditView, ScheduleManage, ScheduleView,
            StudentView, StudentCreate, StudentEdit, StudentDelete, StudentExport, StudentSensitiveView,
            GuardianView, GuardianCreate, GuardianEdit, GuardianDelete,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            StaffView, StaffManage,
            AttendanceView, AttendanceManage, GradingView, GradingManage,
            FinanceView, FinanceManage, ExpenseApprove,
        ],
        [AppRoles.Principal] =
        [
            SchoolManage, AcademicYearManage, AuditView, ScheduleManage, ScheduleView,
            StudentView, StudentCreate, StudentEdit, StudentExport, StudentSensitiveView,
            GuardianView, GuardianCreate, GuardianEdit,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            StaffView,
            AttendanceView, AttendanceManage, GradingView, GradingManage,
            FinanceView, FinanceManage, ExpenseApprove,
        ],
        [AppRoles.DeputyEducation] =
        [
            ScheduleManage, ScheduleView,
            StudentView, StudentCreate, StudentEdit, StudentExport,
            GuardianView, GuardianCreate, GuardianEdit,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            AttendanceView, AttendanceManage, GradingView, GradingManage,
        ],
        [AppRoles.DeputyDisciplinary] =
        [
            StudentView, GuardianView, ClassroomView, AttendanceView,
        ],
        [AppRoles.Teacher] =
        [
            StudentView, ClassroomView, AttendanceView, AttendanceManage, GradingView, GradingManage, ScheduleView,
        ],
        [AppRoles.Counselor] =
        [
            StudentView, StudentSensitiveView, GuardianView, AttendanceView,
        ],
        [AppRoles.FinancialOfficer] =
        [
            StudentView, GuardianView, GuardianCreate, GuardianEdit,
            FinanceView, FinanceManage,
        ],
        [AppRoles.ExecutiveStaff] =
        [
            StudentView, GuardianView, ClassroomView, AttendanceView,
        ],
        [AppRoles.Parent] = [],
        [AppRoles.Student] = [],
    };
}