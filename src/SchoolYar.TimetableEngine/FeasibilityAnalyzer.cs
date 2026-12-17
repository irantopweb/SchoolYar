using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.TimetableEngine;

/// <summary>شدت یک مانع امکان‌پذیری.</summary>
public enum FeasibilitySeverity
{
    /// <summary>مانع قطعی — برنامه با ورودی فعلی ناممکن است.</summary>
    Error,
    /// <summary>هشدار — برنامه ممکن است اما کیفیت آن را کاهش می‌دهد.</summary>
    Warning,
}

/// <summary>یک مانع (یا هشدار) امکان‌پذیری با توضیح فارسی و راهکار.</summary>
public sealed class FeasibilityIssue
{
    public required FeasibilitySeverity Severity { get; init; }
    public required string MessageFa { get; init; }
    /// <summary>راهکار قابل اجرا (در صورت وجود).</summary>
    public string? SuggestionFa { get; init; }
    /// <summary>تأثیر این مورد بر امکان‌پذیری برنامه.</summary>
    public required string ImpactFa { get; init; }
}

/// <summary>گزارش تحلیل امکان‌پذیری پیش از اجرا (بند ۵ مأموریت).</summary>
public sealed class FeasibilityReport
{
    public required IReadOnlyList<FeasibilityIssue> Issues { get; init; }
    public IReadOnlyList<FeasibilityIssue> Errors => Issues.Where(i => i.Severity == FeasibilitySeverity.Error).ToList();
    public IReadOnlyList<FeasibilityIssue> Warnings => Issues.Where(i => i.Severity == FeasibilitySeverity.Warning).ToList();
    /// <summary>آیا مانع قطعی (Error) وجود دارد؟</summary>
    public bool HasBlockingErrors => Errors.Count > 0;
    /// <summary>
    /// حکم: تنها وقتی «ناممکن» گفته می‌شود که مانع قطعی اثبات‌پذیر باشد
    /// (نقض لازم‌های شمارشی). در غیر این صورت قضاوت نهایی با solver است
    /// (تمایز Infeasible از Unknown).
    /// </summary>
    public string VerdictFa => HasBlockingErrors
        ? "ناممکن — با محدودیت‌های فعلی، برنامهٔ معتبر وجود ندارد (مانع‌های قطعی فهرست شده‌اند)."
        : "مانع قطعی آشکاری یافت نشد؛ امکان‌پذیری نهایی با اجرای solver سنجیده می‌شود (حالت Unknown تا آن زمان).";
}

