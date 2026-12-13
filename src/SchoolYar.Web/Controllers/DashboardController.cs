using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class DashboardController(SchoolYarDbContext db, UserManager<ApplicationUser> userManager) : Controller
{
    /// <summary>داشبورد تخصصی بر اساس نقش فعال؛ داده‌ها فقط از پایگاه داده واقعی (بند 11).</summary>
    public async Task<IActionResult> Index()
    {
        var user = await userManager.GetUserAsync(User);
        var schoolId = CurrentSchoolId();
        var role = user?.ActiveRole ?? string.Empty;

        var model = new DashboardViewModel
        {
            ActiveRole = role,
            SchoolName = schoolId is null
                ? "پلتفرم"
                : (await db.Schools.Where(s => s.SchoolId == schoolId).Select(s => s.Name).FirstOrDefaultAsync()) ?? "—",
        };

        if (schoolId is null)
        {
            // نمای پلتفرم: تعداد مدارس و فعال‌ها
            model.StudentCount = await db.Students.IgnoreQueryFilters().CountAsync();
            return View(model);
        }

        var sid = schoolId.Value;
        model.StudentCount = await db.Students.CountAsync(s => s.SchoolId == sid && s.Status == StudentStatus.Active);
        model.GuardianCount = await db.Guardians.CountAsync(g => g.SchoolId == sid && g.IsActive);
        model.StaffCount = await db.StaffMembers.CountAsync(s => s.SchoolId == sid && s.IsActive);
        model.UnreadMessageCount = await db.Messages.CountAsync(m => m.RecipientUserId == user!.Id && !m.IsRead);

        var currentYear = await db.AcademicYears.Where(y => y.SchoolId == sid && y.IsCurrent).Select(y => y.Id).FirstOrDefaultAsync();
        model.ClassroomCount = await db.Classrooms.CountAsync(c => c.SchoolId == sid && c.IsActive
            && (!currentYear.Equals(default(Guid)) || c.AcademicYearId == currentYear));

        // اقدامات موردنیاز: درخواست‌های پذیرش در انتظار بررسی (بند 11.03)
        var pendingAdmissions = await db.AdmissionRequests
            .Where(a => a.SchoolId == sid && (a.Status == AdmissionStatus.Submitted || a.Status == AdmissionStatus.UnderReview))
            .OrderBy(a => a.StatusChangedAt)
            .Take(5)
            .Select(a => new DashboardActionItem(
                $"درخواست پذیرش: {a.ApplicantFirstName} {a.ApplicantLastName}",
                $"وضعیت: {Domain.Entities.AdmissionWorkflow.ToFa(a.Status)} — پایه {a.DesiredGrade}",
                $"/Admissions/Details/{a.Id}",
                a.Status == AdmissionStatus.Submitted ? "high" : "normal"))
            .ToListAsync();
        model.PendingAdmissionCount = await db.AdmissionRequests
            .CountAsync(a => a.SchoolId == sid && a.Status != AdmissionStatus.Enrolled && a.Status != AdmissionStatus.Rejected);
        model.MyActions.AddRange(pendingAdmissions);

        if (await HasStudentPermission(user!.Id))
        {
            model.StudentsByGrade = await db.Classrooms
                .Where(c => c.SchoolId == sid && c.IsActive)
                .GroupJoin(
                    db.Students.Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active),
                    c => c.Id, s => s.ClassroomId,
                    (c, students) => new { c.Name, Count = students.Count() })
                .Select(x => new ChartSeriesPoint(x.Name, x.Count))
                .ToListAsync();

            var weekAgo = DateTime.UtcNow.AddDays(-7);
            model.AdmissionsTrend = await db.AdmissionRequests
                .Where(a => a.SchoolId == sid && a.CreatedAt >= weekAgo)
                .GroupBy(a => a.CreatedAt.Date)
                .Select(g => new ChartSeriesPoint(g.Key.ToString("MM-dd"), g.Count()))
                .ToListAsync();
        }

        return View(model);
    }

    private async Task<bool> HasStudentPermission(Guid userId)
    {
        var role = (await db.Users.Where(u => u.Id == userId).Select(u => u.ActiveRole).FirstOrDefaultAsync()) ?? "";
        var perms = await db.RolePermissions.Where(rp => rp.Role == role).Select(rp => rp.Permission).ToListAsync();
        return perms.Contains("student.view");
    }

    private Guid? CurrentSchoolId()
    {
        var value = User.FindFirst("school_id")?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}