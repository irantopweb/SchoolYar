using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.TimetableEngine;

/// <summary>یک جمله از تابع هدف در گزارش ممیزی (Phase 2 — بخش ۲).</summary>
public sealed class ObjectiveTerm
{
    /// <summary>کد جمله (S1..S12، UNC).</summary>
    public required string Code { get; init; }
    public required string NameFa { get; init; }
    /// <summary>مقدار نقض/پاداش خام (قبل از مقیاس).</summary>
    public required double Violation { get; init; }
    /// <summary>وزن خام کاربر.</summary>
    public required double Weight { get; init; }
    /// <summary>ضریب صحیح اعمال‌شده در CP-SAT (وزن × WeightScale با گردکردن).</summary>
    public required long ScaledCoefficient { get; init; }
    /// <summary>سهم دقیق از تابع هدف (ضریب × مقدار) — جمع همهٔ اجزا = امتیاز کل.</summary>
    public required long Contribution { get; init; }
}

/// <summary>گزارش ممیزی مستقل امتیاز برنامه: بازمحاسبهٔ جمله‌به‌جمله بدون استفاده از خروجی solver.</summary>
public sealed class ObjectiveAuditReport
{
    public required double SolverObjective { get; init; }
    /// <summary>امتیاز بازمحاسبه‌شده (جمع دقیق جملات صحیح).</summary>
    public required long RecomputedObjective { get; init; }
    /// <summary>تفاوت بازمحاسبه‌شده − solver (باید صفر یا در محدوده خطای مجاز باشد).</summary>
    public required long Difference { get; init; }
    public required bool WithinTolerance { get; init; }
    public required double Tolerance { get; init; }
    public required IReadOnlyList<ObjectiveTerm> Terms { get; init; }
    /// <summary>توضیح فارسی متدولوژی مقیاس و تفاوت با تفکیک نمایشی SoftBreakdown.</summary>
    public required string ExplanationFa { get; init; }
}