/// <summary>
/// تحلیل امکان‌پذیری پیش از اجرای الگوریتم: کمبود معلم/فضا/ساعت،
/// تداخل محدودیت‌های زمانی، زنگ‌های قفل ناسازگار — با علت فارسی و راهکار.
/// این تحلیل لازم‌های شمارشی را بررسی می‌کند (خطای قطعی اثبات می‌کند،
/// اما «بدون خطا» به معنای امکان‌پذیری قطعی نیست).
/// </summary>
public static class FeasibilityAnalyzer
{
    public static FeasibilityReport Analyze(TimetableProblem problem)
    {
        var issues = new List<FeasibilityIssue>();
        var days = problem.SchoolDays.Count;
        int cells = days * problem.PeriodsPerDay;
        // حالت بدون پوشش (اضطراری): کسری‌های ظرفیت مانع قطعی نیستند —
        // زنگ‌های بدون پوشش صریحاً گزارش می‌شوند و برنامهٔ جزئی تولید می‌گردد.
        var capSeverity = problem.AllowUncoveredSlots ? FeasibilitySeverity.Warning : FeasibilitySeverity.Error;

        // ۰) بنیاد مسئله: بدون کلاس یا درس، برنامهٔ هفتگی اساساً قابل تولید نیست
        if (problem.Classrooms.Count == 0)
            issues.Add(new FeasibilityIssue
            {
                Severity = FeasibilitySeverity.Error,
                MessageFa = "هیچ کلاسی برای این سال تحصیلی تعریف نشده است.",
                SuggestionFa = "کلاس‌ها را در بخش «امور آموزشی» ثبت کنید یا سال تحصیلی درست را انتخاب کنید.",
                ImpactFa = "بدون کلاس، برنامهٔ هفتگی قابل تولید نیست.",
            });
        if (problem.Subjects.Count == 0)
            issues.Add(new FeasibilityIssue
            {
                Severity = FeasibilitySeverity.Error,
                MessageFa = "هیچ درسی تعریف نشده است.",
                SuggestionFa = "دروس را در بخش «دروس» ثبت کنید.",
                ImpactFa = "بدون درس، برنامهٔ هفتگی قابل تولید نیست.",
            });

        // ۱) ظرفیت خانه‌های هر کلاس
        foreach (var cl in problem.Classrooms)
        {
            int demand = cl.RequiredHours.Values.Where(h => h > 0).Sum();
            if (demand > cells)
                issues.Add(new FeasibilityIssue
                {
                    Severity = capSeverity,
                    MessageFa = $"کلاس «{cl.Name}» به {demand} زنگ در هفته نیاز دارد اما فقط {cells} خانهٔ زمانی وجود دارد ({days} روز × {problem.PeriodsPerDay} زنگ).",
                    SuggestionFa = "کاهش ساعات برخی دروس یا افزایش تعداد زنگ‌های روز.",
                    ImpactFa = "امکان‌پذیری قطعی برنامه نقض می‌شود.",
                });
        }
        // ۲) زنگ‌های قفل‌شدهٔ ناسازگار
        var lockCells = new HashSet<(Guid Class, int Day, int Period)>();
        foreach (var lockSlot in problem.LockedSlots)
        {
            if (!problem.SchoolDays.Contains(lockSlot.DayOfWeek) ||
                lockSlot.PeriodIndex < 1 || lockSlot.PeriodIndex > problem.PeriodsPerDay)
                issues.Add(new FeasibilityIssue
                {
                    Severity = FeasibilitySeverity.Error,
                    MessageFa = $"زنگ قفل‌شده در روز/زنگ غیرمجاز قرار دارد (روز {lockSlot.DayOfWeek}، زنگ {lockSlot.PeriodIndex}).",
                    SuggestionFa = "موقعیت قفل را به یک روز کاری و زنگ مجاز منتقل کنید.",
                    ImpactFa = "قفل غیرقابل ارجاع است و تولید برنامه را ناممکن می‌کند.",
                });
            if (!lockCells.Add((lockSlot.ClassroomId, lockSlot.DayOfWeek, lockSlot.PeriodIndex)))
                issues.Add(new FeasibilityIssue
                {
                    Severity = FeasibilitySeverity.Error,
                    MessageFa = "دو زنگ قفل‌شده برای یک کلاس در یک زمان واحد وجود دارد.",
                    SuggestionFa = "یکی از قفل‌ها را جابه‌جا یا حذف کنید.",
                    ImpactFa = "تناقض قطعی در ورودی.",
                });
            var clForLock = problem.Classrooms.FirstOrDefault(c => c.Id == lockSlot.ClassroomId);
            if (clForLock is not null &&
                (!clForLock.RequiredHours.TryGetValue(lockSlot.SubjectId, out var hrs) || hrs <= 0))
                issues.Add(new FeasibilityIssue
                {
                    Severity = FeasibilitySeverity.Error,
                    MessageFa = "زنگ قفل به درسی اشاره دارد که ساعت هفتگی آن برای آن کلاس تعریف نشده است.",
                    SuggestionFa = "ساعت هفتگی درس را برای کلاس تعریف کنید یا قفل را حذف کنید.",
                    ImpactFa = "قفل غیرقابل ارضا است.",
                });
            if (lockSlot.TeacherId is Guid tid)
            {
                var teacher = problem.Teachers.FirstOrDefault(t => t.Id == tid);
                var subject = problem.Subjects.FirstOrDefault(s => s.Id == lockSlot.SubjectId);
                if (teacher is not null && subject is not null && !teacher.QualifiedSubjectIds.Contains(subject.Id))
                    issues.Add(new FeasibilityIssue
                    {
                        Severity = FeasibilitySeverity.Error,
                        MessageFa = $"معلمِ زنگ قفل‌شده («{teacher.Name}») صلاحیت تدریس «{subject.Name}» را ندارد.",
                        SuggestionFa = "معلم قفل را به فرد واجد صلاحیت تغییر دهید یا قفل معلم را بردارید.",
                        ImpactFa = "قفل غیرقابل ارضا است.",
                    });
            }
        }

        // ۳) نبود معلم واجد صلاحیت
        foreach (var cl in problem.Classrooms)
            foreach (var subject in problem.Subjects)
            {
                if (!cl.RequiredHours.TryGetValue(subject.Id, out var hours) || hours <= 0) continue;
                int qualified = problem.Teachers.Count(t => t.QualifiedSubjectIds.Contains(subject.Id));
                if (qualified == 0)
                    issues.Add(new FeasibilityIssue
                    {
                        Severity = capSeverity,
                        MessageFa = $"برای درس «{subject.Name}» در کلاس «{cl.Name}» ({hours} زنگ/هفته) هیچ معلم واجد صلاحیتی وجود ندارد.",
                        SuggestionFa = "به حداقل یک معلم صلاحیت تدریس این درس را بدهید یا ساعات درس را صفر کنید.",
                        ImpactFa = "ناممکن بودن قطعی برای این زنگ‌ها.",
                    });
            }

        // ۴) کسری ظرفیت معلمان واجد صلاحیت به تفکیک درس (مثال مأموریت: ریاضی ۸۰ در برابر ظرفیت ۶۰)
        foreach (var subject in problem.Subjects)
        {
            int demand = problem.Classrooms.Sum(c =>
                c.RequiredHours.TryGetValue(subject.Id, out var h) ? Math.Max(0, h) : 0);
            if (demand == 0) continue;
            var qualified = problem.Teachers.Where(t => t.QualifiedSubjectIds.Contains(subject.Id)).ToList();
            int supply = qualified.Sum(t =>
            {
                int unavailableOnSchoolDays = t.UnavailableSlots.Count(u => problem.SchoolDays.Contains(u.Item1));
                return Math.Min(t.MaxWeeklyPeriods, Math.Max(0, cells - unavailableOnSchoolDays));
            });
            if (demand > supply)
                issues.Add(new FeasibilityIssue
                {
                    Severity = capSeverity,
                    MessageFa = $"کسری ظرفیت برای «{subject.Name}»: نیازمندی {demand} زنگ در هفته، ظرفیت معلمان واجد صلاحیت {supply} زنگ — کسری {demand - supply} زنگ.",
                    SuggestionFa = $"افزودن معلم واجد صلاحیت، افزایش ساعات موظفی معلمان فعلی ({string.Join("، ", qualified.Select(t => t.Name))})، یا کاهش ساعت هفتگی درس.",
                    ImpactFa = $"حدود {demand - supply} زنگ از {subject.Name} بدون معلم خواهد ماند.",
                });
        }
        // ۵) ظرفیت سراسری معلمان
        int totalDemand = problem.Classrooms.Sum(c => c.RequiredHours.Values.Where(h => h > 0).Sum());
        int totalSupply = problem.Teachers.Sum(t => t.MaxWeeklyPeriods);
        if (totalDemand > totalSupply)
            issues.Add(new FeasibilityIssue
            {
                Severity = capSeverity,
                MessageFa = $"ظرفیت کل تدریس کسری دارد: نیازمندی {totalDemand} زنگ در هفته، ظرفیت کل معلمان {totalSupply} زنگ.",
                SuggestionFa = "افزودن نیروی معلم یا کاهش ساعات دروس.",
                ImpactFa = "ناممکن بودن قطعی (لازمهٔ شمارشی).",
            });

        // ۶) خانه‌های در دسترس برای هر (کلاس، درس)
        foreach (var cl in problem.Classrooms)
            foreach (var subject in problem.Subjects)
            {
                if (!cl.RequiredHours.TryGetValue(subject.Id, out var hours) || hours <= 0) continue;
                var quals = problem.Teachers.Where(t => t.QualifiedSubjectIds.Contains(subject.Id)).ToList();
                if (quals.Count == 0) continue;
                int openCells = 0;
                for (int di = 0; di < problem.SchoolDays.Count; di++)
                    for (int p = 1; p <= problem.PeriodsPerDay; p++)
                        if (quals.Any(t => !t.UnavailableSlots.Contains((problem.SchoolDays[di], p))))
                            openCells++;
                if (hours > openCells)
                    issues.Add(new FeasibilityIssue
                    {
                        Severity = capSeverity,
                        MessageFa = $"«{subject.Name}» در کلاس «{cl.Name}» به {hours} زنگ نیاز دارد اما فقط {openCells} زمان وجود دارد که حداقل یک معلم واجد صلاحیت آزاد است.",
                        SuggestionFa = "محدودیت زمانی معلمان را گشادتر کنید یا ساعات درس را کاهش دهید.",
                        ImpactFa = "زنگ‌های باقی‌ماندهٔ درس جاگذاری‌شدنی نیستند.",
                    });
            }

        // ۷) کسری فضای فیزیکی (لازمهٔ هفتگی)
        if (problem.Rooms.Count > 0)
            foreach (var roomType in Enum.GetValues<RoomType>())
            {
                int demand = problem.Classrooms.Sum(c => c.RequiredHours
                    .Where(kv => kv.Value > 0 &&
                                 problem.Subjects.FirstOrDefault(s => s.Id == kv.Key)?.RequiredRoomType == roomType)
                    .Sum(kv => kv.Value));
                if (demand == 0) continue;
                int rooms = problem.Rooms.Count(r => r.Type == roomType);
                int weeklyCapacity = rooms * cells;
                if (demand > weeklyCapacity)
                    issues.Add(new FeasibilityIssue
                    {
                        Severity = capSeverity,
                        MessageFa = $"فضای «{roomType}» کسری دارد: {demand} زنگ در هفته نیاز است، ظرفیت هفتگی فضاها {weeklyCapacity} ({rooms} فضا × {cells} خانه).",
                        SuggestionFa = "افزودن فضای تخصصی یا کاهش زنگ‌های نیازمند آن فضا.",
                        ImpactFa = "ناممکن بودن قطعی برای زنگ‌های نیازمند فضا.",
                    });
            }

        // ۸) هشدار: درسی که ساعاتش از تعداد روز بیشتر است (تجمع در روز ناگزیر است)
        foreach (var cl in problem.Classrooms)
            foreach (var subject in problem.Subjects)
                if (cl.RequiredHours.TryGetValue(subject.Id, out var h) && h > days)
                    issues.Add(new FeasibilityIssue
                    {
                        Severity = FeasibilitySeverity.Warning,
                        MessageFa = $"«{subject.Name}» در کلاس «{cl.Name}» {h} زنگ دارد اما فقط {days} روز تحصیلی هست؛ تجمع دو زنگ در یک روز ناگزیر است.",
                        SuggestionFa = "توزیع را بپذیرید یا ساعات درس را متناسب با تعداد روز تنظیم کنید.",
                        ImpactFa = "کیفیت برنامه (توزیع دروس در هفته) کاهش می‌یابد؛ امکان‌پذیری نقض نمی‌شود.",
                    });

        return new FeasibilityReport { Issues = issues };
    }
}