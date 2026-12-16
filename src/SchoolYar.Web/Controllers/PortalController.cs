using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class PortalController(SchoolYarDbContext db) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    /// <summary>پنل معلم: برنامه هفتگی تدریس و کلاس‌های من (از طریق لینک StaffMember.UserId).</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index()
    {
        var uid = UserId;
        var staff = uid is null
            ? null
            : await db.StaffMembers.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        ViewData["TeacherName"] = staff is null ? null : staff.FirstName + " " + staff.LastName;

        List<ScheduleSlot> slots = [];
        if (staff is not null)
        {
            slots = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.TeacherStaffId == staff.Id)
                .Include(s => s.Subject).Include(s => s.Classroom)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .ToListAsync();
        }
        return View(slots);
    }
}