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

        // Phase 7.1.5.1.1 — آمار زیرساخت تعرفه و وضعیت تنظیمات مالی برای داشبورد (آمار واقعی)
        var finYears = await db.AcademicYears.Where(y => y.SchoolId == sid && !y.IsDeleted)
            .OrderByDescending(y => y.StartJalaliYear).ToListAsync();
        var curFinYear = finYears.FirstOrDefault(y => y.IsCurrent) ?? finYears.FirstOrDefault();
        var finGrades = await db.Classrooms.Where(c => c.SchoolId == sid && !c.IsDeleted)
            .Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToListAsync();
        var yearTariffGrades = curFinYear is null ? new List<int>()
            : await db.TuitionTariffs.Where(t => t.SchoolId == sid && !t.IsDeleted && t.IsActive && t.AcademicYearId == curFinYear.Id)
              .Select(t => t.GradeLevel).Distinct().ToListAsync();
        var activeTariffCount = await db.TuitionTariffs.CountAsync(t => t.SchoolId == sid && !t.IsDeleted && t.IsActive);
        var settingsConfigured = await db.SchoolFinancialSettings.AnyAsync(s => s.SchoolId == sid && !s.IsDeleted);

        var model = new FinanceIndexViewModel
        {
            TotalCollected = totalCollected,
            TotalReceivable = Math.Max(0, totalBilled - totalCollected),
            OverdueAmount = overdueAmount,
            OverdueInvoiceCount = overdueInvoiceCount,
            ActiveTariffCount = activeTariffCount,
            GradesWithTariffCount = yearTariffGrades.Count,
            GradesWithoutTariffCount = finGrades.Count(g => !yearTariffGrades.Contains(g)),
            SettingsConfigured = settingsConfigured,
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

    // ===== Phase 7.1.5.1.1 — تنظیمات مالی و مدیریت تعرفه‌های شهریه =====
    private async Task<List<SelectListItem>> YearOptionsAsync(Guid sid)
    {
        var years = await db.AcademicYears.Where(y => y.SchoolId == sid && !y.IsDeleted)
            .OrderByDescending(y => y.StartJalaliYear).ToListAsync();
        return years.Select(y => new SelectListItem($"{y.Title} ({y.StartJalaliYear})", y.Id.ToString()) { Selected = y.IsCurrent }).ToList();
    }

    private async Task<List<int>> SchoolGradesAsync(Guid sid) =>
        await db.Classrooms.Where(c => c.SchoolId == sid && !c.IsDeleted)
            .Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToListAsync();

    private static List<SelectListItem> ApplicationTypeOptions()
    {
        var list = new List<SelectListItem> { new("همهٔ انواع (تعرفهٔ مشترک)", "") { Selected = true } };
        foreach (var t in Enum.GetValues<AdmissionApplicationType>())
            list.Add(new SelectListItem(AdmissionApplicationTypeRules.ToFa(t), t.ToString()));
        return list;
    }

    private static AdmissionApplicationType? ParseApplicationType(string? value) =>
        Enum.TryParse<AdmissionApplicationType>(value, out var parsed) ? parsed : null;

    private static DateTime? JalaliToUtcDate(string? jalali) =>
        PersianDateHelper.TryParseJalali(jalali, out var g) ? DateTime.SpecifyKind(g.Date, DateTimeKind.Utc) : null;

    private static string? JalaliDateToDisplay(DateTime? utc) =>
        utc is null ? null : PersianDateHelper.ToJalaliString(utc.Value);

    private async Task<SchoolFinancialSettings> LoadOrDraftSettingsAsync(Guid sid)
    {
        var existing = await db.SchoolFinancialSettings.Where(s => s.SchoolId == sid && !s.IsDeleted).FirstOrDefaultAsync();
        // در GET فقط یک نمونهٔ موقت برمی‌گردانیم تا ردیف واقعیِ ذخیره‌نشده ایجاد نشود (Audit ایجاد/تغییر در POST دقیق است)
        return existing ?? new SchoolFinancialSettings { SchoolId = sid };
    }

    /// <summary>تنظیمات مالی مدرسه (TASK 02/03) — ذخیره همیشه به ریال؛ واحد نمایش فقط لایهٔ نمایش را تغییر می‌دهد.</summary>
    [HttpGet]
    [HasPermission(Permissions.FinanceView)]
    public async Task<IActionResult> Settings()
    {
        if (SchoolId is not Guid sid) return NotFound();
        return View(await LoadOrDraftSettingsAsync(sid));
    }

    [HttpPost]
    [HasPermission(Permissions.FinanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(
        FinancialDisplayCurrency displayCurrency, AmountRoundingMethod roundingMethod,
        bool installmentsAllowed, bool discountsAllowed, bool discountApprovalRequired,
        bool receiptApprovalRequired, bool allowEnrollWithDebt, bool financeApprovalRequired,
        string? minEnrollPrepayment, string? maxEnrollDebt, string? familyNotesFa)
    {
        if (SchoolId is not Guid sid) return NotFound();
        var min = FinanceRules.ToBaseUnit(FinanceRules.ParseAmount(minEnrollPrepayment), displayCurrency);
        var max = string.IsNullOrWhiteSpace(maxEnrollDebt) ? (decimal?)null : FinanceRules.ToBaseUnit(FinanceRules.ParseAmount(maxEnrollDebt), displayCurrency);
        var errors = new List<string>();
        if (min < 0) errors.Add("حداقل پیش‌پرداخت نمی‌تواند منفی باشد.");
        if (max is < 0) errors.Add("حداکثر بدهی مجاز نمی‌تواند منفی باشد.");
        var draft = new SchoolFinancialSettings
        {
            SchoolId = sid,
            DisplayCurrency = displayCurrency,
            RoundingMethod = roundingMethod,
            InstallmentsAllowed = installmentsAllowed,
            DiscountsAllowed = discountsAllowed,
            DiscountApprovalRequired = discountApprovalRequired,
            ReceiptApprovalRequired = receiptApprovalRequired,
            AllowEnrollWithDebt = allowEnrollWithDebt,
            FinanceApprovalRequired = financeApprovalRequired,
            MinEnrollPrepayment = min,
            MaxEnrollDebt = max,
            FamilyNotesFa = familyNotesFa?.Trim(),
        };
        if (errors.Count > 0)
        {
            ViewBag.Error = string.Join(" | ", errors);
            return View(nameof(Settings), draft);
        }
        var entity = await db.SchoolFinancialSettings.Where(s => s.SchoolId == sid && !s.IsDeleted).FirstOrDefaultAsync();
        var isNew = entity is null;
        if (isNew)
        {
            entity = draft;
            db.SchoolFinancialSettings.Add(entity);
        }
        else
        {
            entity.DisplayCurrency = draft.DisplayCurrency;
            entity.RoundingMethod = draft.RoundingMethod;
            entity.InstallmentsAllowed = draft.InstallmentsAllowed;
            entity.DiscountsAllowed = draft.DiscountsAllowed;
            entity.DiscountApprovalRequired = draft.DiscountApprovalRequired;
            entity.ReceiptApprovalRequired = draft.ReceiptApprovalRequired;
            entity.AllowEnrollWithDebt = draft.AllowEnrollWithDebt;
            entity.FinanceApprovalRequired = draft.FinanceApprovalRequired;
            entity.MinEnrollPrepayment = draft.MinEnrollPrepayment;
            entity.MaxEnrollDebt = draft.MaxEnrollDebt;
            entity.FamilyNotesFa = draft.FamilyNotesFa;
        }
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(SchoolFinancialSettings), entity.Id.ToString(),
            isNew ? AuditAction.Create : AuditAction.Update,
            summaryFa: isNew ? "تنظیمات مالی مدرسه ایجاد شد." : "تنظیمات مالی مدرسه به‌روزرسانی شد.",
            schoolId: sid);
        TempData["Success"] = "تنظیمات مالی ذخیره شد.";
        return RedirectToAction(nameof(Settings));
    }
    /// <summary>مدیریت تعرفه‌های شهریه (TASK 04/05) — فهرست + فیلترها + کارت‌های آماری واقعی.</summary>
    [HttpGet]
    [HasPermission(Permissions.FinanceView)]
    public async Task<IActionResult> Tariffs(Guid? yearId, int? grade, int? appType, string? status, string? q)
    {
        if (SchoolId is not Guid sid) return NotFound();
        var settings = await LoadOrDraftSettingsAsync(sid);
        var years = await db.AcademicYears.Where(y => y.SchoolId == sid && !y.IsDeleted)
            .OrderByDescending(y => y.StartJalaliYear).ToListAsync();
        var selected = yearId is Guid yid ? years.FirstOrDefault(y => y.Id == yid)
            : years.FirstOrDefault(y => y.IsCurrent) ?? years.FirstOrDefault();
        var grades = await SchoolGradesAsync(sid);
        IQueryable<TuitionTariff> query = db.TuitionTariffs.Where(t => t.SchoolId == sid && !t.IsDeleted);
        if (selected is not null) query = query.Where(t => t.AcademicYearId == selected.Id);
        if (grade is int g) query = query.Where(t => t.GradeLevel == g);
        if (appType is int at) query = query.Where(t => t.ApplicationType == (AdmissionApplicationType)at);
        if (status == "active") query = query.Where(t => t.IsActive);
        else if (status == "inactive") query = query.Where(t => !t.IsActive);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(t => t.TitleFa.Contains(q.Trim()));
        var rows = await query.Include(t => t.AcademicYear).OrderByDescending(t => t.AcademicYear!.StartJalaliYear).ThenBy(t => t.GradeLevel).ToListAsync();
        // کارت‌های آماری — دادهٔ واقعی (بدون آمار ساختگی)
        var allCount = await db.TuitionTariffs.CountAsync(t => t.SchoolId == sid && !t.IsDeleted);
        var activeCount = await db.TuitionTariffs.CountAsync(t => t.SchoolId == sid && !t.IsDeleted && t.IsActive);
        var yearTariffGrades = selected is null ? new List<int>()
            : await db.TuitionTariffs.Where(t => t.SchoolId == sid && !t.IsDeleted && t.IsActive && t.AcademicYearId == selected.Id)
              .Select(t => t.GradeLevel).Distinct().ToListAsync();
        ViewBag.Stats = new List<(string Label, int Count)>
        {
            ("کل تعرفه‌ها", allCount),
            ("تعرفه‌های فعال", activeCount),
            ("پایه‌های دارای تعرفه", yearTariffGrades.Count),
            ("پایه‌های فاقد تعرفه", grades.Count(x => !yearTariffGrades.Contains(x))),
        };
        ViewBag.Years = years.Select(y => new SelectListItem($"{y.Title} ({y.StartJalaliYear})", y.Id.ToString()) { Selected = y.Id == selected?.Id }).ToList();
        ViewBag.Grades = grades;
        ViewBag.SelectedGrade = grade;
        ViewBag.SelectedAppType = appType;
        ViewBag.Status = status;
        ViewBag.Q = q;
        ViewBag.DisplayCurrency = settings.DisplayCurrency;
        return View(rows);
    }

    /// <summary>فرم ایجاد/ویرایش تعرفه — قرارداد فرم: Id=null یعنی ایجاد (TASK 01).</summary>
    [HttpGet]
    [HasPermission(Permissions.FinanceView)]
    public async Task<IActionResult> TariffEditor(Guid? id)
    {
        if (SchoolId is not Guid sid) return NotFound();
        var settings = await LoadOrDraftSettingsAsync(sid);
        TuitionTariffForm model;
        var origActive = true;
        if (id is Guid tid)
        {
            var entity = await db.TuitionTariffs.Where(t => t.Id == tid && t.SchoolId == sid && !t.IsDeleted).FirstOrDefaultAsync();
            if (entity is null) return NotFound();
            origActive = entity.IsActive;
            model = new TuitionTariffForm
            {
                Id = entity.Id,
                AcademicYearId = entity.AcademicYearId,
                GradeLevel = entity.GradeLevel,
                ApplicationType = entity.ApplicationType?.ToString(),
                TitleFa = entity.TitleFa,
                Amount = FinanceRules.FormatAmount(FinanceRules.ConvertToDisplayUnit(entity.Amount, settings.DisplayCurrency)),
                ValidFromJalali = JalaliDateToDisplay(entity.ValidFromUtc),
                ValidToJalali = JalaliDateToDisplay(entity.ValidToUtc),
                DescriptionFa = entity.DescriptionFa,
            };
        }
        else
        {
            model = new TuitionTariffForm();
        }
        ViewBag.Years = await YearOptionsAsync(sid);
        ViewBag.Grades = await SchoolGradesAsync(sid);
        ViewBag.AppTypes = ApplicationTypeOptions();
        ViewBag.IsNew = id is null;
        ViewBag.IsActiveOriginal = origActive;
        ViewBag.UnitLabel = FinanceRules.UnitLabelFa(settings.DisplayCurrency);
        return View(model);
    }
    [HttpPost]
    [HasPermission(Permissions.FinanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TariffSave(TuitionTariffForm form, bool isActive)
    {
        if (SchoolId is not Guid sid) return NotFound();
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(form.TitleFa)) errors.Add("عنوان تعرفه الزامی است.");
        if (form.AcademicYearId == Guid.Empty) errors.Add("سال تحصیلی را انتخاب کنید.");
        var grades = await SchoolGradesAsync(sid);
        if (!grades.Contains(form.GradeLevel)) errors.Add("پایه را از ساختار واقعی مدرسه انتخاب کنید.");
        var settingsForAmount = await LoadOrDraftSettingsAsync(sid);
        var amount = FinanceRules.ToBaseUnit(FinanceRules.ParseAmount(form.Amount), settingsForAmount.DisplayCurrency);
        if (amount < 0) errors.Add("مبلغ تعرفه نمی‌تواند منفی باشد (تعرفهٔ رایگان با مبلغ صفر مجاز است).");
        var from = JalaliToUtcDate(form.ValidFromJalali);
        var to = JalaliToUtcDate(form.ValidToJalali);
        if (from is not null && to is not null && to.Value.Date < from.Value.Date) errors.Add("تاریخ پایان اعتبار نباید قبل از تاریخ شروع باشد.");
        var appType = ParseApplicationType(form.ApplicationType);
        TuitionTariff? entity = null;
        if (form.Id is Guid tid)
        {
            entity = await db.TuitionTariffs.Where(t => t.Id == tid && t.SchoolId == sid && !t.IsDeleted).FirstOrDefaultAsync();
            if (entity is null) return NotFound();
        }
        // رد تعرفه‌های فعال هم‌پوشان برای دامنهٔ یکسان (TASK 04) — تعرفهٔ عام و اختصاصی نتیجهٔ مبهم ایجاد نمی‌کنند
        if (errors.Count == 0 && isActive)
        {
            var candidates = await db.TuitionTariffs
                .Where(t => t.SchoolId == sid && !t.IsDeleted && t.IsActive && t.AcademicYearId == form.AcademicYearId && t.GradeLevel == form.GradeLevel)
                .ToListAsync();
            foreach (var c in candidates)
            {
                if (form.Id is Guid cid && c.Id == cid) continue;
                if (!(c.ApplicationType == appType || c.ApplicationType is null || appType is null)) continue;
                var cFrom = c.ValidFromUtc ?? DateTime.MinValue;
                var cTo = c.ValidToUtc ?? DateTime.MaxValue;
                var nFrom = from ?? DateTime.MinValue;
                var nTo = to ?? DateTime.MaxValue;
                if (nFrom <= cTo && cFrom <= nTo)
                {
                    errors.Add("تعرفهٔ فعال هم‌پوشان برای این سال/پایه/نوع درخواست وجود دارد؛ بازهٔ اعتبار یا دامنه را شفاف کنید.");
                    break;
                }
            }
        }
        if (errors.Count > 0)
        {
            ViewBag.Years = await YearOptionsAsync(sid);
            ViewBag.Grades = grades;
            ViewBag.AppTypes = ApplicationTypeOptions();
            ViewBag.IsNew = form.Id is null;
            ViewBag.IsActiveOriginal = isActive;
            ViewBag.Error = string.Join(" | ", errors);
            var settings = await LoadOrDraftSettingsAsync(sid);
            ViewBag.UnitLabel = FinanceRules.UnitLabelFa(settings.DisplayCurrency);
            return View(nameof(TariffEditor), form);
        }
        if (entity is null)
        {
            entity = new TuitionTariff { SchoolId = sid, Version = 1 };
            db.TuitionTariffs.Add(entity);
        }
        entity.AcademicYearId = form.AcademicYearId;
        entity.GradeLevel = form.GradeLevel;
        entity.ApplicationType = appType;
        entity.TitleFa = form.TitleFa.Trim();
        entity.Amount = amount;
        entity.ValidFromUtc = from;
        entity.ValidToUtc = to;
        entity.IsActive = isActive;
        entity.DescriptionFa = form.DescriptionFa?.Trim();
        if (form.Id is not null) entity.Version++;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(TuitionTariff), entity.Id.ToString(),
            form.Id is null ? AuditAction.Create : AuditAction.Update,
            summaryFa: $"تعرفهٔ شهریه «{entity.TitleFa}» (پایهٔ {entity.GradeLevel}) ذخیره شد — مبلغ {FinanceRules.FormatAmount(entity.Amount)} ریال.",
            schoolId: sid);
        TempData["Success"] = "تعرفه ذخیره شد.";
        return RedirectToAction(nameof(Tariffs), new { yearId = entity.AcademicYearId });
    }

    /// <summary>غیرفعال‌سازی تعرفه — حذف نرم؛ رکورد و سوابق حفظ می‌شوند (TASK 04).</summary>
    [HttpPost]
    [HasPermission(Permissions.FinanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TariffDeactivate(Guid id)
    {
        if (SchoolId is not Guid sid) return NotFound();
        var entity = await db.TuitionTariffs.Where(t => t.Id == id && t.SchoolId == sid && !t.IsDeleted).FirstOrDefaultAsync();
        if (entity is null) return NotFound();
        if (!entity.IsActive)
        {
            TempData["Error"] = "این تعرفه قبلاً غیرفعال شده است.";
            return RedirectToAction(nameof(Tariffs));
        }
        entity.IsActive = false;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(TuitionTariff), entity.Id.ToString(), AuditAction.Update,
            summaryFa: $"تعرفهٔ شهریه «{entity.TitleFa}» غیرفعال شد (رکورد حفظ شد).",
            schoolId: sid);
        TempData["Success"] = "تعرفه غیرفعال شد.";
        return RedirectToAction(nameof(Tariffs));
    }
}