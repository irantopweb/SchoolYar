using System.Diagnostics;
using System.Globalization;
using Google.OrTools.Sat;
using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.TimetableEngine;

/// <summary>
/// موتور زمان‌بندی CP-SAT (Google OR-Tools 9.x، مجوز Apache-2.0) —
/// مسئلهٔ School Timetabling به‌صورت Constraint Optimization.
///
/// متغیرهای تصمیم:
///   x[c,s,slot]    : کلاس c درس s را در اسلات (روز,زنگ) دارد (bool)
///   z[c,s,t]       : معلم t درس s را به کلاس c در کل هفته تدریس می‌کند (bool)
///   y[c,s,t,slot]  = x ∧ z : تدریس t در آن اسلات (bool) — برای جفت‌های تک‌معلم معادل x
///   busy[t,slot]   = OR y : معلم در آن اسلات مشغول است
///
/// محدودیت‌های سخت: ساعات دقیق هفتگی، تک‌دروسی هر کلاس در هر اسلات، تداخل معلم،
/// صلاحیت، در دسترس‌بودن معلم، سقف ساعت تدریس، زنگ‌های قفل‌شده، روزهای کاری و بازهٔ زنگ.
/// محدودیت‌های نرم (وزن‌دار، حداقلِ جمع جریمه‌ها): شکاف معلمان، تجمع درس/دروس سنگین،
/// اولویت صبح، خستگی زنگ آخر، ترجیحات معلم، تداوم با برنامهٔ قبل.
///
/// معیار توقف: max_time_in_seconds + num_workers. اتمام زمان ≠ ناممکن:
/// وضعیت Feasible با کران/Gap گزارش می‌شود؛ Infeasible فقط با اثبات قطعی solver.
/// </summary>
public sealed class CpsatTimetableSolver
{
    private readonly TimetableProblem _problem;
    private readonly List<(int Day, int Period)> _slots = [];
    private readonly Dictionary<(int Day, int Period), int> _slotIndex = [];
    private readonly Dictionary<Guid, int> _classIdx = [];
    private readonly Dictionary<Guid, int> _subjectIdx = [];
    private readonly Dictionary<Guid, int> _teacherIdx = [];
    private readonly List<(int C, int S, int Hours)> _demandPairs = [];
    private readonly Dictionary<(int C, int S), List<int>> _qualifiedTeachers = [];
    private readonly Dictionary<(int C, int S), BoolVar[]> _x = [];
    private readonly Dictionary<(int C, int S, int T), BoolVar> _z = [];
    private readonly Dictionary<(int C, int S, int T), BoolVar[]> _y = [];
    private readonly Dictionary<(int C, int Slot), List<BoolVar>> _byClassSlot = [];
    private readonly Dictionary<(int T, int Slot), List<BoolVar>> _byTeacherSlot = [];
    private readonly Dictionary<(int C, int DayIdx), List<(BoolVar Var, int Period, int S)>> _byClassDay = [];
    // Phase 2: زنگ‌های بدون پوشش (حالت اضطراری) + زنگ‌های آموزش‌پذیر (سیاست زنگ خالی) + یادداشت‌های اطلاع‌رسانی
    private readonly List<IntVar> _uncoveredVars = [];
    private readonly List<(int C, int S)> _uncoveredPairs = [];
    private List<int> _teachablePeriods = [];
    private readonly List<string> _infoNotes = [];

    public CpsatTimetableSolver(TimetableProblem problem) => _problem = problem;
    /// <summary>حل مسئله و بازگرداندن جواب + متریک‌های کیفیت.</summary>
    /// <param name="cancellationToken">لغو کاربر (جستجو را متوقف می‌کند).</param>
    /// <param name="objectiveSampler">
    /// نمونه‌بردار اختیاری (ثانیه، مقدار فعلی هدف، کران فعلی) — در هر جواب یافت‌شده
    /// صدا زده می‌شود؛ برای نمودارهای زندهٔ داشبورد بنچمارک (Phase 2.1 — بند ۸).
    /// </param>
    public TimetableSolution Solve(CancellationToken cancellationToken = default,
        Action<double, double, double>? objectiveSampler = null)
    {
        var sw = Stopwatch.StartNew();
        BuildIndices();

        if (_problem.PeriodsPerDay < 1 || _problem.PeriodsPerDay > TimetableConstants.MaxPeriodsPerDay)
            return Fail(SolveStatus.ModelInvalid, "تعداد زنگ در روز باید بین ۱ و ۸ باشد.", sw, SolveFailureStage.InputValidation);
        if (_problem.SchoolDays.Count == 0)
            return Fail(SolveStatus.ModelInvalid, "حداقل یک روز تحصیلی لازم است.", sw, SolveFailureStage.InputValidation);
        if (_problem.Classrooms.Count == 0 || _problem.Subjects.Count == 0)
            return Fail(SolveStatus.ModelInvalid, "هیچ کلاس یا درسی تعریف نشده است.", sw, SolveFailureStage.InputValidation);

        // پیش‌بررسی کسری ظرفیت — در حالت عادی (بدون مجوز زنگ بدون پوشش)، هر کسری
        // قطعی یعنی نتیجهٔ کسب‌وکاری Infeasible و solver اجرا نمی‌شود. مسائل
        // اضطراری (AllowUncoveredSlots) چنین جفت‌هایی را «بدون پوشش» می‌کنند.
        if (!_problem.AllowUncoveredSlots)
        {
            var precheckIssues = new List<string>();
            // ۱) جفت (کلاس،درس) بدون معلم واجد صلاحیت
            foreach (var (c, s, hours) in _demandPairs)
                if (_qualifiedTeachers[(c, s)].Count == 0)
                    precheckIssues.Add(
                        $"برای درس «{_problem.Subjects[s].Name}» در کلاس «{_problem.Classrooms[c].Name}» ({hours} زنگ در هفته) هیچ معلم واجد صلاحیتی وجود ندارد.");
            // ۲) تقاضای کلاس از خانه‌های زمانی بیشتر است
            foreach (var g in _demandPairs.GroupBy(d => d.C))
            {
                int demand = g.Sum(d => d.Hours);
                if (demand > _slots.Count)
                    precheckIssues.Add(
                        $"کلاس «{_problem.Classrooms[g.Key].Name}» به {demand} زنگ در هفته نیاز دارد اما فقط {_slots.Count} خانهٔ زمانی وجود دارد ({_problem.SchoolDays.Count} روز × {_problem.PeriodsPerDay} زنگ).");
            }
            // ۳) ساعات یک زوج از ظرفیت تجمیعی معلمان واجد صلاحیت بیشتر است
            foreach (var (c, s, hours) in _demandPairs)
            {
                int cap = _qualifiedTeachers[(c, s)].Sum(t => _problem.Teachers[t].MaxWeeklyPeriods);
                if (hours > cap)
                    precheckIssues.Add(
                        $"{hours} زنگ هفتگی درس «{_problem.Subjects[s].Name}» در کلاس «{_problem.Classrooms[c].Name}» از ظرفیت تجمیعی {_qualifiedTeachers[(c, s)].Count} معلم واجد صلاحیت ({cap} زنگ) بیشتر است.");
            }
            // ۴) ظرفیت تجمیعی کل معلمان از کل تقاضا کمتر است
            int totalDemand = _demandPairs.Sum(d => d.Hours);
            int totalCap = _problem.Teachers.Sum(t => t.MaxWeeklyPeriods);
            if (totalDemand > totalCap)
                precheckIssues.Add(
                    $"مجموع تقاضای مدرسه ({totalDemand} زنگ در هفته) از ظرفیت تجمیعی همهٔ معلمان ({totalCap} زنگ) بیشتر است.");

            if (precheckIssues.Count > 0)
                return Fail(SolveStatus.Infeasible,
                    "پیش‌بررسی کسری ظرفیت قطعی را تشخیص داد؛ solver اجرا نشد. علت‌های انسانی را در گزارش امکان‌پذیری ببینید.",
                    sw, SolveFailureStage.Precheck, precheckIssues);
        }

        var model = new CpModel();
        BuildVariables(model);
        var (hardOk, hardNotes) = AddHardConstraints(model);
        if (!hardOk)
            return Fail(SolveStatus.ModelInvalid, string.Join("؛ ", hardNotes), sw, SolveFailureStage.InputValidation);
        var terms = BuildSoftConstraints(model);
        AddHints(model);

        if (terms.Count == 0)
        {
            var dummy = model.NewBoolVar("objective_zero");
            model.AddLinearConstraint(dummy, 0, 0);
            terms.Add(dummy);
        }
        model.Minimize(Sum(terms));

        var solver = new CpSolver();
        solver.StringParameters =
            $"max_time_in_seconds: {_problem.TimeLimitSeconds}\n" +
            $"num_workers: {_problem.NumWorkers}\n" +
            $"random_seed: {_problem.RandomSeed}\n" +
            "log_to_stdout: false";
        if (cancellationToken.CanBeCanceled)
            cancellationToken.Register(() => { try { solver.StopSearch(); } catch { /* solve تمام شده */ } });

        var timing = new TimingCallback(sw, solver, objectiveSampler);
        var raw = solver.Solve(model, timing);
        sw.Stop();
        var resp = solver.Response!;

        var status = raw switch
        {
            CpSolverStatus.Optimal => SolveStatus.Optimal,
            CpSolverStatus.Feasible => SolveStatus.Feasible,
            CpSolverStatus.Infeasible => SolveStatus.Infeasible,
            CpSolverStatus.ModelInvalid => SolveStatus.ModelInvalid,
            _ => SolveStatus.Unknown,
        };

        var slots = raw is CpSolverStatus.Optimal or CpSolverStatus.Feasible
            ? ExtractSlots(solver)
            : [];
        var uncovered = raw is CpSolverStatus.Optimal or CpSolverStatus.Feasible
            ? ExtractUncovered(solver, slots)
            : [];

        // لغو کاربر: وضعیت مستقل Cancelled — جواب یافت‌شده (اگر هست) برای شفافیت حفظ می‌شود
        if (cancellationToken.IsCancellationRequested)
            status = SolveStatus.Cancelled;

        var notes = new List<string>();
        if (status == SolveStatus.Infeasible)
            notes.Add("solver با اثبات قطعی اعلام کرد مسئله با محدودیت‌های فعلی ناممکن است؛ علت‌های انسانی را در گزارش FeasibilityAnalyzer ببینید.");
        if (status == SolveStatus.Feasible)
            notes.Add("محدودیت زمانی/جستجو تمام شد؛ این جواب «قابل‌قبول» است، نه لزوماً بهینهٔ قطعی.");
        if (resp.BestObjectiveBound > 0 && resp.ObjectiveValue > 0 && status is SolveStatus.Optimal or SolveStatus.Feasible)
            notes.Add($"کران پایین بهینه={resp.BestObjectiveBound:F0}، جواب={resp.ObjectiveValue:F0}، Gap≈{(resp.ObjectiveValue - resp.BestObjectiveBound) / resp.ObjectiveValue * 100:F1}٪");
        if (uncovered.Count > 0)
            notes.Add($"هشدار: {uncovered.Sum(u => u.UncoveredCount)} زنگ بدون پوشش باقی مانده است. این برنامه «کامل» نیست و نباید بدون اذعان صریح کاربر به‌عنوان برنامهٔ معتبر کامل منتشر شود.");
        notes.AddRange(_infoNotes);
        notes.Add($"متغیرهای دودویی: {resp.NumBooleans}، زمان حل: {resp.WallTime:F2}s");

        return new TimetableSolution
        {
            Status = status,
            Slots = slots,
            ObjectiveValue = resp.ObjectiveValue,
            BestBound = status is SolveStatus.Optimal or SolveStatus.Feasible ? resp.BestObjectiveBound : null,
            SolveDuration = sw.Elapsed,
            FirstSolutionAtSeconds = timing.FirstSolutionAt?.TotalSeconds,
            SolutionsFound = timing.SolutionCount,
            SoftBreakdown = ComputeSoftBreakdown(slots),
            SolverNotes = notes,
            UncoveredPairs = uncovered,
            FailureStage = status == SolveStatus.Infeasible ? SolveFailureStage.Solver : SolveFailureStage.None,
            NumVariables = model.Model.Variables.Count,
            NumConstraints = model.Model.Constraints.Count,
        };
    }

