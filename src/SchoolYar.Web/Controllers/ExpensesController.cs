using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class ExpensesController(
    SchoolYarDbContext db,
    IAuditService auditService,
    IMessageService messageService,
    IPermissionEvaluator permissionEvaluator,
    UserManager<ApplicationUser> userManager) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    // ---------- فهرست هزینه‌ها ----------
    [HttpGet]
    [HasPermission(Permissions.FinanceView)]
    public async Task<IActionResult> Index(string? status, int page = 1, int pageSize = 25)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        pageSize = PagedListViewModel<ExpenseRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);

        var pendingTotal = await db.Expenses
            .Where(e => e.SchoolId == sid && e.Status == ExpenseStatus.PendingApproval)
            .SumAsync(e => e.Amount);
        var approvedTotal = await db.Expenses
            .Where(e => e.SchoolId == sid && (e.Status == ExpenseStatus.Approved || e.Status == ExpenseStatus.Paid))
            .SumAsync(e => e.Amount);

        var query = db.Expenses.AsNoTracking().Where(e => e.SchoolId == sid);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ExpenseStatus>(status, out var statusEnum))
            query = query.Where(e => e.Status == statusEnum);

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new { e.Id, e.Title, e.Category, e.Amount, e.Date, e.Status })
            .ToListAsync();

        var user = await userManager.GetUserAsync(User);
        var canApprove = user is not null &&
            await permissionEvaluator.HasPermissionAsync(user.Id, Permissions.ExpenseApprove, user.ActiveRole);

        var model = new ExpenseListViewModel
        {
            PendingTotal = pendingTotal,
            ApprovedTotal = approvedTotal,
            Status = status,
            Page = page,
            PageSize = pageSize,
            TotalCount = total,
            CanApprove = canApprove,
            StatusOptions = Enum.GetValues<ExpenseStatus>()
                .Select(s => new SelectListItem(Expense.StatusFa(s), s.ToString(), s.ToString() == status)).ToList(),
            Expenses = rows.Select(e => new ExpenseRow
            {
                Id = e.Id,
                Title = e.Title,
                CategoryFa = Expense.CategoryFa(e.Category),
                Amount = e.Amount,
                DateJalali = PersianDateHelper.ToJalaliString(e.Date),
                StatusFa = Expense.StatusFa(e.Status),
                StatusKey = e.Status.ToString(),
                BadgeClass = FinanceRules.ExpenseBadgeClass(e.Status),
            }).ToList(),
        };
        return View(model);
    }

    // ---------- فرم ثبت هزینه ----------
    [HttpGet]
    [HasPermission(Permissions.FinanceManage)]
    public IActionResult Create() => View("Form", new ExpenseFormViewModel
    {
        CategoryOptions = Enum.GetValues<ExpenseCategory>()
            .Select(c => new SelectListItem(Expense.CategoryFa(c), c.ToString())).ToList(),
        DateJalali = PersianDateHelper.ToJalaliString(PersianDateHelper.TodayInTimeZone()),
    });

    [HttpPost]
    [HasPermission(Permissions.FinanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ExpenseFormViewModel model)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        if (!TryParseDay(model.DateJalali, out var day))
        {
            ModelState.AddModelError(nameof(model.DateJalali), "تاریخ شمسی معتبر نیست. مثال: 1404/09/20");
            model.CategoryOptions = Enum.GetValues<ExpenseCategory>()
                .Select(c => new SelectListItem(Expense.CategoryFa(c), c.ToString())).ToList();
            return View("Form", model);
        }

        var expense = new Expense
        {
            SchoolId = sid.Value,
            Category = model.Category,
            Title = model.Title.Trim(),
            Amount = model.Amount,
            Date = day,
            Description = model.Description?.Trim(),
            Status = ExpenseStatus.PendingApproval,
            RequestedByUserId = UserId,
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(Expense), expense.Id.ToString(), AuditAction.Create,
            summaryFa: $"هزینه «{expense.Title}» به مبلغ {expense.Amount:N0} ریال ثبت شد (در انتظار تأیید).",
            schoolId: sid);

        var admins = await db.UserSchoolRoles
            .Where(r => r.SchoolId == sid && r.IsActive && r.Role == AppRoles.SchoolAdmin)
            .Select(r => r.UserId).Distinct().ToListAsync();
        foreach (var adminId in admins)
            await messageService.SendAsync(sid.Value, adminId, "هزینه جدید در انتظار تأیید",
                $"هزینه «{expense.Title}» به مبلغ {expense.Amount:N0} ریال ثبت شد و منتظر تأیید شماست.",
                MessageType.Task, "/Expenses", $"expense-pending-{expense.Id}");

        TempData["Success"] = "هزینه ثبت شد و برای تأیید ارسال گردید.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- تأیید / رد هزینه ----------
    [HttpPost]
    [HasPermission(Permissions.ExpenseApprove)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id, bool approve, string? note)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var expense = await db.Expenses.FirstOrDefaultAsync(e => e.SchoolId == sid && e.Id == id);
        if (expense is null) return NotFound();

        var from = expense.Status;
        var to = approve ? ExpenseStatus.Approved : ExpenseStatus.Rejected;
        if (!Expense.CanTransition(from, to))
        {
            TempData["Error"] = $"تغییر وضعیت از «{Expense.StatusFa(from)}» به «{Expense.StatusFa(to)}» مجاز نیست.";
            return RedirectToAction(nameof(Index));
        }

        expense.Status = to;
        expense.ApprovedByUserId = UserId;
        expense.ApprovedAt = DateTime.UtcNow;
        expense.ApprovalNote = note?.Trim();
        await db.SaveChangesAsync();

        await auditService.LogStatusChangeAsync(nameof(Expense), id.ToString(),
            Expense.StatusFa(from), Expense.StatusFa(to), schoolId: sid,
            summaryFa: $"هزینه «{expense.Title}» {(approve ? "تأیید" : "رد")} شد.");

        if (expense.RequestedByUserId is Guid requesterId)
            await messageService.SendAsync(sid.Value, requesterId,
                approve ? "هزینه تأیید شد" : "هزینه رد شد",
                $"هزینه «{expense.Title}» {(approve ? "تأیید شد؛ آماده پرداخت." : $"رد شد.{(note is null ? "" : $" دلیل: {note}")}")}",
                MessageType.System, "/Expenses", $"expense-{expense.Id}-{to}");

        TempData["Success"] = approve ? "هزینه تأیید شد." : "هزینه رد شد.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- ثبت پرداخت هزینه ----------
    [HttpPost]
    [HasPermission(Permissions.FinanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var expense = await db.Expenses.FirstOrDefaultAsync(e => e.SchoolId == sid && e.Id == id);
        if (expense is null) return NotFound();

        if (!Expense.CanTransition(expense.Status, ExpenseStatus.Paid))
        {
            TempData["Error"] = "فقط هزینه‌های تأییدشده قابل پرداخت هستند.";
            return RedirectToAction(nameof(Index));
        }

        expense.Status = ExpenseStatus.Paid;
        expense.PaidAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await auditService.LogStatusChangeAsync(nameof(Expense), id.ToString(),
            Expense.StatusFa(ExpenseStatus.Approved), Expense.StatusFa(ExpenseStatus.Paid), schoolId: sid,
            summaryFa: $"هزینه «{expense.Title}» پرداخت شد.");

        TempData["Success"] = "هزینه پرداخت شد.";
        return RedirectToAction(nameof(Index));
    }

    private static bool TryParseDay(string? input, out DateTime day)
    {
        // فقط شمسی یا ISO میلادی سخت‌گیرانه؛ سال‌های غیرممکن (مثل ۷۸۴) و قالب‌های مبهم رد می‌شوند
        if (PersianDateHelper.TryParseJalali(input, out var jalali)) { day = jalali.Date; return true; }
        if (PersianDateHelper.TryParseGregorianIsoDay(input, out var iso)) { day = iso; return true; }
        day = PersianDateHelper.TodayInTimeZone();
        return false;
    }
}