using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class MessagesController(SchoolYarDbContext db) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, int pageSize = 25, bool unreadOnly = false)
    {
        if (UserId is null) return NotFound();
        var uid = UserId.Value;
        page = Math.Max(1, page);

        var query = db.Messages.AsNoTracking().Where(m => m.RecipientUserId == uid);
        if (unreadOnly) query = query.Where(m => !m.IsRead);

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(m => m.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();
        var rows = items.Select(m => new MessageListRow
        {
            Id = m.Id,
            Title = m.Title,
            Body = m.Body,
            TypeFa = m.Type switch
            {
                Domain.Entities.MessageType.Task => "وظیفه",
                Domain.Entities.MessageType.Security => "امنیتی",
                _ => "سیستمی",
            },
            LinkUrl = m.LinkUrl,
            CreatedAtJalali = Domain.Services.PersianDateHelper.ToJalaliDateTimeString(m.CreatedAt),
            IsRead = m.IsRead,
        }).ToList();

        var model = new PagedListViewModel<MessageListRow> { Items = rows, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["UnreadOnly"] = unreadOnly;
        ViewData["TotalCount"] = total;
        ViewData["Page"] = page;
        ViewData["PageSize"] = pageSize;
        ViewData["PagerBaseUrl"] = Url.Action("Index", "Messages");
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(Guid id)
    {
        if (UserId is null) return NotFound();
        var message = await db.Messages.FirstOrDefaultAsync(m => m.Id == id && m.RecipientUserId == UserId.Value);
        if (message is not null && !message.IsRead)
        {
            message.IsRead = true;
            message.ReadAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        if (UserId is null) return NotFound();
        var uid = UserId.Value;
        await db.Messages.Where(m => m.RecipientUserId == uid && !m.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.IsRead, true)
                .SetProperty(m => m.ReadAt, DateTime.UtcNow));
        TempData["Success"] = "همه پیام‌ها خوانده‌شده علامت خورد.";
        return RedirectToAction(nameof(Index));
    }
}