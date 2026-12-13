using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class ErrorsController(SchoolYarDbContext db) : Controller
{
    [HttpGet]
    [HasPermission(Permissions.ErrorPanelView)]
    public async Task<IActionResult> Index(string? errorId, string? status, int page = 1, int pageSize = 25)
    {
        pageSize = PagedListViewModel<ErrorListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);
        var query = db.ErrorLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(errorId) && Guid.TryParse(errorId, out var eid))
            query = query.Where(e => e.ErrorId == eid);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ErrorStatus>(status, out var st))
            query = query.Where(e => e.Status == st);
        var total = await query.CountAsync();
        var entities = await query
            .OrderByDescending(e => e.OccurredAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();
        var items = entities.Select(e => new ErrorListRow
        {
            Id = e.Id,
            ErrorId = e.ErrorId,
            OccurredAtJalali = PersianDateHelper.ToJalaliDateTimeString(e.OccurredAt),
            ExceptionType = e.ExceptionType,
            Message = e.Message,
            Path = e.Path,
            StatusFa = e.Status switch { ErrorStatus.New => "جدید", ErrorStatus.Investigating => "در بررسی", _ => "رفع‌شده" },
            StatusKey = e.Status.ToString(),
        }).ToList();
        var model = new PagedListViewModel<ErrorListRow> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["TotalCount"] = total;
        ViewData["Page"] = page;
        ViewData["PageSize"] = pageSize;
        ViewData["PagerBaseUrl"] = Url.Action("Index", "Errors");
        ViewData["Query"] = new ListQueryParameters { Search = errorId, Status = status };
        return View(model);
    }

    [HttpPost]
    [HasPermission(Permissions.ErrorPanelView)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(long id, ErrorStatus status, string? note)
    {
        var entry = await db.ErrorLogs.FirstOrDefaultAsync(e => e.Id == id);
        if (entry is null) return NotFound();
        entry.Status = status;
        entry.ResolutionNote = note?.Trim();
        if (status == ErrorStatus.Resolved) entry.ResolvedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Success"] = "وضعیت خطا به‌روزرسانی شد.";
        return RedirectToAction(nameof(Index));
    }
}

public class ErrorListRow
{
    public long Id { get; set; }
    public Guid ErrorId { get; set; }
    public string OccurredAtJalali { get; set; } = string.Empty;
    public string ExceptionType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Path { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusKey { get; set; } = string.Empty;
}