    /// <summary>
    /// callback جستجو: زمان اولین جواب و تعداد جواب‌های مشاهده‌شده را ثبت می‌کند
    /// (برای گزارش پیشرفت واقعی در jobهای پس‌زمینه — بند ۱۱ مأموریت).
    /// </summary>
    private sealed class TimingCallback(Stopwatch watch, CpSolver solver, Action<double, double, double>? sampler) : SolutionCallback
    {
        public TimeSpan? FirstSolutionAt { get; private set; }
        public int SolutionCount { get; private set; }
        public override void OnSolutionCallback()
        {
            SolutionCount++;
            FirstSolutionAt ??= watch.Elapsed;
            if (sampler is not null)
            {
                try { sampler(watch.Elapsed.TotalSeconds, solver.ObjectiveValue, solver.BestObjectiveBound); }
                catch { /* پاسخ میانی در این لحظه قابل خواندن نیست — نمونه ثبت نمی‌شود */ }
            }
        }
    }
    // ===================== ساخت ایندکس‌ها =====================
    private void BuildIndices()
    {
        int pCount = _problem.PeriodsPerDay;
        for (int di = 0; di < _problem.SchoolDays.Count; di++)
            for (int p = 1; p <= pCount; p++)
            {
                _slotIndex[(_problem.SchoolDays[di], p)] = _slots.Count;
                _slots.Add((_problem.SchoolDays[di], p));
            }
        for (int i = 0; i < _problem.Classrooms.Count; i++) _classIdx[_problem.Classrooms[i].Id] = i;
        for (int i = 0; i < _problem.Subjects.Count; i++) _subjectIdx[_problem.Subjects[i].Id] = i;
        for (int i = 0; i < _problem.Teachers.Count; i++) _teacherIdx[_problem.Teachers[i].Id] = i;

        foreach (var cl in _problem.Classrooms)
        {
            if (!_classIdx.TryGetValue(cl.Id, out int c)) continue;
            foreach (var (subjId, hours) in cl.RequiredHours)
            {
                if (hours <= 0) continue;
                if (!_subjectIdx.TryGetValue(subjId, out int s)) continue; // درس نامعتبر: analyzer گزارش می‌دهد
                _demandPairs.Add((c, s, hours));
                var quals = new List<int>();
                for (int t = 0; t < _problem.Teachers.Count; t++)
                    if (_problem.Teachers[t].QualifiedSubjectIds.Contains(subjId)) quals.Add(t);
                _qualifiedTeachers[(c, s)] = quals;
            }
        }

        // Phase 2 — بخش ۱: زنگ‌های آموزش‌پذیر (بدون زنگ‌های تفریح رسمی)
        _teachablePeriods = Enumerable.Range(1, _problem.PeriodsPerDay)
            .Where(p => !_problem.IdlePolicy.BreakPeriods.Contains(p))
            .ToList();
    }

    // ===================== متغیرهای تصمیم =====================
    private void BuildVariables(CpModel model)
    {
        foreach (var (c, s, _) in _demandPairs)
        {
            var key = (c, s);
            if (_x.ContainsKey(key)) continue;
            // حالت اضطراری بدون پوشش: جفت (کلاس،درس) بدون معلم واجد صلاحیت →
            // بدون متغیر x/z/y؛ همهٔ زنگ‌هایش بدون پوشش اعلام می‌شوند (هرگز پنهان نمی‌شوند).
            if (_problem.AllowUncoveredSlots && _qualifiedTeachers[key].Count == 0) continue;
            _x[key] = Enumerable.Range(0, _slots.Count)
                .Select(i => model.NewBoolVar($"x_c{c}_s{s}_sl{i}")).ToArray();
            foreach (int t in _qualifiedTeachers[key])
            {
                _z[(c, s, t)] = model.NewBoolVar($"z_c{c}_s{s}_t{t}");
                if (_qualifiedTeachers[key].Count == 1)
                    _y[(c, s, t)] = _x[key]; // تک‌معلم: z ثابت است → y معادل x (بدون متغیر حاصل‌ضرب)
                else
                    _y[(c, s, t)] = Enumerable.Range(0, _slots.Count)
                        .Select(i => model.NewBoolVar($"y_c{c}_s{s}_t{t}_sl{i}")).ToArray();
            }
        }

        foreach (var (c, s, _) in _demandPairs)
            for (int slot = 0; slot < _slots.Count; slot++)
            {
                var xv = _x[(c, s)][slot];
                AddToDict(_byClassSlot, (c, slot), xv);
                int dayIdx = slot / _problem.PeriodsPerDay;
                int period = slot % _problem.PeriodsPerDay + 1;
                AddToDict(_byClassDay, (c, dayIdx), (xv, period, s));
                foreach (int t in _qualifiedTeachers[(c, s)])
                    AddToDict(_byTeacherSlot, (t, slot), _y[(c, s, t)][slot]);
            }
    }

