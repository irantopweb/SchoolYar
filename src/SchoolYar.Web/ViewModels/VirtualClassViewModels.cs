namespace SchoolYar.Web.ViewModels;

/// <summary>
/// فرم ایجاد کلاس مجازی (/VirtualClass/CreateSession) — فهرست‌های وابسته با دادهٔ واقعی.
/// جایگزین ViewData dynamic (ریشهٔ خالی بودن فهرست کلاس/درس/معلم/سرور).
/// </summary>
public sealed class CreateSessionViewModel
{
    public List<VcClassOption> Classrooms { get; set; } = [];
    public List<VcSubjectOption> Subjects { get; set; } = [];
    public List<VcTeacherOption> Teachers { get; set; } = [];
    public List<VcServerOption> Servers { get; set; } = [];

    /// <summary>پایه‌های یکتا کلاس‌های در دسترس (فیلتر زنجیره‌ای پایه→کلاس).</summary>
    public List<int> GradeLevels { get; set; } = [];

    /// <summary>آیا هیچ سرور BigBlueButton فعالی پیکربندی نشده؟ (نمایش پیام + لینک تنظیمات)</summary>
    public bool HasNoRealServer { get; set; }
    /// <summary>آیا کاربر فقط معلم است (نه مدیر)؟ برای معلم فقط کلاس/دروس مسئولش نمایش داده می‌شود.</summary>
    public bool IsTeacherOnly { get; set; }

    public string ClassroomsEmptyReason { get; set; } = string.Empty;
    public string SubjectsEmptyReason { get; set; } = string.Empty;
    public string TeachersEmptyReason { get; set; } = string.Empty;

    // مقادیر فرم
    public Guid? ClassroomId { get; set; }
    public Guid? SubjectId { get; set; }
    public Guid? TeacherStaffId { get; set; }
    public Guid? ServerId { get; set; }
    public string? Title { get; set; }
    /// <summary>تاریخ شمسی شروع (YYYY/MM/DD) — انتخاب با Persian Datepicker.</summary>
    public string StartDateJalali { get; set; } = string.Empty;
    /// <summary>ساعت شروع (HH:mm) به‌صورت لاتین برای پارس سمت سرور.</summary>
    public string StartTime { get; set; } = "08:00";
    /// <summary>مدت جلسه (دقیقه).</summary>
    public int DurationMinutes { get; set; } = 60;
}

public sealed class VcClassOption
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
}

public sealed class VcSubjectOption
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class VcTeacherOption
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class VcServerOption
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ProviderFa { get; set; } = string.Empty;
    /// <summary>آیا سرور واقعی (BigBlueButton) است یا شبیه‌ساز توسعه؟</summary>
    public bool IsReal { get; set; }
}

/// <summary>جزئیات جلسهٔ مجازی (چرخه عمر) — برای صفحهٔ /VirtualClass/Details/{id}.</summary>
public sealed class SessionDetailsViewModel
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public string? SubjectName { get; set; }
    public string? TeacherName { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string Badge { get; set; } = string.Empty;
    public string ProviderFa { get; set; } = string.Empty;
    public string StartJalali { get; set; } = string.Empty;
    public string? EndJalali { get; set; }
    public string? DurationFa { get; set; }
    public bool TeacherJoined { get; set; }
    public string? FailureReason { get; set; }
    public bool IsClosed => StatusFa is "پایان‌یافته" or "لغوشده" or "ناموفق";
    public List<SessionParticipantRow> Participants { get; set; } = [];
    public List<SessionRecordingRow> Recordings { get; set; } = [];
    public bool CanManage { get; set; }
}

public sealed class SessionParticipantRow
{
    public string Name { get; set; } = string.Empty;
    public string RoleFa { get; set; } = string.Empty;
    public string JoinedJalali { get; set; } = string.Empty;
    public string? LeftJalali { get; set; }
    public string? DurationFa { get; set; }
}

public sealed class SessionRecordingRow
{
    public string RecordingId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}