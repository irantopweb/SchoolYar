namespace SchoolYar.Infrastructure.Services;

/// <summary>یک پیشنهاد جایگزینی معلم با دلیل و امتیاز فارسی (Phase 2 — بخش ۴).</summary>
public sealed class ReplacementSuggestion
{
    public required Guid TeacherId { get; init; }
    public required string TeacherName { get; init; }
    /// <summary>امتیاز کل (۰..۱۰۰) — بالاتر = مطلوب‌تر.</summary>
    public required int Score { get; init; }
    /// <summary>دلیل انتخاب/رتبه به زبان فارسی.</summary>
    public required string ReasonFa { get; init; }
    /// <summary>ظرفیت آزاد (زنگ) پیش از رسیدن به سقف.</summary>
    public required int FreeCapacity { get; init; }
    /// <summary>ریسک اضافه‌کاری (بار فعلی از موظفی گذشته یا به آن رسیده).</summary>
    public required bool HasOvertimeRisk { get; init; }
    /// <summary>تعداد جایگزینی‌های قبلی برای همین کلاس (عدالت).</summary>
    public required int PreviousSubstitutionsForClass { get; init; }
    /// <summary>آیا سابقه تدریس همین کلاس را دارد.</summary>
    public required bool TaughtThisClassBefore { get; init; }
}

/// <summary>موتور جایگزینی معلم — رتبه‌بندی گزینه‌ها با امتیاز و دلیل فارسی.</summary>
public static class TeacherReplacementEngine
{
    /// <summary>ورودی کاندیدای جایگزینی (داده‌های خام از پایگاه‌داده).</summary>
    public sealed record CandidateInput
    {
        public required Guid TeacherId { get; init; }
        public required string TeacherName { get; init; }
        /// <summary>صلاحیت تدریس درس هدف (هارد — بدون آن پیشنهاد ساخته نمی‌شود).</summary>
        public required bool IsQualified { get; init; }
        /// <summary>آیا در زنگ‌های مختل‌شده در دسترس است (هارد).</summary>
        public required bool IsAvailableAtAffectedSlots { get; init; }
        public required int MaxWeeklyPeriods { get; init; }
        /// <summary>بار هفتگی فعلی در برنامهٔ پایه.</summary>
        public required int CurrentWeeklyLoad { get; init; }
        /// <summary>ساعات موظفی (مبنای اضافه‌کاری).</summary>
        public required int FullTimeBaseline { get; init; }
        public required int PreviousSubstitutionsForClass { get; init; }
        public required bool TaughtThisClassBefore { get; init; }
        /// <summary>وزن ترجیح تدریس درس هدف (۰ = بدون ترجیح).</summary>
        public required double SubjectPreferenceWeight { get; init; }
        /// <summary>تعداد کل دروس دارای صلاحیت (تخصص‌بودن).</summary>
        public required int TotalQualifications { get; init; }
    }

    /// <summary>
    /// موتور جایگزینی معلم (Phase 2 — بخش ۴): رتبه‌بندی گزینه‌های جایگزین
    /// بر پایهٔ صلاحیت (هارد)، تخصص، زمان آزاد، ساعات موظفی، محدودیت
    /// اضافه‌کاری، سابقه تدریس همان کلاس، جایگزینی‌های قبلی و عدالت.
    /// **معلم فاقد صلاحیت هرگز پیشنهاد نمی‌شود** (الزام صریح مأموریت).
    /// </summary>
    public static IReadOnlyList<ReplacementSuggestion> Rank(IReadOnlyList<CandidateInput> candidates)
    {
        var suggestions = new List<ReplacementSuggestion>();
        foreach (var c in candidates)
        {
            // هارد ۱: صلاحیت — معلم فاقد صلاحیت هرگز پیشنهاد/تخصیص خودکار نمی‌گیرد
            if (!c.IsQualified) continue;
            // هارد ۲: در دسترس‌بودن در زنگ‌های مختل
            if (!c.IsAvailableAtAffectedSlots) continue;
            int free = c.MaxWeeklyPeriods - c.CurrentWeeklyLoad;
            // هارد ۳: ظرفیت آزاد (رسیدن به سقف = امکان پذیرش بار جدید نیست)
            if (free <= 0) continue;

            bool overtimeRisk = c.CurrentWeeklyLoad >= c.FullTimeBaseline;
            int score = 0;
            var reasons = new List<string>();

            // ۱) ظرفیت آزاد (حداکثر ۳۰ امتیاز؛ ۸ زنگ آزاد = کامل)
            score += (int)Math.Min(free, 8) * 30 / 8;
            reasons.Add($"ظرفیت آزاد {ToFa(free)} زنگ");

            // ۲) ریسک اضافه‌کاری (هزینه): بدون ریسک +۱۵
            if (!overtimeRisk) { score += 15; reasons.Add("بدون ریسک اضافه‌کاری"); }
            else reasons.Add($"ریسک اضافه‌کاری (بار {ToFa(c.CurrentWeeklyLoad)} از موظفی {ToFa(c.FullTimeBaseline)})");

            // ۳) عدالت: هر جایگزینی قبلی برای همین کلاس −۸ (حداکثر −۲۴)
            if (c.PreviousSubstitutionsForClass > 0)
            {
                score -= Math.Min(c.PreviousSubstitutionsForClass, 3) * 8;
                reasons.Add($"{ToFa(c.PreviousSubstitutionsForClass)} جایگزینی قبلی برای این کلاس (تنوع در توزیع)");
            }

            // ۴) سابقه تدریس همان کلاس +۱۵ (آشنایی و تداوم)
            if (c.TaughtThisClassBefore) { score += 15; reasons.Add("سابقه تدریس همین کلاس"); }

            // ۵) ترجیح تدریس درس +۱۰ (و +۵ اضافه برای ترجیح قوی)
            if (c.SubjectPreferenceWeight > 0)
            {
                score += 10;
                if (c.SubjectPreferenceWeight >= 4) score += 5;
                reasons.Add("ترجیح تدریس این درس را دارد");
            }

            // ۶) تخصص‌بودن (صلاحیت‌های محدود = تمرکز بیشتر) +۵
            if (c.TotalQualifications <= 2) { score += 5; reasons.Add("معلم تخصصی این درس"); }

            score = Math.Clamp(score, 0, 100);
            suggestions.Add(new ReplacementSuggestion
            {
                TeacherId = c.TeacherId,
                TeacherName = c.TeacherName,
                Score = score,
                ReasonFa = string.Join("؛ ", reasons),
                FreeCapacity = free,
                HasOvertimeRisk = overtimeRisk,
                PreviousSubstitutionsForClass = c.PreviousSubstitutionsForClass,
                TaughtThisClassBefore = c.TaughtThisClassBefore,
            });
        }
        return suggestions.OrderByDescending(s => s.Score).ThenBy(s => s.TeacherName).ToList();
    }

    private static string ToFa(int n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in n.ToString(System.Globalization.CultureInfo.InvariantCulture))
            sb.Append(ch is >= '0' and <= '9' ? (char)('۰' + (ch - '0')) : ch);
        return sb.ToString();
    }
}