    private static void AddToDict<TKey, TValue>(Dictionary<TKey, List<TValue>> dict, TKey key, TValue value)
        where TKey : notnull
    {
        if (!dict.TryGetValue(key, out var list)) dict[key] = list = [];
        list.Add(value);
    }
    // ===================== محدودیت‌های سخت =====================
    private (bool Ok, List<string> Notes) AddHardConstraints(CpModel model)
    {
        var notes = new List<string>();

        // H1: ساعات دقیق هفتگی هر درس در هر کلاس.
        // حالت اضطراری بدون پوشش (AllowUncoveredSlots): Sum(x) + بدون‌پوشش == ساعات؛
        // جریمهٔ بدون‌پوشش اولویت واژگانی دارد (وزنش ≪ سایر وزن‌ها) تا پوشش کامل همواره ارجح بماند.
        foreach (var (c, s, hours) in _demandPairs)
        {
            if (!_x.TryGetValue((c, s), out var xs))
            {
                // بدون معلم واجد صلاحیت: کل جفت بدون پوشش است (حالت اضطراری)
                var uncFixed = model.NewIntVar(hours, hours, $"unc_c{c}_s{s}");
                _uncoveredVars.Add(uncFixed);
                _uncoveredPairs.Add((c, s));
                continue;
            }
            if (_problem.AllowUncoveredSlots)
            {
                var uncovered = model.NewIntVar(0, hours, $"unc_c{c}_s{s}");
                model.AddLinearConstraint(Sum(xs) + uncovered, hours, hours);
                _uncoveredVars.Add(uncovered);
                _uncoveredPairs.Add((c, s));
            }
            else
                model.AddLinearConstraint(Sum(xs), hours, hours);
        }

        // H2: هر کلاس در هر اسلات حداکثر یک درس
        foreach (var (_, vars) in _byClassSlot)
            model.AddLinearConstraint(Sum(vars), 0, 1);

        // H3: زنگ‌های قفل‌شده ثابت می‌مانند
        foreach (var lockSlot in _problem.LockedSlots)
        {
            if (!_classIdx.TryGetValue(lockSlot.ClassroomId, out int c) ||
                !_subjectIdx.TryGetValue(lockSlot.SubjectId, out int s))
            { notes.Add("زنگ قفل به کلاس یا درس نامعتبر اشاره می‌کند."); continue; }
            if (!_slotIndex.TryGetValue((lockSlot.DayOfWeek, lockSlot.PeriodIndex), out int slot))
            { notes.Add($"زنگ قفل (روز {lockSlot.DayOfWeek}، زنگ {lockSlot.PeriodIndex}) خارج از روزهای کاری یا بازهٔ زنگ است."); continue; }
            if (!_x.TryGetValue((c, s), out var xs))
            { notes.Add("زنگ قفل به درسی اشاره دارد که ساعت هفتگی آن برای آن کلاس صفر است."); continue; }
            model.AddLinearConstraint(xs[slot], 1, 1);
            if (lockSlot.TeacherId is Guid tid && _teacherIdx.TryGetValue(tid, out int t))
            {
                if (_z.TryGetValue((c, s, t), out var zv)) model.AddLinearConstraint(zv, 1, 1);
                else notes.Add("معلمِ زنگ قفل‌شده، صلاحیت تدریس آن درس را ندارد.");
            }
        }

        // H-BLOCKED: اسلات‌های مسدود (تعطیلی کلاس/فضا/روز — Phase 2 اضطراری)
        foreach (var blocked in _problem.BlockedSlots)
        {
            if (!_slotIndex.TryGetValue((blocked.DayOfWeek, blocked.PeriodIndex), out int slot)) continue;
            int? classFilter = null;
            if (blocked.ClassroomId is Guid bc)
            {
                if (!_classIdx.TryGetValue(bc, out int cIdx)) continue; // کلاس نامعتبر: بی‌اثر
                classFilter = cIdx;
            }
            int? subjectFilter = null;
            if (blocked.SubjectId is Guid bs)
            {
                if (!_subjectIdx.TryGetValue(bs, out int sIdx)) continue; // درس نامعتبر: بی‌اثر
                subjectFilter = sIdx;
            }
            foreach (var (c, s, _) in _demandPairs)
            {
                if (classFilter is int cf && cf != c) continue;
                if (subjectFilter is int sf && sf != s) continue;
                if (!_x.TryGetValue((c, s), out var xs)) continue;
                model.AddLinearConstraint(xs[slot], 0, 0);
            }
        }

        // H4: هر (کلاس،درس) دقیقاً یک معلمِ واجد صلاحیت
        foreach (var (c, s, _) in _demandPairs)
        {
            var quals = _qualifiedTeachers[(c, s)];
            if (quals.Count == 0) continue; // جفت کاملاً بدون پوشش (حالت اضطراری): معلمی در این هفته نیست
            if (quals.Count == 1)
                model.AddLinearConstraint(_z[(c, s, quals[0])], 1, 1);
            else
                model.AddLinearConstraint(Sum(quals.Select(t => (LinearExpr)_z[(c, s, t)]).ToList()), 1, 1);
        }

        // H5: y = x ∧ z (فقط جفت‌های چندمعلم؛ تک‌معلم‌ها alias هستند).
        // رمزگذاری صریح و دوطرفه با قیدهای خطی — به‌جای AddMultiplicationEquality که
        // سماتیک overload آن دوطرفه نبود و باعث واگرایی الگوی busy مدل از تخصیص واقعی
        // معلم (z) می‌شد (ناهنجاری S1 با آزمون bisect کشف و رفع شد):
        //   y ≤ x،  y ≤ z،  y ≥ x + z − 1   ⟺   y ⟺ x ∧ z
        foreach (var (c, s, _) in _demandPairs)
        {
            if (_qualifiedTeachers[(c, s)].Count == 1) continue;
            foreach (int t in _qualifiedTeachers[(c, s)])
            {
                var yArr = _y[(c, s, t)];
                var xArr = _x[(c, s)];
                for (int slot = 0; slot < _slots.Count; slot++)
                {
                    var yv = yArr[slot];
                    var xv = xArr[slot];
                    var zv = _z[(c, s, t)];
                    model.AddLinearConstraint(yv - xv, -1, 0);         // y ≤ x
                    model.AddLinearConstraint(yv - zv, -1, 0);         // y ≤ z
                    model.AddLinearConstraint(xv + zv - yv, -1, 1);    // y ≥ x + z − 1
                }
            }
        }

        // H5b: زنگ فقط با حضور معلمش وجود دارد: Σ_t y[c,s,t,slot] == x[c,s,slot].
        // این قید، حفرهٔ نهفتهٔ مدل را می‌بندد: پیش‌تر x می‌توانست در اسلاتی که معلم
        // مسئول آن‌جا در دسترس نیست ۱ شود و «زنگ بدون معلم» تولید گردد (اعتبارسنج
        // مستقل آن را رد می‌کرد، اما مدل نباید به اعتبارسنج تکیه می‌کرد).
        foreach (var (c, s, _) in _demandPairs)
        {
            if (!_x.TryGetValue((c, s), out var xArr)) continue;
            if (_qualifiedTeachers[(c, s)].Count == 1) continue; // تک‌معلم: y هم‌نام x است → تساوی ذاتی است
            for (int slot = 0; slot < _slots.Count; slot++)
            {
                var ySum = _qualifiedTeachers[(c, s)]
                    .Select(t => (LinearExpr)_y[(c, s, t)][slot]).ToList();
                model.AddLinearConstraint(Sum(ySum) - xArr[slot], 0, 0);
            }
        }

        // H6: هر معلم در هر اسلات حداکثر یک کلاس (عدم تداخل)
        foreach (var (_, ys) in _byTeacherSlot)
            model.AddLinearConstraint(Sum(ys), 0, 1);

        // H7: معلم فقط در زمان‌های مجاز خود تدریس کند
        foreach (var teacher in _problem.Teachers)
        {
            if (teacher.UnavailableSlots.Count == 0) continue;
            if (!_teacherIdx.TryGetValue(teacher.Id, out int t)) continue;
            foreach (var (day, period) in teacher.UnavailableSlots)
            {
                if (!_slotIndex.TryGetValue((day, period), out int slot)) continue; // روز غیرکاری: بی‌اثر
                foreach (var (c, s, _) in _demandPairs)
                {
                    if (!_qualifiedTeachers[(c, s)].Contains(t)) continue;
                    model.AddLinearConstraint(_y[(c, s, t)][slot], 0, 0);
                }
            }
        }

        // H8: سقف ساعات مجاز تدریس هر معلم
        foreach (var teacher in _problem.Teachers)
        {
            if (!_teacherIdx.TryGetValue(teacher.Id, out int t)) continue;
            var loadTerms = TeacherLoadTerms(t);
            if (loadTerms.Count > 0)
                model.AddLinearConstraint(Sum(loadTerms), 0, teacher.MaxWeeklyPeriods);
        }

        // Phase 2 — بخش ۱: قیدهای سخت سیاست زنگ خالی دانش‌آموزان/کلاس
        AddIdlePolicyHardConstraints(model, notes);
        // Phase 2 — بخش ۳: Symmetry Breaking معلمان یکسان (فرم استاندارد سالم — بدون حذف جواب بهینه)
        AddTeacherSymmetryBreaking(model);

        return (notes.Count == 0, notes);
    }

    /// <summary>
    /// جملات بار هفتگی معلم:
    /// حالت عادی = Σ ساعات × z (معادل زنگ‌های Place‌شده، فرم فشرده)؛
    /// حالت بدون پوشش = Σ y (زنگ‌های Place‌شده توسط همین معلمِ مسئول) —
    /// چون z هفتگی است و y = x ∧ z، تنها زنگ‌هایی که این معلم مسئولشان
    /// شمرده می‌شوند. (جمع Σx خام همهٔ معلمان واجد را می‌شمرد و ظرفیت را
    /// فشرده می‌کرد — با آزمون کشف و رفع شد.)
    /// </summary>
    private List<LinearExpr> TeacherLoadTerms(int t)
    {
        var loadTerms = new List<LinearExpr>();
        foreach (var (c, s, hours) in _demandPairs)
        {
            if (!_qualifiedTeachers[(c, s)].Contains(t)) continue;
            if (!_problem.AllowUncoveredSlots)
            {
                if (_z.TryGetValue((c, s, t), out var zv)) loadTerms.Add(hours * zv);
            }
            else if (_y.TryGetValue((c, s, t), out var yArr))
                foreach (var yv in yArr) loadTerms.Add(yv);
        }
        return loadTerms;
    }

    // ===================== Phase 2 — سیاست زنگ خالی و تقارن =====================

