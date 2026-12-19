namespace SchoolYar.Domain.Entities;

/// <summary>
/// قواعد خالص و قابل تست مالی (تقسیم اقساط، تخصیص پرداخت، محاسبه وضعیت).
/// بدون وابستگی به EF/HTTP؛ منطق کسب‌وکار در دامنه isolated می‌ماند.
/// </summary>
public static class FinanceRules
{
    /// <summary>تنها محل تبدیل واحد پول: مبلغ ذخیره‌شده (ریال) را به واحد نمایش انتخاب‌شده تبدیل می‌کند (۱ تومان = ۱۰ ریال). مبلغ ذخیره‌شده تغییر نمی‌کند.</summary>
    public static decimal ConvertToDisplayUnit(decimal amountInBaseRial, FinancialDisplayCurrency displayUnit) =>
        displayUnit == FinancialDisplayCurrency.Toman ? amountInBaseRial / 10m : amountInBaseRial;

    /// <summary>تنها محل تبدیل معکوس: مبلغ واردشده در واحد نمایش را به واحد پایهٔ ذخیره (ریال) تبدیل می‌کند (۱ تومان = ۱۰ ریال).</summary>
    public static decimal ToBaseUnit(decimal displayAmount, FinancialDisplayCurrency displayUnit) =>
        displayUnit == FinancialDisplayCurrency.Toman ? displayAmount * 10m : displayAmount;

    /// <summary>برچسب واحد پول فارسی برای نمایش در فرم‌ها/جدول‌ها/پیام‌ها.</summary>
    public static string UnitLabelFa(FinancialDisplayCurrency displayUnit) =>
        displayUnit == FinancialDisplayCurrency.Toman ? "تومان" : "ریال";

    /// <summary>قالب‌بندی مبلغ با جداکننده هزارگان برای نمایش یکدست.</summary>
    public static string FormatAmount(decimal amount) =>
        amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>تجزیهٔ ورودی مبلغ کاربر: پشتیبانی از ارقام فارسی/عربی و حذف جداکننده‌ها (خرج‌کاراکترها)؛ خروجی مبلغ ریال (ورودی نامعتبر = 0).</summary>
    public static decimal ParseAmount(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return 0m;
        var sb = new System.Text.StringBuilder();
        foreach (var ch in input.Trim())
        {
            if (ch >= '\u06F0' && ch <= '\u06F9') sb.Append((char)(ch - '\u06F0' + '0'));
            else if (ch >= '\u0660' && ch <= '\u0669') sb.Append((char)(ch - '\u0660' + '0'));
            else if (ch is not (',' or '\u066C' or ' ' or '\u00A0')) sb.Append(ch);
        }
        var text = sb.ToString();
        return decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0m;
    }
    /// <summary>
    /// تقسیم مجموع شهریه به <paramref name="count"/> قسط؛ مبنای هر قسط = total/count
    /// (گرد به نزدیک‌ترین unit) و باقیمانده اختلاف به最后一个 قسط اضافه می‌شود تا جمع دقیقاً برابر total شود.
    /// سررسید قسط i = startDate.AddMonths(i-1) (قسط اول سررسید همزمان با صدور).
    /// </summary>
    public static List<(int Sequence, decimal Amount, DateTime DueDate)> SplitInstallments(
        decimal totalAmount, int count, DateTime startDate)
    {
        if (count <= 0) count = 1;
        var result = new List<(int, decimal, DateTime)>(count);
        var baseAmount = Math.Round(totalAmount / count, 0, MidpointRounding.AwayFromZero);
        var allocatedSoFar = baseAmount * (count - 1);
        var lastAmount = totalAmount - allocatedSoFar;
        for (var i = 1; i <= count; i++)
        {
            var amount = i == count ? lastAmount : baseAmount;
            var due = startDate.AddMonths(i - 1).Date;
            result.Add((i, amount, due));
        }
        return result;
    }

