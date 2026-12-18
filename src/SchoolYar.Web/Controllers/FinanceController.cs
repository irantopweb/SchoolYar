using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class FinanceController(
    SchoolYarDbContext db,
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    // ---------- فهرست صورت‌حساب‌ها + شاخص‌های مالی ----------
    [HttpGet]
    [HasPermission(Permissions.FinanceView)]
    public async Task<IActionResult> Index(string? search, string? status, int page = 1, int pageSize = 25)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        pageSize = PagedListViewModel<InvoiceListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);
        var today = PersianDateHelper.TodayInTimeZone();

        // شاخص‌ها
        var totalCollected = await db.Payments.Where(p => p.SchoolId == sid).SumAsync(p => p.Amount);
        var totalBilled = await db.TuitionInvoices
            .Where(i => i.SchoolId == sid && i.Status != InvoiceStatus.Cancelled)
            .SumAsync(i => i.TotalAmount);
        var overdueAmount = await db.Installments
            .Where(i => i.SchoolId == sid && i.Status == InstallmentStatus.Pending && i.DueDate < today)
            .SumAsync(i => i.Amount);
        var overdueInvoiceCount = await db.Installments
            .Where(i => i.SchoolId == sid && i.Status == InstallmentStatus.Pending && i.DueDate < today)
            .Select(i => i.InvoiceId).Distinct().CountAsync();

        var query = db.TuitionInvoices.AsNoTracking().Where(i => i.SchoolId == sid);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(i => i.Student.FirstName.Contains(s) || i.Student.LastName.Contains(s)
                || i.Student.FileNumber.Contains(s));
        }
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<InvoiceStatus>(status, out var statusEnum))
            query = query.Where(i => i.Status == statusEnum);

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(i => i.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(i => new
            {
                i.Id,
                StudentName = i.Student.FirstName + " " + i.Student.LastName,
                i.Student.FileNumber,
                i.TotalAmount,
                PaidAmount = i.Payments.Where(p => !p.IsDeleted).Sum(p => p.Amount),
                i.Status,
                i.Description,
            })
            .ToListAsync();

        var model = new FinanceIndexViewModel
        {
            TotalCollected = totalCollected,
            TotalReceivable = Math.Max(0, totalBilled - totalCollected),
            OverdueAmount = overdueAmount,
            OverdueInvoiceCount = overdueInvoiceCount,
            Status = status,
            Search = search,
            Page = page,
            PageSize = pageSize,
            TotalCount = total,
            StatusOptions = Enum.GetValues<InvoiceStatus>()
                .Select(s => new SelectListItem(FinanceRules.ToFa(s), s.ToString(), s.ToString() == status)).ToList(),
            Invoices = rows.Select(r => new InvoiceListRow
            {
                Id = r.Id,
                StudentName = r.StudentName,
                FileNumber = r.FileNumber,
                TotalAmount = r.TotalAmount,
                PaidAmount = r.PaidAmount,
                Balance = r.TotalAmount - r.PaidAmount,
                StatusFa = FinanceRules.ToFa(r.Status),
                StatusKey = r.Status.ToString(),
                BadgeClass = FinanceRules.InvoiceBadgeClass(r.Status),
                Description = r.Description,
            }).ToList(),
        };
        // Phase 4 §13: صفحه‌بندی سمت سرور با.partial مشترک _Pager و حفظ فیلترها/جست‌وجو
        ViewData["Query"] = new SchoolYar.Web.ViewModels.ListQueryParameters
        {
            Search = search, SortBy = "", SortDescending = false,
            Page = page, PageSize = pageSize, Status = status,
        };
        ViewData["Page"] = page;
        ViewData["PageSize"] = pageSize;
        ViewData["TotalCount"] = total;
        ViewData["PagerBaseUrl"] = Url.Action("Index", "Finance") ?? "/Finance";
        return View(model);
    }

    // ---------- جزئیات صورت‌حساب (اقساط + پرداخت‌ها) ----------
    [HttpGet]
    [HasPermission(Permissions.FinanceView)]
    public async Task<IActionResult> Details(Guid id)
    {
        var invoice = await db.TuitionInvoices
            .Include(i => i.Student)
            .Include(i => i.Installments)
            .Include(i => i.Payments)
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id);
        if (invoice is null) return NotFound();

        var paid = invoice.Payments.Where(p => !p.IsDeleted).Sum(p => p.Amount);
        var model = new InvoiceDetailViewModel
        {
            Invoice = invoice,
            StudentName = invoice.Student.FirstName + " " + invoice.Student.LastName,
            FileNumber = invoice.Student.FileNumber,
            PaidAmount = paid,
            Balance = invoice.TotalAmount - paid,
            Installments = invoice.Installments.OrderBy(x => x.Sequence).ToList(),
            Payments = invoice.Payments.OrderByDescending(p => p.PaidAt).ToList(),
            MethodOptions = Enum.GetValues<PaymentMethod>()
                .Select(m => new SelectListItem(Payment.MethodFa(m), m.ToString())).ToList(),
        };
        return View(model);
    }

    // ---------- فرم صدور صورت‌حساب ----------
    [HttpGet]
    [HasPermission(Permissions.FinanceManage)]
    public async Task<IActionResult> Create() => View("Form", await BuildInvoiceFormAsync());

    [HttpPost]
    [HasPermission(Permissions.FinanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(InvoiceFormViewModel model)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var student = await db.Students.FirstOrDefaultAsync(s => s.SchoolId == sid && s.Id == model.StudentId);
        if (student is null)
        {
            ModelState.AddModelError(nameof(model.StudentId), "دانش‌آموز یافت نشد.");
            return await FormWithErrorAsync(model);
        }

        // سال تحصیلی: انتخاب کاربر یا سال جاری
        Guid yearId;
        if (model.AcademicYearId is Guid ay) yearId = ay;
        else
        {
            var current = await db.AcademicYears.Where(y => y.SchoolId == sid && y.IsCurrent)
                .Select(y => y.Id).FirstOrDefaultAsync();
            if (current == default)
            {
                ModelState.AddModelError(string.Empty, "سال تحصیلی فعال وجود ندارد.");
                return await FormWithErrorAsync(model);
            }
            yearId = current;
        }

        if (!TryParseDay(model.FirstDueDateJalali, out var firstDue))
        {
            ModelState.AddModelError(nameof(model.FirstDueDateJalali), "تاریخ شمسی معتبر نیست. مثال: 1404/09/20");
            return await FormWithErrorAsync(model);
        }

        var invoice = new TuitionInvoice
        {
            SchoolId = sid.Value,
            StudentId = student.Id,
            AcademicYearId = yearId,
            TotalAmount = model.TotalAmount,
            InstallmentCount = model.InstallmentCount,
            Description = model.Description?.Trim(),
            Status = InvoiceStatus.Issued,
            IssuedAt = DateTime.UtcNow,
        };
        db.TuitionInvoices.Add(invoice);
        await db.SaveChangesAsync();

        // تولید اقساط
        var split = FinanceRules.SplitInstallments(model.TotalAmount, model.InstallmentCount, firstDue);
        foreach (var (seq, amount, due) in split)
        {
            db.Installments.Add(new Installment
            {
                SchoolId = sid.Value,
                InvoiceId = invoice.Id,
                Sequence = seq,
                Amount = amount,
                DueDate = due,
                Status = InstallmentStatus.Pending,
            });
        }
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(TuitionInvoice), invoice.Id.ToString(), AuditAction.Create,
            summaryFa: $"صورت‌حساب شهریه {invoice.TotalAmount:N0} برای «{student.FirstName} {student.LastName}» با {model.InstallmentCount} قسط صادر شد.",
            schoolId: sid);

        TempData["Success"] = "صورت‌حساب شهریه صادر شد.";
        return RedirectToAction(nameof(Details), new { id = invoice.Id });
    }

    private async Task<IActionResult> FormWithErrorAsync(InvoiceFormViewModel model)
    {
        var fresh = await BuildInvoiceFormAsync();
        fresh.StudentId = model.StudentId;
        fresh.AcademicYearId = model.AcademicYearId;
        fresh.TotalAmount = model.TotalAmount;
        fresh.InstallmentCount = model.InstallmentCount;
        fresh.Description = model.Description;
        fresh.FirstDueDateJalali = model.FirstDueDateJalali;
        return View("Form", fresh);
    }

    private async Task<InvoiceFormViewModel> BuildInvoiceFormAsync()
    {
        var sid = SchoolId;
        var model = new InvoiceFormViewModel
        {
            FirstDueDateJalali = PersianDateHelper.ToJalaliString(PersianDateHelper.TodayInTimeZone()),
        };
        if (sid is null) return model;

        model.StudentOptions = await db.Students
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new SelectListItem($"{s.FirstName} {s.LastName} ({s.FileNumber})", s.Id.ToString()))
            .ToListAsync();

        var years = await db.AcademicYears.Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent }).ToListAsync();
        model.YearOptions = years.Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.IsCurrent)).ToList();
        var current = years.FirstOrDefault(y => y.IsCurrent);
        if (current is not null) model.AcademicYearId = current.Id;
        return model;
    }

    private static bool TryParseDay(string? input, out DateTime day)
    {
        // فقط شمسی یا ISO میلادی سخت‌گیرانه؛ سال‌های غیرممکن (مثل ۷۸۴) و قالب‌های مبهم رد می‌شوند
        if (PersianDateHelper.TryParseJalali(input, out var jalali)) { day = jalali.Date; return true; }
        if (PersianDateHelper.TryParseGregorianIsoDay(input, out var iso)) { day = iso; return true; }
        day = PersianDateHelper.TodayInTimeZone();
        return false;
    }

    // ---------- ثبت پرداخت + تخصیص به اقساط ----------
    [HttpPost]
    [HasPermission(Permissions.FinanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment(RecordPaymentForm form)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var invoice = await db.TuitionInvoices
            .Include(i => i.Installments)
            .FirstOrDefaultAsync(i => i.SchoolId == sid && i.Id == form.InvoiceId);
        if (invoice is null) return NotFound();

        if (form.Amount <= 0)
        {
            TempData["Error"] = "مبلغ پرداخت باید بزرگ‌تر از صفر باشد.";
            return RedirectToAction(nameof(Details), new { id = invoice.Id });
        }

        if (!TryParseDay(form.PaidAtJalali, out var paidDay)) paidDay = PersianDateHelper.TodayInTimeZone();

        var payment = new Payment
        {
            SchoolId = sid.Value,
            InvoiceId = invoice.Id,
            Amount = form.Amount,
            PaidAt = paidDay,
            Method = form.Method,
            Reference = string.IsNullOrWhiteSpace(form.Reference) ? null : form.Reference.Trim(),
            Description = string.IsNullOrWhiteSpace(form.Description) ? null : form.Description.Trim(),
            ReceivedByUserId = UserId,
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();

        // تخصیص پرداخت به اقساط پرداخت‌نشده به‌ترتیب شماره
        var today = PersianDateHelper.TodayInTimeZone();
        var unpaidList = invoice.Installments
            .Where(x => x.Status == InstallmentStatus.Pending)
            .OrderBy(x => x.Sequence)
            .ToList();
        var settledSeqs = FinanceRules.ComputeSettledSequences(
            unpaidList.Select(x => (x.Sequence, x.Amount)), form.Amount);
        foreach (var inst in unpaidList.Where(x => settledSeqs.Contains(x.Sequence)))
        {
            inst.Status = InstallmentStatus.Paid;
            inst.PaidAt = paidDay;
            inst.SettledByPaymentId = payment.Id;
        }

        // بازمحاسبه وضعیت صورت‌حساب
        var paidTotal = await db.Payments
            .Where(p => p.InvoiceId == invoice.Id && !p.IsDeleted)
            .SumAsync(p => p.Amount);
        var hasOverdue = invoice.Installments.Any(x => x.Status == InstallmentStatus.Pending && x.DueDate < today);
        invoice.Status = FinanceRules.ComputeInvoiceStatus(
            invoice.TotalAmount, paidTotal, hasOverdue,
            isIssued: invoice.IssuedAt is not null, isCancelled: invoice.Status == InvoiceStatus.Cancelled);

        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(Payment), payment.Id.ToString(), AuditAction.Create,
            summaryFa: $"پرداخت {payment.Amount:N0} ریال روی صورت‌حساب شهریه ثبت شد ({settledSeqs.Count} قسط تسویه).",
            schoolId: sid);

        TempData["Success"] = "پرداخت ثبت و اقساط مربوطه به‌روزرسانی شد.";
        return RedirectToAction(nameof(Details), new { id = invoice.Id });
    }
}