    /// <summary>
    /// قیدهای سخت سیاست زنگ خالی دانش‌آموزان/کلاس (Phase 2 — بخش ۱):
    /// استثنای زنگ تفریح رسمی، ممنوعیت زنگ خالی میانی، الزام آغاز از زنگ اول،
    /// و کران حداقل/حداکثر زنگ روزانه. همه از <see cref="StudentIdlePolicy"/> می‌آیند
    /// و پیش‌فرض (سیاست آسان‌گیرانه) هیچ قیدی اضافه نمی‌کند.
    /// </summary>
    private void AddIdlePolicyHardConstraints(CpModel model, List<string> notes)
    {
        var policy = _problem.IdlePolicy;
        int pCount = _problem.PeriodsPerDay;

        if (policy.MinPeriodsPerDay is int minP && minP > pCount)
        { notes.Add($"حداقل زنگ روزانه ({minP}) از تعداد زنگ‌های روز ({pCount}) بیشتر است."); return; }
        if (policy.MaxPeriodsPerDay is int maxP && maxP < 1)
        { notes.Add("حداکثر زنگ روزانه باید حداقل ۱ باشد."); return; }
        if (policy.BreakPeriods.Count > 0 && _teachablePeriods.Count == 0)
        { notes.Add("همهٔ زنگ‌های روز به‌عنوان تفریح رسمی تعریف شده‌اند؛ امکان گذاشتن درس وجود ندارد."); return; }

        // زنگ تفریح رسمی: در زنگ‌های تفریح هیچ درسی گذاشته نمی‌شود
        if (policy.BreakPeriods.Count > 0)
            foreach (var (c, s, _) in _demandPairs)
            {
                if (!_x.TryGetValue((c, s), out var xs)) continue;
                foreach (int breakPeriod in policy.BreakPeriods)
                    for (int di = 0; di < _problem.SchoolDays.Count; di++)
                        model.AddLinearConstraint(xs[di * pCount + (breakPeriod - 1)], 0, 0);
            }

        foreach (var classroom in _problem.Classrooms)
        {
            if (!_classIdx.TryGetValue(classroom.Id, out int c)) continue;
            for (int di = 0; di < _problem.SchoolDays.Count; di++)
            {
                // جمع روزانه (زنگ‌های تفریح صفرند؛ جمع همهٔ زنگ‌ها = جمع زنگ‌های آموزش‌پذیر)
                var dayVars = Enumerable.Range(1, pCount).SelectMany(p => GetClassSlotX(c, di, p)).ToList();
                if (dayVars.Count == 0) continue;

                if (policy.MaxPeriodsPerDay is int maxDaily)
                    model.AddLinearConstraint(Sum(dayVars), 0, maxDaily);
                if (policy.MinPeriodsPerDay is int minDaily)
                    model.AddLinearConstraint(Sum(dayVars), minDaily, pCount);

                // الزام آغاز برنامه از اولین زنگ آموزش‌پذیر روز
                if (policy.StartFromFirstPeriod && _teachablePeriods.Count > 0)
                {
                    var firstVars = GetClassSlotX(c, di, _teachablePeriods[0]).ToList();
                    if (firstVars.Count > 0)
                        model.AddLinearConstraint(Sum(firstVars), 1, 1);
                }

                // ممنوعیت زنگ خالی میانی: هر زنگ آموزش‌پذیرِ بین دو زنگ درس‌دار
                // باید خودش درس داشته باشد (H2 تضمین می‌کند هر اسلات ≤۱ درس است).
                // g = [درس قبل ≥۱] ∧ [درس بعد ≥۱] → at ≥ g.
                // (رمزگذاری اصلی before+after−at≤۱ نادرست بود: وقتی after=۰ و
                //  before≥۲، at را بی‌جهت مجبور می‌کرد — با آزمون شکست و اصلاح شد.)
                if (policy.NoIntermediateGaps)
                {
                    var teachables = _teachablePeriods.Where(p => p >= 1 && p <= pCount).ToList();
                    for (int i = 0; i < teachables.Count; i++)
                    {
                        var atVars = GetClassSlotX(c, di, teachables[i]).ToList();
                        if (atVars.Count == 0) continue;
                        var beforeVars = teachables.Take(i).SelectMany(p => GetClassSlotX(c, di, p)).ToList();
                        var afterVars = teachables.Skip(i + 1).SelectMany(p => GetClassSlotX(c, di, p)).ToList();
                        if (beforeVars.Count == 0 || afterVars.Count == 0) continue;
                        int maxB = beforeVars.Count, maxA = afterVars.Count;
                        var atExpr = Sum(atVars.Cast<LinearExpr>().ToList());
                        var beforeExpr = Sum(beforeVars.Cast<LinearExpr>().ToList());
                        var afterExpr = Sum(afterVars.Cast<LinearExpr>().ToList());
                        var g = model.NewBoolVar($"gap_c{c}_d{di}_p{teachables[i]}");
                        model.AddLinearConstraint(beforeExpr - g, 0, maxB);   // g ≤ before
                        model.AddLinearConstraint(afterExpr - g, 0, maxA);    // g ≤ after
                        // g = (before≥۱) ∧ (after≥۱) با نشانگرهای دودویی دقیق:
                        //   aInd=۱ هرگاه درس قبل وجود دارد، bInd=۱ هرگاه درس بعد وجود دارد،
                        //   g ≥ aInd+bInd−۱ و g ≤ min(aInd,bInd) و در نهایت at ≥ g.
                        // رمزگذاری قبلی (kSpan·g ≥ before+after−۱) بیش‌محدودکننده بود:
                        // حالت (before≥۲ ∧ after=۰) — یعنی زنگ‌های خالی انتهای روز پس از
                        // یک بلوک درس — را ناممکن می‌کرد؛ در حالی که H10 فقط «شکاف میان
                        // دو زنگ درس‌دار» را ممنوع می‌کند (خالی‌های ابتدا/انتها مجازند).
                        var aInd = model.NewBoolVar($"gapBefore_c{c}_d{di}_p{teachables[i]}");
                        var bInd = model.NewBoolVar($"gapAfter_c{c}_d{di}_p{teachables[i]}");
                        model.AddLinearConstraint(beforeExpr - maxB * (LinearExpr)aInd, int.MinValue / 2, 0); // before≥۱ ⇒ aInd=۱
                        model.AddLinearConstraint(afterExpr - maxA * (LinearExpr)bInd, int.MinValue / 2, 0);  // after≥۱ ⇒ bInd=۱
                        model.AddLinearConstraint((LinearExpr)aInd + (LinearExpr)bInd - (LinearExpr)g, -1, 1); // g ≥ aInd∧bInd
                        model.AddLinearConstraint((LinearExpr)g - (LinearExpr)aInd, int.MinValue / 2, 0);     // g ≤ aInd
                        model.AddLinearConstraint((LinearExpr)g - (LinearExpr)bInd, int.MinValue / 2, 0);     // g ≤ bInd
                        model.AddLinearConstraint(atExpr - g, 0, 1);          // at ≥ g
                    }
                }
            }
        }
    }
    /// <summary>
    /// Symmetry Breaking (Phase 2 — بخش ۳): دو معلم با پروفایل کلی یکسان
    /// (ظرفیت، محدودیت‌های زمانی، صلاحیت همهٔ دروس، همهٔ ترجیحات) کاملاً
    /// جابه‌لاپذیرند: عوض‌کردن هویت آن‌ها در هر جواب، جوابی هم‌کیفیت می‌دهد.
    /// فرم کانونیک سالم = ترتیب بارهای هفتگی (load(t_k) ≥ load(t_k+1)):
    /// چون یا جواب یا هویت‌جابه‌شدهٔ آن در این ترتیب قرار می‌گیرد، هیچ جواب
    /// بهینه‌ای حذف نمی‌شود. (ترتیب z زوج‌به‌زوج نادرست است: ظرفیت مشترک
    /// معلمان بین زوج‌ها می‌تواند آن را ناممکن کند — آزمون‌شده و حذف شد.)
    /// </summary>
    private void AddTeacherSymmetryBreaking(CpModel model)
    {
        // حالت اضطراری/قفل‌دار: زنگ‌های قفل‌شده، بار هر معلم را عیناً تثبیت می‌کنند.
        // ترتیب‌بندی تقارن بر مبنای Σy (زنگ‌های Place‌شده) ممکن است با توزیع
        // قفل‌شدهٔ برنامهٔ پایه (که در حالت عادی با Σ hours×z ساخته شده) ناسازگار
        // باشد و مسئله را بی‌جهت ناممکن کند؛ تقارن‌شکنی فقط در جستجوی آزاد ارزش
        // دارد، پس با وجود قفل غیرفعال می‌شود.
        if (_problem.LockedSlots.Count > 0) return;
        int applied = 0;
        var groups = _problem.Teachers
            .Select((t, i) => (i, key: GlobalTeacherProfileKey(i)))
            .GroupBy(x => x.key)
            .Where(g => g.Count() > 1);
        foreach (var group in groups)
        {
            var members = group.Select(x => x.i).OrderBy(i => i).ToList();
            for (int k = 0; k + 1 < members.Count; k++)
            {
                var loadA = LoadExpr(members[k]);
                var loadB = LoadExpr(members[k + 1]);
                if (loadA is null || loadB is null) continue;
                int maxP = _problem.Teachers[members[k]].MaxWeeklyPeriods;
                model.AddLinearConstraint(loadA - loadB, 0, maxP + 1); // load(t_k) ≥ load(t_k+1)
                applied++;
            }
        }
        if (applied > 0)
            _infoNotes.Add($"Symmetry Breaking (ترتیب بار معلمان یکسان) روی {applied} جفت اعمال شد؛ هیچ جواب بهینه‌ای حذف نمی‌شود.");
    }

    /// <summary>عبارت بار هفتگی معلم (همان تعریف H8/S9: ساعات×z در حالت عادی، زنگ‌های Place‌شده در حالت اضطراری).</summary>
    private LinearExpr? LoadExpr(int t)
    {
        LinearExpr? acc = null;
        foreach (var term in TeacherLoadTerms(t))
            acc = acc is null ? term : acc + term;
        return acc;
    }

    /// <summary>کلید پروفایل کلی معلم: ظرفیت + صلاحیت‌ها + محدودیت زمانی + همهٔ ترجیحات.</summary>
    private string GlobalTeacherProfileKey(int t)
    {
        var teacher = _problem.Teachers[t];
        string quals = string.Join(",", teacher.QualifiedSubjectIds.OrderBy(g => g));
        string unavail = string.Join(";", teacher.UnavailableSlots
            .OrderBy(u => u.Item1).ThenBy(u => u.Item2)
            .Select(u => $"{u.Item1},{u.Item2}"));
        string prefs = string.Join(";", teacher.PreferenceWeights
            .OrderBy(p => p.Key)
            .Select(p => $"{p.Key:N}:{p.Value.ToString("R", CultureInfo.InvariantCulture)}"));
        return $"{teacher.MaxWeeklyPeriods}|{quals}|{unavail}|{prefs}";
    }

    /// <summary>متغیرهای x درس‌های یک کلاس در اسلات مشخص (خالی اگر درسی آن‌جا نباشد).</summary>
    private IReadOnlyList<BoolVar> GetClassSlotX(int c, int dayIdx, int period)
    {
        int slot = dayIdx * _problem.PeriodsPerDay + (period - 1);
        return _byClassSlot.TryGetValue((c, slot), out var list) ? list : [];
    }