/// <summary>
/// ممیزی مستقل تابع هدف (Phase 2 — بخش ۲): امتیاز برنامه را مستقیماً از
/// خودِ جدول زمان‌بندی بازمحاسبه می‌کند، نه از خروجی solver. هر جملهٔ مدل
/// (S1..S12 و جریمهٔ بدون‌پوشش) با همان ضرایب صحیح CP-SAT
/// (وزن × <see cref="TimetableConstants.WeightScale"/> با گردکردن به نزدیک‌ترین صحیح)
/// بازتولید می‌شود. اختلاف با امتیاز solver باید صفر (یا حداکثر در محدوده
/// خطای عددی مجاز) باشد؛ در غیر این صورت WithinTolerance=false و گزارش
/// باید بررسی شود. این کلاس هیچ منطقی از CpsatTimetableSolver استفاده نمی‌کند.
/// </summary>
public static class ObjectiveAuditor
{
    public static ObjectiveAuditReport Audit(
        TimetableProblem problem, TimetableSolution solution, double tolerance = 0.5)
    {
        var w = problem.Weights;
        int pCount = problem.PeriodsPerDay;
        var slots = solution.Slots;
        var terms = new List<ObjectiveTerm>();
        long total = 0;

        void Add(string code, string nameFa, double violation, double weight, long coeff, long contribution)
        {
            terms.Add(new ObjectiveTerm
            {
                Code = code, NameFa = nameFa, Violation = violation,
                Weight = weight, ScaledCoefficient = coeff, Contribution = contribution,
            });
            total += contribution;
        }

        var teachersById = problem.Teachers.ToDictionary(t => t.Id);
        var breakPeriods = problem.IdlePolicy.BreakPeriods;

        // معلم مسئول هر زوج (کلاس،درس): از زنگ‌های Place‌شده یا از زوج‌های بدون‌پوشش (z افشا شده)
        var assignedTeacher = new Dictionary<(Guid, Guid), Guid>();
        foreach (var s in slots)
            assignedTeacher.TryAdd((s.ClassroomId, s.SubjectId), s.TeacherId);
        foreach (var u in solution.UncoveredPairs)
            assignedTeacher.TryAdd((u.ClassroomId, u.SubjectId), u.TeacherId);

        // S1: شکاف (بیکاری) معلمان — زنگ‌های میانی بین اولین و آخرین زنگ روز (بدون زنگ تفریح)
        if (w.TeacherIdleGap > 0)
        {
            long wi = TimetableConstants.ScaleWeight(w.TeacherIdleGap);
            long idleTotal = 0;
            foreach (var teacherGrp in slots.GroupBy(s => s.TeacherId))
                foreach (var dayGrp in teacherGrp.GroupBy(s => s.DayOfWeek))
                {
                    var busy = new HashSet<int>(dayGrp.Select(s => s.PeriodIndex));
                    int lo = busy.Min(), hi = busy.Max();
                    for (int p = lo + 1; p < hi; p++)
                    {
                        if (breakPeriods.Contains(p)) continue; // استثنای استراحت رسمی
                        if (!busy.Contains(p)) idleTotal++;
                    }
                }
            Add("S1", "شکاف (بیکاری) معلمان", idleTotal, w.TeacherIdleGap, wi, wi * idleTotal);
        }

        // S2: تجمع چند زنگ یک درس در یک روز (مازاد بیش از ۱)
        if (w.SameDaySubjectCluster > 0)
        {
            long wc = TimetableConstants.ScaleWeight(w.SameDaySubjectCluster);
            long overTotal = slots
                .GroupBy(s => new { s.ClassroomId, s.SubjectId, s.DayOfWeek })
                .Sum(g => Math.Max(0, g.Count() - 1));
            Add("S2", "تجمع درس در یک روز (مازاد)", overTotal, w.SameDaySubjectCluster, wc, wc * overTotal);
        }

        // S3: تجمع دروس سنگین در یک روز (مازاد بیش از ۱)
        if (w.HeavySubjectCluster > 0)
        {
            long wh = TimetableConstants.ScaleWeight(w.HeavySubjectCluster);
            var heavyIds = new HashSet<Guid>(problem.Subjects.Where(s => s.IsHeavy).Select(s => s.Id));
            long overTotal = slots.Where(s => heavyIds.Contains(s.SubjectId))
                .GroupBy(s => new { s.ClassroomId, s.DayOfWeek })
                .Sum(g => Math.Max(0, g.Count() - 1));
            Add("S3", "تجمع دروس سنگین (مازاد)", overTotal, w.HeavySubjectCluster, wh, wh * overTotal);
        }

        // S4: دروس نیازمند تمرکز در زنگ‌های دیرهنگام
        if (w.MorningPreferred > 0)
        {
            long wm = TimetableConstants.ScaleWeight(w.MorningPreferred);
            var morningIds = new HashSet<Guid>(problem.Subjects.Where(s => s.MorningPreferred).Select(s => s.Id));
            long penalty = slots.Where(s => morningIds.Contains(s.SubjectId)).Sum(s => s.PeriodIndex - 1);
            Add("S4", "دروس تمرکزی در زنگ‌های دیرهنگام", penalty, w.MorningPreferred, wm, wm * penalty);
        }

        // S5: خستگی زنگ آخر روز
        if (w.LastPeriodFatigue > 0)
        {
            long wl = TimetableConstants.ScaleWeight(w.LastPeriodFatigue);
            long lastCount = slots.Count(s => s.PeriodIndex == pCount);
            Add("S5", "زنگ آخر روز (خستگی)", lastCount, w.LastPeriodFatigue, wl, wl * lastCount);
        }

        // S6: پاداش ترجیحات معلمان (ضریب منفی؛ دقیقاً فرمول مدل: round(w×pw×WeightScale))
        if (w.TeacherPreference > 0)
        {
            long prefTotal = 0;
            foreach (var ((classId, subjectId), teacherId) in assignedTeacher)
            {
                if (teacherId == Guid.Empty) continue;
                if (!teachersById.TryGetValue(teacherId, out var teacher)) continue;
                if (!teacher.PreferenceWeights.TryGetValue(subjectId, out double pw) || pw <= 0) continue;
                prefTotal += -(long)Math.Round(w.TeacherPreference * pw * TimetableConstants.WeightScale);
            }
            Add("S6", "پاداش ترجیحات معلمان", prefTotal, w.TeacherPreference, 1, prefTotal);
        }

        // S7: تداوم معلم نسبت به برنامهٔ قبل (پاداش −wCont به‌ازای هر زنگ قبلی با معلم یکسان)
        if (w.TeacherContinuity > 0)
        {
            long wCont = TimetableConstants.ScaleWeight(w.TeacherContinuity);
            long kept = 0;
            foreach (var prev in problem.PreviousPlan)
            {
                if (prev.TeacherId is not Guid tid) continue;
                if (assignedTeacher.TryGetValue((prev.ClassroomId, prev.SubjectId), out var assigned) && assigned == tid)
                    kept++;
            }
            Add("S7", "تداوم معلم نسبت به برنامهٔ قبل (پاداش)", kept, w.TeacherContinuity, -wCont, -wCont * kept);
        }

        // S8: پاداش حفظ عیناً زنگ‌های برنامهٔ قبل
        if (w.PreviousSlotRetention > 0)
        {
            long wRet = TimetableConstants.ScaleWeight(w.PreviousSlotRetention);
            long retained = problem.PreviousPlan.Count(prev =>
                slots.Any(s => s.ClassroomId == prev.ClassroomId && s.SubjectId == prev.SubjectId &&
                    s.DayOfWeek == prev.DayOfWeek && s.PeriodIndex == prev.PeriodIndex));
            Add("S8", "حفظ زنگ‌های برنامهٔ قبل (پاداش)", retained, w.PreviousSlotRetention, -wRet, -wRet * retained);
        }

        // S9: ساعات اضافه‌کاری معلمان — بر پایهٔ زنگ‌های Place‌شده.
        // (در حالت عادی placed == ساعات زوج؛ در حالت بدون پوشش، زنگ بدون پوشش
        //  بار تدریس نیست — شمارش زنگ‌ها در هر دو حالت با تعریف بار مدل یکی است)
        if (w.OvertimePenalty > 0)
        {
            long wo = TimetableConstants.ScaleWeight(w.OvertimePenalty);
            long overtimeTotal = 0;
            foreach (var teacher in problem.Teachers)
            {
                long load = slots.Count(s => s.TeacherId == teacher.Id);
                int baseline = Math.Min(TimetableConstants.DefaultFullTimeWeeklyPeriods, teacher.MaxWeeklyPeriods);
                if (load > baseline) overtimeTotal += load - baseline;
            }
            Add("S9", "ساعات اضافه‌کاری معلمان", overtimeTotal, w.OvertimePenalty, wo, wo * overtimeTotal);
        }

        // S10: زنگ خالی دانش‌آموزان بین درس‌ها (فقط وقتی سیاست سختِ NoIntermediateGaps نیست)
        if (!problem.IdlePolicy.NoIntermediateGaps && w.SoftGapPenalty > 0)
        {
            long wg = TimetableConstants.ScaleWeight(w.SoftGapPenalty);
            long gapTotal = 0;
            foreach (var dayGrp in slots.GroupBy(s => new { s.ClassroomId, s.DayOfWeek }))
            {
                var busy = new HashSet<int>(dayGrp.Select(s => s.PeriodIndex));
                int lo = busy.Min(), hi = busy.Max();
                for (int p = lo + 1; p < hi; p++)
                {
                    if (breakPeriods.Contains(p)) continue; // استثنای استراحت رسمی
                    if (!busy.Contains(p)) gapTotal++;
                }
            }
            Add("S10", "زنگ خالی دانش‌آموزان بین درس‌ها", gapTotal, w.SoftGapPenalty, wg, wg * gapTotal);
        }

        // S11: انحراف از توزیع متعادل ساعات روزانه
        if (problem.IdlePolicy.BalancedDailyHours && w.DailyBalancePenalty > 0)
        {
            long wb = TimetableConstants.ScaleWeight(w.DailyBalancePenalty);
            long devTotal = 0;
            foreach (var classroom in problem.Classrooms)
            {
                int classTotal = classroom.RequiredHours.Values.Sum();
                int days = problem.SchoolDays.Count;
                if (days == 0) continue;
                int floorAvg = classTotal / days;
                int ceilAvg = (int)Math.Ceiling((double)classTotal / days);
                foreach (var day in problem.SchoolDays)
                {
                    int dayCount = slots.Count(s => s.ClassroomId == classroom.Id && s.DayOfWeek == day);
                    devTotal += Math.Max(0, Math.Max(dayCount - ceilAvg, floorAvg - dayCount));
                }
            }
            Add("S11", "انحراف از توزیع متعادل روزانه", devTotal, w.DailyBalancePenalty, wb, wb * devTotal);
        }

        // S12: روزهای دارای دقیقاً یک زنگ
        if (problem.IdlePolicy.NoSinglePeriodDays && w.SinglePeriodDayPenalty > 0)
        {
            long wsd = TimetableConstants.ScaleWeight(w.SinglePeriodDayPenalty);
            long singleDays = slots
                .GroupBy(s => new { s.ClassroomId, s.DayOfWeek })
                .Count(g => g.Count() == 1);
            Add("S12", "روزهای با یک زنگ", singleDays, w.SinglePeriodDayPenalty, wsd, wsd * singleDays);
        }

        // UNC: زنگ‌های بدون پوشش (حالت اضطراری) — اولویت واژگانی
        if (problem.AllowUncoveredSlots && w.UncoveredSlotPenalty > 0)
        {
            long wUnc = TimetableConstants.ScaleWeight(w.UncoveredSlotPenalty);
            long uncoveredTotal = solution.UncoveredPairs.Sum(u => u.UncoveredCount);
            Add("UNC", "زنگ بدون پوشش (اضطراری)", uncoveredTotal, w.UncoveredSlotPenalty, wUnc, wUnc * uncoveredTotal);
        }

        long diff = total - (long)Math.Round(solution.ObjectiveValue);
        bool within = Math.Abs((double)diff) <= tolerance;
        string explanation =
            $"متدولوژی: CP-SAT فقط ضرایب صحیح می‌پذیرد؛ هر وزن با WeightScale={TimetableConstants.WeightScale} " +
            $"مقیاس و به نزدیک‌ترین صحیح گرد می‌شود (ScaleWeight). امتیاز solver = جمع همین جملات صحیح است؛ " +
            $"این ممیزی همان جملات را مستقل از زنگ‌های برنامه بازمحاسبه می‌کند. " +
            $"تفاوت با solver: {diff} (محدوده خطای مجاز: ±{tolerance}). " +
            $"توجه: تفکیک نمایشی SoftBreakdown در UI یک تقریب پس‌رویدادی با وزن‌های خام است (فرمول‌های S2/S3 " +
            $"شمارش روز است نه مازاد، و S7 تغییر معلم را می‌شمارد نه پاداش تداوم)؛ بنابراین مجموع آن با " +
            $"امتیاز کل یکسان نیست و نباید مبنای مقایسهٔ سناریوها قرار گیرد — مبنای صحیح، همین گزارش است.";
        return new ObjectiveAuditReport
        {
            SolverObjective = solution.ObjectiveValue,
            RecomputedObjective = total,
            Difference = diff,
            WithinTolerance = within,
            Tolerance = tolerance,
            Terms = terms,
            ExplanationFa = explanation,
        };
    }
}