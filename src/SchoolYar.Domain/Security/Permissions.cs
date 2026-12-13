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

    /// <summary>نگاشت پیش‌فرض نقش→مجوزها؛ قابل تغییر از پنل مدیریت (Seed اولیه).</summary>
    public static Dictionary<string, string[]> DefaultRolePermissions => new()
    {
        [AppRoles.SchoolAdmin] =
        [
            SchoolManage, AcademicYearManage, UserManage, RoleAssign, ErrorPanelView, AuditView,
            StudentView, StudentCreate, StudentEdit, StudentDelete, StudentExport, StudentSensitiveView,
            GuardianView, GuardianCreate, GuardianEdit, GuardianDelete,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            StaffView, StaffManage,
        ],
        [AppRoles.Principal] =
        [
            SchoolManage, AcademicYearManage, AuditView,
            StudentView, StudentCreate, StudentEdit, StudentExport, StudentSensitiveView,
            GuardianView, GuardianCreate, GuardianEdit,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
            StaffView,
        ],
        [AppRoles.DeputyEducation] =
        [
            StudentView, StudentCreate, StudentEdit, StudentExport,
            GuardianView, GuardianCreate, GuardianEdit,
            ClassroomView, ClassroomManage,
            AdmissionView, AdmissionCreate, AdmissionProcess,
        ],
        [AppRoles.DeputyDisciplinary] =
        [
            StudentView, GuardianView, ClassroomView,
        ],
        [AppRoles.Teacher] =
        [
            StudentView, ClassroomView,
        ],
        [AppRoles.Counselor] =
        [
            StudentView, StudentSensitiveView, GuardianView,
        ],
        [AppRoles.FinancialOfficer] =
        [
            StudentView, GuardianView, GuardianCreate, GuardianEdit,
        ],
        [AppRoles.ExecutiveStaff] =
        [
            StudentView, GuardianView, ClassroomView,
        ],
        [AppRoles.Parent] = [],
        [AppRoles.Student] = [],
    };
}