    /// <summary>
    /// استخراج صریح زنگ‌های بدون پوشش (حالت اضطراری) — هرگز پنهان نمی‌شوند.
    /// محاسبه از روی زنگ‌های استخراج‌شده: H1' تضمین می‌کند placed + uncovered == hours.
    /// معلم مسئول زوج (z) نیز افشا می‌شود تا ممیزی تابع هدف (ObjectiveAuditor)
    /// بتواند جملات وابسته به z را دقیقاً بازتولید کند.
    /// </summary>
    private List<UncoveredPair> ExtractUncovered(CpSolver solver, List<SlotAssignment> slots)
    {
        var result = new List<UncoveredPair>();
        if (!_problem.AllowUncoveredSlots) return result;
        foreach (var (c, s, hours) in _demandPairs)
        {
            var cl = _problem.Classrooms[c];
            var sub = _problem.Subjects[s];
            int placed = slots.Count(a => a.ClassroomId == cl.Id && a.SubjectId == sub.Id);
            int uncoveredCount = hours - placed;
            if (uncoveredCount <= 0) continue;
            Guid teacherId = Guid.Empty;
            string teacherName = string.Empty;
            if (_x.TryGetValue((c, s), out _))
                foreach (int t in _qualifiedTeachers[(c, s)])
                    if (_z.TryGetValue((c, s, t), out var zv) && solver.BooleanValue(zv))
                    {
                        teacherId = _problem.Teachers[t].Id;
                        teacherName = _problem.Teachers[t].Name;
                        break;
                    }
            result.Add(new UncoveredPair
            {
                ClassroomId = cl.Id,
                ClassroomName = cl.Name,
                SubjectId = sub.Id,
                SubjectName = sub.Name,
                UncoveredCount = uncoveredCount,
                TeacherId = teacherId,
                TeacherName = teacherName,
            });
        }
        return result;
    }