    /// <summary>
    /// تخصیص یک پرداخت به اقساط پرداخت‌نشده به‌ترتیب شماره (قدیمی‌ترین اول).
    /// اقساط اتمی‌اند: پرداخت تنها اقساطی را تسویه می‌کند که به‌طور کامل پوشش دهد؛
    /// به محض اینکه مبلغ کفایت نکند، توقف می‌شود (مازاد به‌صورت اعتبار روی صورت‌حساب می‌ماند).
    /// خروجی: شماره اقساط تسویه‌شده.
    /// </summary>
    public static List<int> ComputeSettledSequences(
        IEnumerable<(int Sequence, decimal Amount)> unpaidInstallments, decimal paymentAmount)
    {
        var settled = new List<int>();
        var remaining = paymentAmount;
        foreach (var (seq, amount) in unpaidInstallments.OrderBy(x => x.Sequence))
        {
            if (amount > 0 && remaining >= amount)
            {
                settled.Add(seq);
                remaining -= amount;
            }
            else
            {
                break; // قسط بعدی کامل پوشش داده نمی‌شود → توقف (atomi)
            }
        }
        return settled;
    }

    /// <summary>آیا قسط سررسیدش و پرداخت‌نشده (معوق) است؟</summary>
    public static bool IsInstallmentOverdue(DateTime dueDate, InstallmentStatus status, DateTime today) =>
        status is InstallmentStatus.Pending && dueDate.Date < today.Date;

    /// <summary>آیا سررسید قسط در بازه [from, to] است (برای یادآوری سررسید).</summary>
    public static bool IsDueBetween(DateTime dueDate, DateTime from, DateTime to) =>
        dueDate.Date >= from.Date && dueDate.Date <= to.Date;

    /// <summary>
    /// محاسبه وضعیت صورت‌حساب بر اساس دریافت‌ها، اقساط معوق و وضعیت صدور/لغو.
    /// </summary>
    public static InvoiceStatus ComputeInvoiceStatus(
        decimal totalAmount, decimal paidAmount, bool hasOverdueInstallment, bool isIssued, bool isCancelled)
    {
        if (isCancelled) return InvoiceStatus.Cancelled;
        if (!isIssued) return InvoiceStatus.Draft;
        if (totalAmount > 0 && paidAmount >= totalAmount) return InvoiceStatus.Paid;
        if (hasOverdueInstallment) return InvoiceStatus.Overdue;
        if (paidAmount > 0) return InvoiceStatus.PartiallyPaid;
        return InvoiceStatus.Issued;
    }

    public static string ToFa(InvoiceStatus status) => status switch
    {
        InvoiceStatus.Draft => "پیش‌نویس",
        InvoiceStatus.Issued => "صادر شده",
        InvoiceStatus.PartiallyPaid => "پرداخت جزئی",
        InvoiceStatus.Paid => "تسویه شده",
        InvoiceStatus.Overdue => "معوق",
        InvoiceStatus.Cancelled => "لغو شده",
        _ => status.ToString(),
    };

    public static string ToFa(InstallmentStatus status) => status switch
    {
        InstallmentStatus.Pending => "در انتظار",
        InstallmentStatus.Paid => "پرداخت شده",
        InstallmentStatus.Overdue => "سررسید گذشته",
        InstallmentStatus.Cancelled => "لغو شده",
        _ => status.ToString(),
    };

    /// <summary>کلاس badge وضعیت صورت‌حساب (سازگار با Design System).</summary>
    public static string InvoiceBadgeClass(InvoiceStatus status) => status switch
    {
        InvoiceStatus.Paid => "status-active",
        InvoiceStatus.PartiallyPaid => "status-info",
        InvoiceStatus.Overdue => "status-danger",
        InvoiceStatus.Draft => "status-pending",
        _ => "status-info",
    };

    /// <summary>کلاس badge وضعیت هزینه.</summary>
    public static string ExpenseBadgeClass(ExpenseStatus status) => status switch
    {
        ExpenseStatus.Paid => "status-active",
        ExpenseStatus.Approved => "status-info",
        ExpenseStatus.Rejected => "status-danger",
        ExpenseStatus.PendingApproval => "status-pending",
        _ => "status-info",
    };
}