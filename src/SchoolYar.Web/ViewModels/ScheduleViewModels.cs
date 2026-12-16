using Microsoft.AspNetCore.Mvc.Rendering;

namespace SchoolYar.Web.ViewModels;

/// <summary>فرم درس.</summary>
public class SubjectFormViewModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public int WeeklyHours { get; set; } = 4;
    public bool IsActive { get; set; } = true;
}

public class SubjectRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public int WeeklyHours { get; set; }
    public int SlotCount { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>فرم یک زنگ از برنامه هفتگی.</summary>
public class ScheduleSlotFormViewModel
{
    public Guid? Id { get; set; }
    public Guid ClassroomId { get; set; }
    public Guid SubjectId { get; set; }
    public Guid? TeacherStaffId { get; set; }
    public int DayOfWeek { get; set; }
    public int PeriodIndex { get; set; }
    public string? Room { get; set; }

    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public List<SelectListItem> SubjectOptions { get; set; } = [];
    public List<SelectListItem> TeacherOptions { get; set; } = [];
}

/// <summary>یک سلول از شبکه هفتگی.</summary>
public class ScheduleCellViewModel
{
    public Guid? SlotId { get; set; }
    public string SubjectName { get; set; } = string.Empty;
    public string? TeacherName { get; set; }
    public string? Room { get; set; }
}