    // ===================== محدودیت‌های نرم (جریمه‌های وزن‌دار) =====================
    private List<LinearExpr> BuildSoftConstraints(CpModel model)
    {
        var terms = new List<LinearExpr>();
        var w = _problem.Weights;
        int pCount = _problem.PeriodsPerDay;

        // busy[t,slot] = OR حاصل‌ضرب‌ها (فقط معلمان با جفت واجد صلاحیت)
        var busy = new Dictionary<(int T, int Slot), BoolVar>();
        foreach (var ((t, slot), ys) in _byTeacherSlot)
        {
            var b = model.NewBoolVar($"busy_t{t}_sl{slot}");
            model.AddMaxEquality(b, ys.Cast<LinearExpr>());
            busy[(t, slot)] = b;
        }

        // S1: شکاف (بیکاری) میان زنگ‌های یک معلم در یک روز
        if (w.TeacherIdleGap > 0 && busy.Count > 0)
        {
            int wi = TimetableConstants.ScaleWeight(w.TeacherIdleGap);
            foreach (var teacher in _problem.Teachers)
            {
                if (!_teacherIdx.TryGetValue(teacher.Id, out int t)) continue;
                if (!busy.Keys.Any(k => k.T == t)) continue;
                for (int di = 0; di < _problem.SchoolDays.Count; di++)
                    for (int p = 1; p <= pCount; p++)
                    {
                        // استثنای استراحت رسمی: بیکاری در زنگ تفریح، شکاف معلم شمرده نمی‌شود (Phase 2 — بخش ۱)
                        if (_problem.IdlePolicy.BreakPeriods.Contains(p)) continue;
                        int m = p - 1;      // زنگ‌های قبل در همان روز
                        int k = pCount - p; // زنگ‌های بعد در همان روز
                        var b = model.NewBoolVar($"B_t{t}_d{di}_p{p}");
                        var a = model.NewBoolVar($"A_t{t}_d{di}_p{p}");
                        var idle = model.NewBoolVar($"idle_t{t}_d{di}_p{p}");
                        if (m > 0)
                        {
                            var prev = Enumerable.Range(0, m).Select(pp => (LinearExpr)busy[(t, di * pCount + pp)]).ToList();
                            model.AddLinearConstraint(Sum(prev) - m * b, -m, 0); // Σ ≤ m*B
                            model.AddLinearConstraint(Sum(prev) - b, 0, m);      // Σ ≥ B
                        }
                        else model.AddLinearConstraint(b, 0, 0);
                        if (k > 0)
                        {
                            var next = Enumerable.Range(p + 1, k).Select(pp => (LinearExpr)busy[(t, di * pCount + (pp - 1))]).ToList();
                            model.AddLinearConstraint(Sum(next) - k * a, -k, 0);
                            model.AddLinearConstraint(Sum(next) - a, 0, k);
                        }
                        else model.AddLinearConstraint(a, 0, 0);
                        // idle = B ∧ A ∧ ¬busyAt — «بیکاری واقعی» (زنگ میانی که خودِ معلم
                        // درس دارد، بیکاری نیست). رمزگذاری قدیمی idle ≥ B+A−1 زنگ‌های
                        // میانیِ بلوک درس‌دار را هم جریمه می‌کرد (ناهنجاری S1 با آزمون کشف شد).
                        var busyAt = busy[(t, di * pCount + (p - 1))];
                        model.AddLinearConstraint(idle - b, -1, 0);               // idle ≤ B
                        model.AddLinearConstraint(idle - a, -1, 0);               // idle ≤ A
                        model.AddLinearConstraint(idle + busyAt, 0, 1);           // idle ≤ 1 − busyAt
                        model.AddLinearConstraint(b + a - busyAt - idle, -2, 1);  // idle ≥ B + A − 1 − busyAt
                        terms.Add(wi * idle);
                    }
            }
        }

        // S2: تجمع چند زنگ یک درس در یک روز (جریمهٔ پلکانی)
        if (w.SameDaySubjectCluster > 0)
        {
            int wc = TimetableConstants.ScaleWeight(w.SameDaySubjectCluster);
            foreach (var ((c, dayIdx), lst) in _byClassDay)
                foreach (var grp in lst.GroupBy(g => g.S))
                {
                    // پلکانی دقیق: has = OR زنگ‌های درس در روز (AddMaxEquality) و جریمه = Σ − has
                    // یعنی max(0, Σ−1) — مقدارش در هر جوابی (حتی Feasible با اتمام زمان)
                    // دقیقاً از خود جواب محاسبه می‌شود. نسخهٔ قدیمی (IntVar با قید
                    // یک‌طرفهٔ over ≥ Σ−1) در جواب‌های time-limit می‌توانست over را
                    // بالاتر از کران پایین نگه دارد و امتیاز مدل را با بازمحاسبهٔ
                    // مستقل (ObjectiveAuditor) واگرا کند (آزمون UncoveredMode کشف کرد).
                    var grpVars = grp.Select(g => (LinearExpr)g.Var).ToList();
                    var has = model.NewBoolVar($"has_c{c}_s{grp.Key}_d{dayIdx}");
                    model.AddMaxEquality(has, grpVars);
                    terms.Add(wc * (Sum(grpVars) - (LinearExpr)has));
                }
        }

        // S3: تجمع دروس سنگین در یک روز (جریمهٔ پلکانی)
        if (w.HeavySubjectCluster > 0)
        {
            int wh = TimetableConstants.ScaleWeight(w.HeavySubjectCluster);
            var heavySubjectIdx = new HashSet<int>(
                _problem.Subjects.Select((s, i) => s.IsHeavy ? i : -1).Where(i => i >= 0));
            foreach (var ((c, dayIdx), lst) in _byClassDay)
            {
                var heavyVars = lst.Where(g => heavySubjectIdx.Contains(g.S))
                    .Select(g => (LinearExpr)g.Var).ToList();
                if (heavyVars.Count < 2) continue;
                // پلکانی دقیق (مانند S2): جریمه = Σ − OR = max(0, Σ−1) در هر جواب،
                // بدون وابستگی به کران‌پایانی که در جستجوی time-limit شل می‌ماند.
                var hasH = model.NewBoolVar($"hasH_c{c}_d{dayIdx}");
                model.AddMaxEquality(hasH, heavyVars);
                terms.Add(wh * (Sum(heavyVars) - (LinearExpr)hasH));
            }
        }
        // S4: دروس نیازمند تمرکز در زنگ‌های ابتدایی روز
        if (w.MorningPreferred > 0)
        {
            int wm = TimetableConstants.ScaleWeight(w.MorningPreferred);
            foreach (var (c, s, _) in _demandPairs)
            {
                if (!_problem.Subjects[s].MorningPreferred) continue;
                for (int slot = 0; slot < _slots.Count; slot++)
                {
                    int period = _slots[slot].Period;
                    if (period > 1) terms.Add(wm * (period - 1) * _x[(c, s)][slot]);
                }
            }
        }

        // S5: خستگی زنگ آخر روز
        if (w.LastPeriodFatigue > 0)
        {
            int wl = TimetableConstants.ScaleWeight(w.LastPeriodFatigue);
            foreach (var (c, s, _) in _demandPairs)
                foreach (int day in _problem.SchoolDays)
                    if (_slotIndex.TryGetValue((day, pCount), out int slot))
                        terms.Add(wl * _x[(c, s)][slot]);
        }

        // S6: ترجیحات معلمان (پاداش → ضریب منفی در minimize)
        if (w.TeacherPreference > 0)
        {
            foreach (var (c, s, _) in _demandPairs)
                foreach (int t in _qualifiedTeachers[(c, s)])
                {
                    var teacher = _problem.Teachers[t];
                    if (!teacher.PreferenceWeights.TryGetValue(_problem.Subjects[s].Id, out double pw) || pw <= 0) continue;
                    int coeff = -(int)Math.Round(w.TeacherPreference * pw * TimetableConstants.WeightScale);
                    if (coeff != 0) terms.Add(coeff * _z[(c, s, t)]);
                }
        }

        // S7: تداوم معلم نسبت به برنامهٔ قبل (کاهش تغییرات)
        if (w.TeacherContinuity > 0)
        {
            int wCont = TimetableConstants.ScaleWeight(w.TeacherContinuity);
            foreach (var prev in _problem.PreviousPlan)
            {
                if (prev.TeacherId is not Guid tid) continue;
                if (!_teacherIdx.TryGetValue(tid, out int t)) continue;
                if (!_classIdx.TryGetValue(prev.ClassroomId, out int c)) continue;
                if (!_subjectIdx.TryGetValue(prev.SubjectId, out int s)) continue;
                if (_z.TryGetValue((c, s, t), out var zv))
                    terms.Add(-wCont * zv); // پاداش حفظ معلم (عرض ثابت حذف شد)
            }
        }

        // S8 (Phase 2): پاداش حفظ عیناً زنگ‌های برنامهٔ قبل — مبنای سناریوی «کمترین تغییر برنامه»
        if (w.PreviousSlotRetention > 0)
        {
            int wRet = TimetableConstants.ScaleWeight(w.PreviousSlotRetention);
            foreach (var prev in _problem.PreviousPlan)
            {
                if (!_classIdx.TryGetValue(prev.ClassroomId, out int c)) continue;
                if (!_subjectIdx.TryGetValue(prev.SubjectId, out int s)) continue;
                if (!_slotIndex.TryGetValue((prev.DayOfWeek, prev.PeriodIndex), out int slot)) continue;
                if (!_x.TryGetValue((c, s), out var xs)) continue;
                terms.Add(-wRet * xs[slot]);
            }
        }

        // S9 (Phase 2): جریمهٔ اضافه‌کاری معلم (فراتر از ساعات موظفی) — مبنای سناریوی «کمترین هزینه عملیاتی»
        if (w.OvertimePenalty > 0)
        {
            int wo = TimetableConstants.ScaleWeight(w.OvertimePenalty);
            foreach (var teacher in _problem.Teachers)
            {
                if (!_teacherIdx.TryGetValue(teacher.Id, out int t)) continue;
                var loadTerms = TeacherLoadTerms(t);
                if (loadTerms.Count == 0) continue;
                int baseline = Math.Min(TimetableConstants.DefaultFullTimeWeeklyPeriods, teacher.MaxWeeklyPeriods);
                int maxP = teacher.MaxWeeklyPeriods;
                var ot = model.NewIntVar(0, maxP, $"ot_t{t}");
                var load = Sum(loadTerms);
                // e ⟺ load ≥ baseline+1: دوقطبی‌سازی تا ot دقیقاً max(0, load−baseline) شود.
                // قید یک‌طرفهٔ قدیمی (ot ≥ load−baseline) در جواب‌های time-limit می‌توانست
                // ot را بالاتر از کران پایین نگه دارد و امتیاز مدل را با بازمحاسبهٔ مستقل
                // (ObjectiveAuditor) واگرا کند — با DIAG ممیزی اضطراری کشف شد.
                var e = model.NewBoolVar($"otb_t{t}");
                model.AddLinearConstraint(load - (baseline + 1) * (LinearExpr)e, 0, maxP + 1);                        // e=1 → load ≥ baseline+1
                model.AddLinearConstraint(load + (maxP - baseline) * (LinearExpr)e, -(maxP + 1), maxP);               // e=0 → load ≤ baseline
                model.AddLinearConstraint(load - ot, -(maxP + 1), baseline);                                          // ot ≥ load − baseline
                model.AddLinearConstraint(ot - load + (maxP + 1) * (LinearExpr)e, -(2 * maxP + 2), baseline + maxP + 1); // e=1 → ot ≤ load−baseline
                model.AddLinearConstraint(ot - (maxP + 1) * (LinearExpr)e, -(maxP + 1), 0);                           // e=0 → ot = 0
                terms.Add(wo * ot);
            }
        }

        // S10 (Phase 2): جریمهٔ نرم زنگ خالی بین درس‌ها (وقتی سیاست NoIntermediateGaps سخت نیست)
        if (!_problem.IdlePolicy.NoIntermediateGaps && w.SoftGapPenalty > 0)
        {
            int wg = TimetableConstants.ScaleWeight(w.SoftGapPenalty);
            foreach (var classroom in _problem.Classrooms)
            {
                if (!_classIdx.TryGetValue(classroom.Id, out int c)) continue;
                for (int di = 0; di < _problem.SchoolDays.Count; di++)
                {
                    var teachables = _teachablePeriods.Where(p => p >= 1 && p <= pCount).ToList();
                    for (int i = 1; i < teachables.Count - 1; i++)
                    {
                        var beforeVars = teachables.Take(i).SelectMany(p => GetClassSlotX(c, di, p)).ToList();
                        var afterVars = teachables.Skip(i + 1).SelectMany(p => GetClassSlotX(c, di, p)).ToList();
                        var atVars = GetClassSlotX(c, di, teachables[i]).ToList();
                        if (beforeVars.Count == 0 || afterVars.Count == 0 || atVars.Count == 0) continue;
                        // اندیکاتورها: hasBefore/hasAfter = «درس قبل/بعد وجود دارد»، atInd = «در همین زنگ درس هست».
                        // رمزگذاری قدیمی (جمع خام before+after−at−g ≤ 1 با g بولین) نادرست بود: چون جمع‌ها
                        // می‌توانند بیش از ۲ شوند (چند درس قبل و بعد از یک زنگ خالی)، عملاً به محدودیت سخت
                        // «زنگ خالی مجاز نیست» تبدیل می‌شد و با قفل‌کردن زنگ‌های برنامهٔ پایه مدل را
                        // در presolve ناممکن می‌کرد (با DIAG حالت اضطراری کشف و اصلاح شد — الگوی درست
                        // همان اندیکاتورهای S1/S2 است).
                        var hasBefore = model.NewBoolVar($"sbef_c{c}_d{di}_p{teachables[i]}");
                        model.AddMaxEquality(hasBefore, beforeVars.Cast<LinearExpr>());
                        var hasAfter = model.NewBoolVar($"saft_c{c}_d{di}_p{teachables[i]}");
                        model.AddMaxEquality(hasAfter, afterVars.Cast<LinearExpr>());
                        var atInd = model.NewBoolVar($"sat_c{c}_d{di}_p{teachables[i]}");
                        model.AddMaxEquality(atInd, atVars.Cast<LinearExpr>());
                        var g = model.NewBoolVar($"sgap_c{c}_d{di}_p{teachables[i]}");
                        // g ≥ hasBefore ∧ hasAfter ∧ ¬at: فقط در حالت شکاف واقعی (زنگ خالی میان
                        // دو درس) g به ۱ مجبور است؛ کمینه‌سازی در بقیهٔ حالات آن را صفر نگه
                        // می‌دارد — رمزگذاری همیشه قابل اجرا (بدون preload ناسازگار).
                        model.AddLinearConstraint(hasBefore + hasAfter - atInd - g, -2, 1);
                        // کران‌های بالا (g = AND دقیقاً، نه فقط ≥): در جواب‌های time-limit
                        // g بالاتر از کران پایین شل نمی‌ماند → امتیاز مدل با بازمحاسبهٔ
                        // مستقل یکی می‌ماند (الگوی دقیق‌سازی S1/S2).
                        model.AddLinearConstraint(g - hasBefore, -1, 0);  // g ≤ hasBefore
                        model.AddLinearConstraint(g - hasAfter, -1, 0);   // g ≤ hasAfter
                        model.AddLinearConstraint(g + atInd, 0, 1);       // g ≤ 1 − atInd
                        terms.Add(wg * g);
                    }
                }
            }
        }

        // S11 (Phase 2): جریمهٔ انحراف از توزیع متعادل ساعات روزانه
        if (_problem.IdlePolicy.BalancedDailyHours && w.DailyBalancePenalty > 0)
        {
            int wb = TimetableConstants.ScaleWeight(w.DailyBalancePenalty);
            foreach (var classroom in _problem.Classrooms)
            {
                if (!_classIdx.TryGetValue(classroom.Id, out int c)) continue;
                int total = classroom.RequiredHours.Values.Sum();
                int days = _problem.SchoolDays.Count;
                if (days == 0) continue;
                int floorAvg = total / days;
                int ceilAvg = (int)Math.Ceiling((double)total / days);
                for (int di = 0; di < days; di++)
                {
                    var dayVars = Enumerable.Range(1, pCount).SelectMany(p => GetClassSlotX(c, di, p)).ToList();
                    if (dayVars.Count == 0) continue;
                    var dev = model.NewIntVar(0, pCount, $"bal_c{c}_d{di}");
                    var daySum = Sum(dayVars);
                    // dev ≥ daySum − ceilAvg  و  dev ≥ floorAvg − daySum → انحراف از بازهٔ مجاز
                    // رمزگذاری قبلی (dev − daySum ≤ −floorAvg) با dev ≥ 0 معادل قید سخت
                    // «daySum ≥ floorAvg در هر روز» بود — یعنی جریمهٔ نرم، محدودیت سخت
                    // پنهان می‌ساخت و روزهای کم‌زنگ (مثلاً در بازبرنامه‌ریزی اضطراری با
                    // زنگ‌های قفل‌شده) را ناممکن می‌کرد. شکل درست: daySum + dev ≥ floorAvg.
                    model.AddLinearConstraint(daySum - dev, -(pCount + 1), ceilAvg);
                    model.AddLinearConstraint(daySum + dev, floorAvg, 2 * pCount);
                    terms.Add(wb * dev);
                }
            }
        }

        // S12 (Phase 2): جریمهٔ هر روز دارای دقیقاً یک زنگ
        if (_problem.IdlePolicy.NoSinglePeriodDays && w.SinglePeriodDayPenalty > 0)
        {
            int wsd = TimetableConstants.ScaleWeight(w.SinglePeriodDayPenalty);
            foreach (var classroom in _problem.Classrooms)
            {
                if (!_classIdx.TryGetValue(classroom.Id, out int c)) continue;
                for (int di = 0; di < _problem.SchoolDays.Count; di++)
                {
                    var dayVars = Enumerable.Range(1, pCount).SelectMany(p => GetClassSlotX(c, di, p)).ToList();
                    if (dayVars.Count == 0) continue;
                    var daySum = Sum(dayVars);
                    var b = model.NewBoolVar($"single_c{c}_d{di}");
                    // d = max(daySum − 1, 1 − daySum, 0)؛ b ≥ 1 − d یعنی b=۱ دقیقاً وقتی daySum=۱
                    // (کمینه‌سازی، d و b را به مقدار دقیقشان می‌راند — بدون AddAllowedAssignments)
                    var d = model.NewIntVar(0, pCount, $"sdist_c{c}_d{di}");
                    model.AddLinearConstraint(daySum - d, -1000, 1);          // d ≥ daySum − 1
                    model.AddLinearConstraint(daySum + d, 1, 2 * pCount);      // d ≥ 1 − daySum
                    model.AddLinearConstraint(b + d, 1, 1 + pCount);           // b ≥ 1 − d
                    terms.Add(wsd * b);
                }
            }
        }

        // جریمهٔ زنگ بدون پوشش (حالت اضطراری) — اولویت واژگانی: وزن آن ≫ سایر وزن‌هاست
        // تا هیچ بهبود کیفی/هزینه‌ای هرگز توجیه پوشش‌ندادن یک زنگ را نداشته باشد.
        if (w.UncoveredSlotPenalty > 0 && _uncoveredVars.Count > 0)
        {
            int wUnc = TimetableConstants.ScaleWeight(w.UncoveredSlotPenalty);
            foreach (var uncVar in _uncoveredVars)
                terms.Add(wUnc * uncVar);
        }

        return terms;
    }

