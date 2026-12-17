using System.Diagnostics;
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

    public CpsatTimetableSolver(TimetableProblem problem) => _problem = problem;
    /// <summary>حل مسئله و بازگرداندن جواب + متریک‌های کیفیت.</summary>
    public TimetableSolution Solve(CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        BuildIndices();

        if (_problem.PeriodsPerDay < 1 || _problem.PeriodsPerDay > TimetableConstants.MaxPeriodsPerDay)
            return Fail(SolveStatus.ModelInvalid, "تعداد زنگ در روز باید بین ۱ و ۸ باشد.", sw);
        if (_problem.SchoolDays.Count == 0)
            return Fail(SolveStatus.ModelInvalid, "حداقل یک روز تحصیلی لازم است.", sw);
        if (_problem.Classrooms.Count == 0 || _problem.Subjects.Count == 0)
            return Fail(SolveStatus.ModelInvalid, "هیچ کلاس یا درسی تعریف نشده است.", sw);

        // پیش‌بررسی: جفت (کلاس،درس) بدون معلم واجد صلاحیت → ناممکن با گزارش صریح
        foreach (var (c, s, hours) in _demandPairs)
            if (_qualifiedTeachers[(c, s)].Count == 0)
                return Fail(SolveStatus.Infeasible,
                    $"برای درس «{_problem.Subjects[s].Name}» در کلاس «{_problem.Classrooms[c].Name}» ({hours} زنگ در هفته) هیچ معلم واجد صلاحیتی وجود ندارد.", sw);

        var model = new CpModel();
        BuildVariables(model);
        var (hardOk, hardNotes) = AddHardConstraints(model);
        if (!hardOk)
            return Fail(SolveStatus.ModelInvalid, string.Join("؛ ", hardNotes), sw);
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

        var timing = new TimingCallback(sw);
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
        };
    }

    /// <summary>
    /// callback جستجو: زمان اولین جواب و تعداد جواب‌های مشاهده‌شده را ثبت می‌کند
    /// (برای گزارش پیشرفت واقعی در jobهای پس‌زمینه — بند ۱۱ مأموریت).
    /// </summary>
    private sealed class TimingCallback(Stopwatch watch) : SolutionCallback
    {
        public TimeSpan? FirstSolutionAt { get; private set; }
        public int SolutionCount { get; private set; }
        public override void OnSolutionCallback()
        {
            SolutionCount++;
            FirstSolutionAt ??= watch.Elapsed;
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
    }

    // ===================== متغیرهای تصمیم =====================
    private void BuildVariables(CpModel model)
    {
        foreach (var (c, s, _) in _demandPairs)
        {
            var key = (c, s);
            if (_x.ContainsKey(key)) continue;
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

        // H1: ساعات دقیق هفتگی هر درس در هر کلاس
        foreach (var (c, s, hours) in _demandPairs)
            model.AddLinearConstraint(Sum(_x[(c, s)]), hours, hours);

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

        // H4: هر (کلاس،درس) دقیقاً یک معلمِ واجد صلاحیت
        foreach (var (c, s, _) in _demandPairs)
        {
            var quals = _qualifiedTeachers[(c, s)];
            if (quals.Count == 1)
                model.AddLinearConstraint(_z[(c, s, quals[0])], 1, 1);
            else
                model.AddLinearConstraint(Sum(quals.Select(t => (LinearExpr)_z[(c, s, t)]).ToList()), 1, 1);
        }

        // H5: y = x ∧ z (فقط جفت‌های چندمعلم؛ تک‌معلم‌ها alias هستند)
        foreach (var (c, s, _) in _demandPairs)
        {
            if (_qualifiedTeachers[(c, s)].Count == 1) continue;
            foreach (int t in _qualifiedTeachers[(c, s)])
            {
                var yArr = _y[(c, s, t)];
                var xArr = _x[(c, s)];
                for (int slot = 0; slot < _slots.Count; slot++)
                    model.AddMultiplicationEquality(yArr[slot],
                        [xArr[slot], _z[(c, s, t)]]);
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
            var loadTerms = new List<LinearExpr>();
            foreach (var (c, s, hours) in _demandPairs)
                if (_qualifiedTeachers[(c, s)].Contains(t))
                    loadTerms.Add(hours * _z[(c, s, t)]);
            if (loadTerms.Count > 0)
                model.AddLinearConstraint(Sum(loadTerms), 0, teacher.MaxWeeklyPeriods);
        }

        return (notes.Count == 0, notes);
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
                        model.AddLinearConstraint(b + a - idle, -1, 1); // idle ≥ B + A − 1
                        terms.Add(wi * idle);
                    }
            }
        }

        // S2: تجمع چند زنگ یک درس در یک روز (جریمهٔ پلکانی: over ≥ Σ−1)
        if (w.SameDaySubjectCluster > 0)
        {
            int wc = TimetableConstants.ScaleWeight(w.SameDaySubjectCluster);
            foreach (var ((c, dayIdx), lst) in _byClassDay)
                foreach (var grp in lst.GroupBy(g => g.S))
                {
                    // over صحیح است نه بولین: Σ−over ≤ 1 یعنی over ≥ Σ−1 (مازاد بیش از ۱ در روز)
                    var over = model.NewIntVar(0, pCount, $"clus_c{c}_s{grp.Key}_d{dayIdx}");
                    var sum = Sum(grp.Select(g => (LinearExpr)g.Var).ToList());
                    model.AddLinearConstraint(sum - over, -(pCount + 1), 1);
                    terms.Add(wc * over);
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
                var overH = model.NewIntVar(0, heavyVars.Count, $"heavy_c{c}_d{dayIdx}");
                model.AddLinearConstraint(Sum(heavyVars) - overH, -(heavyVars.Count * pCount + 1), 1);
                terms.Add(wh * overH);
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
            var xs = _x[(c, s)];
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

    private static TimetableSolution Fail(SolveStatus status, string message, Stopwatch sw) => new()
    {
        Status = status,
        SolveDuration = sw.Elapsed,
        SolverNotes = [message],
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
            var solution = new CpsatTimetableSolver(problem with { Weights = weights }).Solve(cancellationToken);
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