using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.TimetableEngine;

/// <summary>یک نقض محدودیت سخت در برنامهٔ تولیدشده.</summary>
public sealed class Violation
{
    /// <summary>کد نقض (مثلاً H1-EXACT-HOURS، H6-TEACHER-CONFLICT).</summary>
    public required string Code { get; init; }
    public required string MessageFa { get; init; }
    public required string Details { get; init; }
}

/// <summary>
/// اعتبارسنج مستقل از الگوریتم تولید برنامه (بند ۱۴ مأموریت):
/// صحت جواب را با بازرسی مستقیم زنگ‌ها بررسی می‌کند، نه با خروجی solver.
/// هیچ منطقی از CpsatTimetableSolver استفاده نمی‌شود.
/// </summary>
public static class IndependentValidator
{
    public static IReadOnlyList<Violation> Validate(
        TimetableProblem problem, TimetableSolution solution, bool allowUncovered = false)
    {
        var violations = new List<Violation>();
        var slots = solution.Slots;

        if (slots.Count == 0 &&
            solution.Status is not (SolveStatus.Infeasible or SolveStatus.Cancelled or SolveStatus.Unknown or SolveStatus.ModelInvalid))
        {
            violations.Add(new Violation
            {
                Code = "NO-SOLUTION",
                MessageFa = "وضعیت حل موفق اما هیچ زنگی در جواب وجود ندارد.",
                Details = $"Status={solution.Status}",
            });
            return violations;
        }

        var schoolDays = new HashSet<int>(problem.SchoolDays);
        var subjectsById = problem.Subjects.ToDictionary(s => s.Id);
        var classroomsById = problem.Classrooms.ToDictionary(c => c.Id);
        var teachersById = problem.Teachers.ToDictionary(t => t.Id);

        // H9: روزهای کاری و بازهٔ زنگ
        foreach (var slot in slots)
        {
            if (!schoolDays.Contains(slot.DayOfWeek))
                violations.Add(new Violation
                {
                    Code = "H9-WORKING-DAY",
                    MessageFa = $"زنگ {slot.SubjectName} در کلاس {slot.ClassroomName} در روز غیرکاری قرار دارد.",
                    Details = $"DayOfWeek={slot.DayOfWeek}",
                });
            if (slot.PeriodIndex < 1 || slot.PeriodIndex > problem.PeriodsPerDay)
                violations.Add(new Violation
                {
                    Code = "H9-PERIOD-RANGE",
                    MessageFa = $"شمارهٔ زنگ {slot.PeriodIndex} برای {slot.SubjectName} خارج از بازهٔ ۱..{problem.PeriodsPerDay} است.",
                    Details = $"Classroom={slot.ClassroomName}, Day={slot.DayOfWeek}",
                });
            if (!subjectsById.ContainsKey(slot.SubjectId) || !classroomsById.ContainsKey(slot.ClassroomId))
                violations.Add(new Violation
                {
                    Code = "UNKNOWN-REFERENCE",
                    MessageFa = "زنگ به کلاس یا درس نامعتبر اشاره دارد.",
                    Details = $"Classroom={slot.ClassroomName}, Subject={slot.SubjectName}",
                });
        }

        // H1: ساعات دقیق هفتگی هر درس در هر کلاس
        // (حالت اضطراری allowUncovered: فقط قرارگیریِ بیش از ساعات هفتگی تعارض است؛
        //  کسری پوشش، زنگ‌های بدون پوشش صریح گزارش‌شده است، نه نقض پنهان)
        foreach (var classroom in problem.Classrooms)
            foreach (var subject in problem.Subjects)
            {
                int required = classroom.RequiredHours.TryGetValue(subject.Id, out var h) ? h : 0;
                int placed = slots.Count(s => s.ClassroomId == classroom.Id && s.SubjectId == subject.Id);
                if (allowUncovered)
                {
                    if (placed > required)
                        violations.Add(new Violation
                        {
                            Code = "H1-OVER-HOURS",
                            MessageFa = $"ساعت هفتگی «{subject.Name}» در کلاس «{classroom.Name}» بیش از حد مجاز است: الزامی {required}، قرارگرفته {placed}.",
                            Details = $"Classroom={classroom.Name}, Subject={subject.Name}",
                        });
                    continue;
                }
                if (placed != required)
                    violations.Add(new Violation
                    {
                        Code = "H1-EXACT-HOURS",
                        MessageFa = $"ساعت هفتگی «{subject.Name}» در کلاس «{classroom.Name}» رعایت نشده: الزامی {required}، قرارگرفته {placed}.",
                        Details = $"Classroom={classroom.Name}, Subject={subject.Name}",
                    });
            }

        // H2: هر کلاس در هر اسلات حداکثر یک درس
        foreach (var grp in slots.GroupBy(s => new { s.ClassroomId, s.DayOfWeek, s.PeriodIndex })
                     .Where(g => g.Count() > 1))
        {
            var names = string.Join("، ", grp.Select(s => s.SubjectName));
            violations.Add(new Violation
            {
                Code = "H2-CLASS-SLOT",
                MessageFa = $"یک کلاس در یک زمان دو درس دارد: {names}.",
                Details = $"Day={grp.Key.DayOfWeek}, Period={grp.Key.PeriodIndex}",
            });
        }
        // H6: معلم در یک زمان در دو کلاس حضور نداشته باشد
        foreach (var grp in slots.GroupBy(s => new { s.TeacherId, s.DayOfWeek, s.PeriodIndex })
                     .Where(g => g.Key.TeacherId != Guid.Empty && g.Count() > 1))
        {
            var names = string.Join("، ", grp.Select(s => $"{s.ClassroomName}/{s.SubjectName}"));
            violations.Add(new Violation
            {
                Code = "H6-TEACHER-CONFLICT",
                MessageFa = $"معلم در یک زمان در دو کلاس حضور دارد: {names}.",
                Details = $"Teacher={grp.Key.TeacherId:N}, Day={grp.Key.DayOfWeek}, Period={grp.Key.PeriodIndex}",
            });
        }

        // H4+H7: صلاحیت و در دسترس‌بودن معلم
        foreach (var slot in slots)
        {
            if (slot.TeacherId == Guid.Empty)
            {
                violations.Add(new Violation
                {
                    Code = "H4-NO-TEACHER",
                    MessageFa = $"زنگ {slot.SubjectName} در کلاس {slot.ClassroomName} معلم ندارد.",
                    Details = $"Day={slot.DayOfWeek}, Period={slot.PeriodIndex}",
                });
                continue;
            }
            if (!teachersById.TryGetValue(slot.TeacherId, out var teacher)) continue;
            if (!teacher.QualifiedSubjectIds.Contains(slot.SubjectId))
                violations.Add(new Violation
                {
                    Code = "H4-QUALIFICATION",
                    MessageFa = $"معلم «{teacher.Name}» صلاحیت تدریس «{slot.SubjectName}» در کلاس «{slot.ClassroomName}» را ندارد.",
                    Details = $"Teacher={teacher.Name}, Subject={slot.SubjectName}",
                });
            if (teacher.UnavailableSlots.Contains((slot.DayOfWeek, slot.PeriodIndex)))
                violations.Add(new Violation
                {
                    Code = "H7-AVAILABILITY",
                    MessageFa = $"معلم «{teacher.Name}» در زمان غیرمجاز تدریس دارد: {slot.SubjectName}/{slot.ClassroomName}.",
                    Details = $"Day={slot.DayOfWeek}, Period={slot.PeriodIndex}",
                });
        }

        // H8: سقف ساعات مجاز تدریس
        foreach (var teacher in problem.Teachers)
        {
            int load = slots.Count(s => s.TeacherId == teacher.Id);
            if (load > teacher.MaxWeeklyPeriods)
                violations.Add(new Violation
                {
                    Code = "H8-MAX-HOURS",
                    MessageFa = $"معلم «{teacher.Name}» بیش از سقف مجاز تدریس دارد: {load} از {teacher.MaxWeeklyPeriods} زنگ.",
                    Details = $"Teacher={teacher.Name}",
                });
        }

        // H3: زنگ‌های قفل‌شده دست‌نخورده باقی مانده باشند
        foreach (var lockSlot in problem.LockedSlots)
        {
            var match = slots.FirstOrDefault(s =>
                s.ClassroomId == lockSlot.ClassroomId && s.SubjectId == lockSlot.SubjectId &&
                s.DayOfWeek == lockSlot.DayOfWeek && s.PeriodIndex == lockSlot.PeriodIndex);
            if (match is null)
            {
                violations.Add(new Violation
                {
                    Code = "H3-LOCKED-SLOT",
                    MessageFa = "زنگ قفل‌شده در برنامهٔ تولیدشده حفظ نشده است.",
                    Details = $"Day={lockSlot.DayOfWeek}, Period={lockSlot.PeriodIndex}",
                });
                continue;
            }
            if (lockSlot.TeacherId is Guid lt && match.TeacherId != lt)
                violations.Add(new Violation
                {
                    Code = "H3-LOCKED-TEACHER",
                    MessageFa = "معلمِ زنگ قفل‌شده تغییر کرده است.",
                    Details = $"Day={lockSlot.DayOfWeek}, Period={lockSlot.PeriodIndex}",
                });
        }

        // ---------- Phase 2 — سیاست زنگ خالی و زنگ تفریح (بخش ۱۰) ----------
        var policy = problem.IdlePolicy;

        // H11: در زنگ‌های تفریح رسمی درس گذاشته نشود
        if (policy.BreakPeriods.Count > 0)
            foreach (var slot in slots)
                if (policy.BreakPeriods.Contains(slot.PeriodIndex))
                    violations.Add(new Violation
                    {
                        Code = "H11-BREAK-PERIOD",
                        MessageFa = $"درس {slot.SubjectName} در کلاس {slot.ClassroomName} در زنگ تفریح رسمی قرار گرفته است.",
                        Details = $"Day={slot.DayOfWeek}, Period={slot.PeriodIndex}",
                    });

        // H12: حداقل/حداکثر تعداد زنگ روزانه هر کلاس
        foreach (var classroom in problem.Classrooms)
            foreach (var day in problem.SchoolDays)
            {
                int dayCount = slots.Count(s => s.ClassroomId == classroom.Id && s.DayOfWeek == day);
                if (policy.MinPeriodsPerDay is int minD && dayCount < minD)
                    violations.Add(new Violation
                    {
                        Code = "H12-MIN-PERIODS",
                        MessageFa = $"کلاس «{classroom.Name}» در روز {day} کمتر از حداقل زنگ مقرر دارد: {dayCount} از {minD}.",
                        Details = $"Classroom={classroom.Name}, Day={day}",
                    });
                if (policy.MaxPeriodsPerDay is int maxD && dayCount > maxD)
                    violations.Add(new Violation
                    {
                        Code = "H12-MAX-PERIODS",
                        MessageFa = $"کلاس «{classroom.Name}» در روز {day} بیش از حداکثر زنگ مقرر دارد: {dayCount} از {maxD}.",
                        Details = $"Classroom={classroom.Name}, Day={day}",
                    });
            }

        // H10: زنگ خالی بین درس‌های دانش‌آموزان (وقتی سیاست سخت است) + الزام آغاز از زنگ اول
        if (policy.NoIntermediateGaps)
            foreach (var dayGrp in slots.GroupBy(s => new { s.ClassroomId, s.DayOfWeek }))
            {
                var periods = dayGrp.Select(s => s.PeriodIndex).ToList();
                int lo = periods.Min(), hi = periods.Max();
                var set = new HashSet<int>(periods);
                for (int p = lo + 1; p < hi; p++)
                {
                    if (policy.BreakPeriods.Contains(p)) continue; // استثنای استراحت رسمی
                    if (!set.Contains(p))
                        violations.Add(new Violation
                        {
                            Code = "H10-STUDENT-GAP",
                            MessageFa = $"کلاس «{dayGrp.First().ClassroomName}» در روز {dayGrp.Key.DayOfWeek} زنگ خالی (زنگ {p}) بین درس‌ها دارد.",
                            Details = $"Classroom={dayGrp.Key.ClassroomId:N}, Day={dayGrp.Key.DayOfWeek}, Period={p}",
                        });
                }
            }
        if (policy.StartFromFirstPeriod)
        {
            var firstTeachable = Enumerable.Range(1, problem.PeriodsPerDay)
                .FirstOrDefault(p => !policy.BreakPeriods.Contains(p));
            if (firstTeachable > 0)
                foreach (var classroom in problem.Classrooms)
                    foreach (var day in problem.SchoolDays)
                        if (!slots.Any(s => s.ClassroomId == classroom.Id && s.DayOfWeek == day &&
                                         s.PeriodIndex == firstTeachable))
                            violations.Add(new Violation
                            {
                                Code = "H10-START-FIRST",
                                MessageFa = $"کلاس «{classroom.Name}» در روز {day} از زنگ اول ({firstTeachable}) آغاز نشده است.",
                                Details = $"Classroom={classroom.Name}, Day={day}",
                            });
        }

        // H-BLOCKED: زنگی در اسلات مسدود قرار نداشته باشد (صحت برنامهٔ اضطراری — بخش ۱۰)
        foreach (var slot in slots)
            foreach (var blocked in problem.BlockedSlots)
            {
                if (blocked.DayOfWeek != slot.DayOfWeek || blocked.PeriodIndex != slot.PeriodIndex) continue;
                if (blocked.ClassroomId is Guid bc && bc != slot.ClassroomId) continue;
                if (blocked.SubjectId is Guid bs && bs != slot.SubjectId) continue;
                violations.Add(new Violation
                {
                    Code = "H-BLOCKED",
                    MessageFa = $"زنگ {slot.SubjectName} در کلاس {slot.ClassroomName} در اسلات مسدود قرار دارد ({blocked.ReasonFa}).",
                    Details = $"Day={slot.DayOfWeek}, Period={slot.PeriodIndex}",
                });
            }

        // H-ROOMS: کسری فضاهای فیزیکی (لازمهٔ هفتگی — تخصیص فضا در v1 انجام نمی‌شود)
        if (problem.Rooms.Count > 0)
            foreach (var roomType in Enum.GetValues<RoomType>())
            {
                int demand = slots.Count(s =>
                    subjectsById.TryGetValue(s.SubjectId, out var sub) && sub.RequiredRoomType == roomType);
                int rooms = problem.Rooms.Count(r => r.Type == roomType);
                int weeklyCapacity = rooms * problem.SchoolDays.Count * problem.PeriodsPerDay;
                if (demand > weeklyCapacity)
                    violations.Add(new Violation
                    {
                        Code = "H-ROOMS-SHORTFALL",
                        MessageFa = $"ظرفیت فضای «{roomType}» کسری دارد: {demand} زنگ نیازمند در هفته، ظرفیت {weeklyCapacity}.",
                        Details = $"RoomType={roomType}, Rooms={rooms}",
                    });
            }

        return violations;
    }
}