    // ===================== Warm-start از برنامهٔ قبلی =====================
    /// <summary>
    ///hintهای warm-start: چیدمان درس‌ها (x) و معلم (z) از برنامهٔ قبل.
    /// نکتهٔ مهم (آزمون‌شده با OR-Tools 9.15): hintهای متناقض مدل را ModelInvalid می‌کنند؛
    /// بنابراین hint z فقط وقتی emitted می‌شود که برنامهٔ قبل برای یک (کلاس،درس)
    /// تک‌معلمِ یکتا نشان دهد (وگرنه با H4 «دقیقاً یک معلم» در تناقض است)،
    /// و هر اسلات کلاس حداکثر یک hint x می‌گیرد (وگرنه با H2 در تناقض است).
    /// </summary>
    private void AddHints(CpModel model)
    {
        var xSlotHinted = new HashSet<(int C, int Slot)>();
        var zCandidates = new Dictionary<(int C, int S), HashSet<int>>();
        foreach (var prev in _problem.PreviousPlan)
        {
            if (!_classIdx.TryGetValue(prev.ClassroomId, out int c)) continue;
            if (!_subjectIdx.TryGetValue(prev.SubjectId, out int s)) continue;
            if (!_slotIndex.TryGetValue((prev.DayOfWeek, prev.PeriodIndex), out int slot)) continue;
            if (xSlotHinted.Add((c, slot)) && _x.TryGetValue((c, s), out var xs))
                model.AddHint(xs[slot], true);
            if (prev.TeacherId is Guid tid && _teacherIdx.TryGetValue(tid, out int t)
                && _z.ContainsKey((c, s, t)))
            {
                if (!zCandidates.TryGetValue((c, s), out var set))
                    zCandidates[(c, s)] = set = [];
                set.Add(t);
            }
        }
        foreach (var ((c, s), teachers) in zCandidates)
            if (teachers.Count == 1) // ادامهٔ بدون ابهام؛ hintهای چندنمایی با H4 تناقض دارند
                model.AddHint(_z[(c, s, teachers.First())], true);
    }
    // ===================== استخراج جواب =====================
    private List<SlotAssignment> ExtractSlots(CpSolver solver)
    {
        var result = new List<SlotAssignment>();
        foreach (var (c, s, _) in _demandPairs)
        {
            if (!_x.TryGetValue((c, s), out var xs)) continue; // جفت کاملاً بدون پوشش (حالت اضطراری)
            var cl = _problem.Classrooms[c];
            var sub = _problem.Subjects[s];
            for (int slot = 0; slot < xs.Length; slot++)
            {
                if (!solver.BooleanValue(xs[slot])) continue;
                var (day, period) = _slots[slot];
                Guid teacherId = Guid.Empty;
                var teacherName = "";
                foreach (int t in _qualifiedTeachers[(c, s)])
                    if (solver.BooleanValue(_z[(c, s, t)]))
                    {
                        teacherId = _problem.Teachers[t].Id;
                        teacherName = _problem.Teachers[t].Name;
                        break;
                    }
                result.Add(new SlotAssignment
                {
                    ClassroomId = cl.Id,
                    ClassroomName = cl.Name,
                    SubjectId = sub.Id,
                    SubjectName = sub.Name,
                    TeacherId = teacherId,
                    TeacherName = teacherName,
                    DayOfWeek = day,
                    PeriodIndex = period,
                });
            }
        }
        return result;
    }

    // ===================== متریک‌های نرم (مستقل از solver — از روی جواب محاسبه) =====================
    private List<SoftMetric> ComputeSoftBreakdown(List<SlotAssignment> slots)
    {
        var metrics = new List<SoftMetric>();
        if (slots.Count == 0) return metrics;
        var w = _problem.Weights;

        // S1: شکاف‌های میان زنگ‌های هر معلم در هر روز
        int idleCount = 0;
        foreach (var teacherGrp in slots.GroupBy(s => s.TeacherId))
            foreach (var dayGrp in teacherGrp.GroupBy(s => s.DayOfWeek))
            {
                var periods = dayGrp.Select(s => s.PeriodIndex).ToList();
                int lo = periods.Min(), hi = periods.Max();
                var set = new HashSet<int>(periods);
                for (int p = lo; p <= hi; p++)
                    if (!set.Contains(p)) idleCount++;
            }
        metrics.Add(new SoftMetric { NameFa = "شکاف (بیکاری) معلمان", Violation = idleCount, Weight = w.TeacherIdleGap });

        // S2: تجمع درس در یک روز
        int clusterCount = slots
            .GroupBy(s => new { s.ClassroomId, s.SubjectId, s.DayOfWeek })
            .Count(g => g.Count() >= 2);
        metrics.Add(new SoftMetric { NameFa = "تجمع درس در یک روز", Violation = clusterCount, Weight = w.SameDaySubjectCluster });

        // S3: تجمع دروس سنگین
        var heavyIds = new HashSet<Guid>(_problem.Subjects.Where(s => s.IsHeavy).Select(s => s.Id));
        int heavyCount = slots.Where(s => heavyIds.Contains(s.SubjectId))
            .GroupBy(s => new { s.ClassroomId, s.DayOfWeek })
            .Count(g => g.Count() >= 2);
        metrics.Add(new SoftMetric { NameFa = "تجمع دروس سنگین در یک روز", Violation = heavyCount, Weight = w.HeavySubjectCluster });

        // S4: جریمهٔ زنگ دیرهنگام دروس تمرکزی
        var morningIds = new HashSet<Guid>(_problem.Subjects.Where(s => s.MorningPreferred).Select(s => s.Id));
        int morningPenalty = slots.Where(s => morningIds.Contains(s.SubjectId)).Sum(s => s.PeriodIndex - 1);
        metrics.Add(new SoftMetric { NameFa = "دروس تمرکزی در زنگ‌های دیرهنگام", Violation = morningPenalty, Weight = w.MorningPreferred });

        // S5: زنگ آخر روز
        int lastCount = slots.Count(s => s.PeriodIndex == _problem.PeriodsPerDay);
        metrics.Add(new SoftMetric { NameFa = "زنگ آخر روز (خستگی)", Violation = lastCount, Weight = w.LastPeriodFatigue });

        // S6: پاداش ترجیحات (سهم منفی)
        double prefReward = 0;
        var teacherById = _problem.Teachers.ToDictionary(t => t.Id);
        foreach (var s in slots)
            if (teacherById.TryGetValue(s.TeacherId, out var teacher) &&
                teacher.PreferenceWeights.TryGetValue(s.SubjectId, out double pw))
                prefReward += pw;
        metrics.Add(new SoftMetric { NameFa = "پاداش ترجیحات معلمان", Violation = prefReward, Weight = -w.TeacherPreference });

        // S7: تغییر معلم نسبت به برنامهٔ قبل
        int changed = 0;
        foreach (var prev in _problem.PreviousPlan)
        {
            var match = slots.FirstOrDefault(s => s.ClassroomId == prev.ClassroomId && s.SubjectId == prev.SubjectId);
            if (match is not null && prev.TeacherId is Guid pt && match.TeacherId != pt) changed++;
        }
        metrics.Add(new SoftMetric { NameFa = "تغییر معلم نسبت به برنامهٔ قبل", Violation = changed, Weight = w.TeacherContinuity });

        // ---- متریک‌های Phase 2 (فقط وقتی وزن/سیاست متناظر فعال است) ----

        // S8: پاداش حفظ زنگ‌های برنامهٔ قبل
        if (w.PreviousSlotRetention > 0)
        {
            int retained = _problem.PreviousPlan.Count(prev =>
                slots.Any(s => s.ClassroomId == prev.ClassroomId && s.SubjectId == prev.SubjectId &&
                    s.DayOfWeek == prev.DayOfWeek && s.PeriodIndex == prev.PeriodIndex));
            metrics.Add(new SoftMetric { NameFa = "حفظ زنگ‌های برنامهٔ قبل (پاداش)", Violation = retained, Weight = -w.PreviousSlotRetention });
        }

        // S9: ساعات اضافه‌کاری معلمان
        if (w.OvertimePenalty > 0)
        {
            double overtime = 0;
            foreach (var teacher in _problem.Teachers)
            {
                int load = slots.Count(s => s.TeacherId == teacher.Id);
                int baseline = Math.Min(TimetableConstants.DefaultFullTimeWeeklyPeriods, teacher.MaxWeeklyPeriods);
                if (load > baseline) overtime += load - baseline;
            }
            metrics.Add(new SoftMetric { NameFa = "ساعات اضافه‌کاری معلمان", Violation = overtime, Weight = w.OvertimePenalty });
        }

        // زنگ‌های بدون پوشش (حالت اضطراری) — صریحاً گزارش می‌شوند
        if (_problem.AllowUncoveredSlots && w.UncoveredSlotPenalty > 0)
        {
            int uncoveredTotal = 0;
            foreach (var classroom in _problem.Classrooms)
                foreach (var (subjId, required) in classroom.RequiredHours)
                {
                    int placed = slots.Count(s => s.ClassroomId == classroom.Id && s.SubjectId == subjId);
                    if (placed < required) uncoveredTotal += required - placed;
                }
            metrics.Add(new SoftMetric { NameFa = "زنگ بدون پوشش (اضطراری)", Violation = uncoveredTotal, Weight = w.UncoveredSlotPenalty });
        }

        // S10: زنگ خالی دانش‌آموزان بین درس‌ها (نرم)
        if (!_problem.IdlePolicy.NoIntermediateGaps && w.SoftGapPenalty > 0)
        {
            int gaps = 0;
            foreach (var dayGrp in slots.GroupBy(s => new { s.ClassroomId, s.DayOfWeek }))
            {
                var periods = dayGrp.Select(s => s.PeriodIndex).ToList();
                int lo = periods.Min(), hi = periods.Max();
                var set = new HashSet<int>(periods);
                for (int p = lo; p <= hi; p++)
                {
                    if (_problem.IdlePolicy.BreakPeriods.Contains(p)) continue; // استثنای استراحت رسمی
                    if (!set.Contains(p)) gaps++;
                }
            }
            metrics.Add(new SoftMetric { NameFa = "زنگ خالی دانش‌آموزان بین درس‌ها", Violation = gaps, Weight = w.SoftGapPenalty });
        }

        // S11: انحراف از توزیع متعادل روزانه
        if (_problem.IdlePolicy.BalancedDailyHours && w.DailyBalancePenalty > 0)
        {
            double devTotal = 0;
            foreach (var classroom in _problem.Classrooms)
            {
                int total = classroom.RequiredHours.Values.Sum();
                int days = _problem.SchoolDays.Count;
                if (days == 0) continue;
                int ceilAvg = (int)Math.Ceiling((double)total / days);
                int floorAvg = total / days;
                foreach (var day in _problem.SchoolDays)
                {
                    int dayCount = slots.Count(s => s.ClassroomId == classroom.Id && s.DayOfWeek == day);
                    devTotal += Math.Max(0, Math.Max(dayCount - ceilAvg, floorAvg - dayCount));
                }
            }
            metrics.Add(new SoftMetric { NameFa = "انحراف از توزیع متعادل روزانه", Violation = devTotal, Weight = w.DailyBalancePenalty });
        }

        // S12: روزهای با دقیقاً یک زنگ
        if (_problem.IdlePolicy.NoSinglePeriodDays && w.SinglePeriodDayPenalty > 0)
        {
            int singleDays = slots.GroupBy(s => new { s.ClassroomId, s.DayOfWeek }).Count(g => g.Count() == 1);
            metrics.Add(new SoftMetric { NameFa = "روزهای با یک زنگ", Violation = singleDays, Weight = w.SinglePeriodDayPenalty });
        }

        return metrics;
    }
    // ===================== کمک‌ها =====================
    private static LinearExpr Sum(IReadOnlyList<LinearExpr> terms)
    {
        if (terms.Count == 0)
            throw new InvalidOperationException("جمع عبارات خالی در مدل CP-SAT مجاز نیست.");
        LinearExpr acc = terms[0];
        for (int i = 1; i < terms.Count; i++) acc = acc + terms[i];
        return acc;
    }

    private static TimetableSolution Fail(SolveStatus status, string message, Stopwatch sw,
        SolveFailureStage stage = SolveFailureStage.None, IReadOnlyList<string>? precheckIssues = null) => new()
    {
        Status = status,
        SolveDuration = sw.Elapsed,
        SolverNotes = precheckIssues is { Count: > 0 } ? [.. precheckIssues, message] : [message],
        FailureStage = stage,
        PrecheckIssuesFa = precheckIssues ?? [],
    };

    // ===================== تولید برنامه‌های پیشنهادی متفاوت (بند ۶) =====================
    /// <summary>
    /// سه برنامهٔ پیشنهادی با پروفایل‌های وزن متفاوت تولید می‌کند:
    /// A کیفیت آموزشی، B رضایت معلمان، C بهره‌وری منابع.
    /// اگر محدودیت‌ها اجازهٔ تنوع نداده باشند، یکسان بودن صریحاً گزارش می‌شود.
    /// </summary>
    public static IReadOnlyList<(string ProfileFa, TimetableSolution Solution)> GenerateAlternativePlans(
        TimetableProblem problem, CancellationToken cancellationToken = default)
    {
        var profiles = new (string Name, SoftConstraintWeights Weights)[]
        {
            ("A — کیفیت آموزشی", PlanProfiles.EducationQuality),
            ("B — رضایت و بهره‌وری معلمان", PlanProfiles.TeacherSatisfaction),
            ("C — استفادهٔ بهینه از منابع", PlanProfiles.ResourceEfficiency),
        };
        var results = new List<(string, TimetableSolution)>();
        foreach (var (name, weights) in profiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var merged = PlanProfiles.ApplyPolicyPenalties(weights, problem.Weights);
            var solution = new CpsatTimetableSolver(problem with { Weights = merged }).Solve(cancellationToken);
            results.Add((name, solution));
        }

        // اعلام صریح یکسان بودن برنامه‌ها (تعدد برنامهٔ معتبر)
        var valid = results.Where(r => r.Item2.HasSolution).ToList();
        if (valid.Count > 1)
        {
            var firstKeys = valid[0].Item2.Slots.Select(SlotKey).ToHashSet();
            foreach (var r in valid.Skip(1))
            {
                var keys = r.Item2.Slots.Select(SlotKey).ToHashSet();
                if (keys.SetEquals(firstKeys))
                    r.Item2.SolverNotes = [.. r.Item2.SolverNotes,
                        "این برنامه با برنامهٔ پیشنهادی دیگر کاملاً یکسان است؛ محدودیت‌های فعلی اجازهٔ تنوع نداده‌اند."];
            }
        }
        return results;
    }

    /// <summary>
    /// سه سناریوی بازبرنامه‌ریزی اضطراری (Phase 2 — بخش ۵) با مسئلهٔ مشترک:
    /// A کمترین تغییر برنامه، B بیشترین کیفیت آموزشی، C کمترین هزینه عملیاتی.
    /// مقایسهٔ سناریوها فقط با KPI مشترک (<see cref="PlanKpis"/>) انجام می‌شود،
    /// نه با مقایسهٔ مستقیم امتیاز توابع هدف متفاوت.
    /// </summary>
    public static IReadOnlyList<(string ScenarioFa, TimetableSolution Solution, SoftConstraintWeights Weights)> GenerateEmergencyScenarios(
        TimetableProblem problem, CancellationToken cancellationToken = default)
    {
        var scenarios = new (string Name, SoftConstraintWeights Weights)[]
        {
            ("A — کمترین تغییر برنامه", PlanProfiles.EmergencyMinimumDisruption),
            ("B — بیشترین کیفیت آموزشی", PlanProfiles.EmergencyMaximumQuality),
            ("C — کمترین هزینه عملیاتی", PlanProfiles.EmergencyMinimumCost),
        };
        var results = new List<(string, TimetableSolution, SoftConstraintWeights)>();
        foreach (var (name, weights) in scenarios)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var merged = PlanProfiles.ApplyPolicyPenalties(weights, problem.Weights);
            // وزن‌های نهایی همراه جواب برمی‌گردند تا ممیزی مستقل (ObjectiveAuditor) دقیقاً
            // با همان وزن‌های حل‌شده بازمحاسبه کند. واگرایی وزنِ ممیزی با وزنِ حل (مثلاً
            // پروفایل اضطراری در برابر وزن‌های پایه مسئله) «ممیزی تابع هدف» را بی‌اعتبار
            // می‌کرد — با DIAG جمله‌به‌جملهٔ ممیزی کشف و رفع شد.
            results.Add((name, new CpsatTimetableSolver(problem with { Weights = merged }).Solve(cancellationToken), merged));
        }
        return results;
    }

    /// <summary>تعداد برنامه‌های واقعاً متفاوت (معیار «حداقل سه برنامهٔ متفاوت»).</summary>
    public static int CountDistinctPlans(IReadOnlyList<TimetableSolution> solutions)
    {
        var distinct = new HashSet<string>();
        foreach (var sol in solutions.Where(s => s.HasSolution))
            distinct.Add(string.Join("|", sol.Slots.Select(SlotKey)));
        return distinct.Count;
    }

    private static string SlotKey(SlotAssignment s) =>
        $"{s.ClassroomId:N}|{s.SubjectId:N}|{s.TeacherId:N}|{s.DayOfWeek}|{s.PeriodIndex}";
}