using SchoolYar.Domain.Entities;
using Xunit;

namespace SchoolYar.Tests;

public class TimetableRulesTests
{
    private static ScheduleSlot Slot(Guid id, Guid cls, Guid? teacher, int day, int period) => new()
    {
        Id = id,
        SchoolId = Guid.NewGuid(),
        ClassroomId = cls,
        SubjectId = Guid.NewGuid(),
        TeacherStaffId = teacher,
        DayOfWeek = day,
        PeriodIndex = period,
    };

    [Theory]
    [InlineData(1, true)]
    [InlineData(8, true)]
    [InlineData(0, false)]
    [InlineData(9, false)]
    public void PeriodRange(int period, bool expected) =>
        Assert.Equal(expected, TimetableRules.IsValidPeriod(period));

    [Theory]
    [InlineData(0, true)]
    [InlineData(6, true)]
    [InlineData(7, false)]
    [InlineData(-1, false)]
    public void DayRange(int day, bool expected) =>
        Assert.Equal(expected, TimetableRules.IsValidDay(day));

    [Fact]
    public void ClassConflict_SameClassSameSlot_Detected()
    {
        var cls = Guid.NewGuid();
        var existing = new[] { Slot(Guid.NewGuid(), cls, Guid.NewGuid(), 0, 1) };
        var candidate = Slot(Guid.NewGuid(), cls, Guid.NewGuid(), 0, 1);
        Assert.Single(TimetableRules.ClassConflicts(existing, candidate));
    }

    [Fact]
    public void ClassConflict_DifferentSlot_NoConflict()
    {
        var cls = Guid.NewGuid();
        var existing = new[] { Slot(Guid.NewGuid(), cls, Guid.NewGuid(), 0, 1) };
        var candidate = Slot(Guid.NewGuid(), cls, Guid.NewGuid(), 0, 2);
        Assert.Empty(TimetableRules.ClassConflicts(existing, candidate));
    }

    [Fact]
    public void TeacherConflict_AcrossClasses_Detected()
    {
        var cls1 = Guid.NewGuid();
        var cls2 = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        var existing = new[] { Slot(Guid.NewGuid(), cls1, teacher, 2, 3) };
        var candidate = Slot(Guid.NewGuid(), cls2, teacher, 2, 3);
        Assert.Single(TimetableRules.TeacherConflicts(existing, candidate));
    }

    [Fact]
    public void TeacherConflict_CandidateWithoutTeacher_NoConflict()
    {
        var existing = new[] { Slot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 0, 1) };
        var candidate = Slot(Guid.NewGuid(), Guid.NewGuid(), null, 0, 1);
        Assert.Empty(TimetableRules.TeacherConflicts(existing, candidate));
    }

    [Fact]
    public void ByDay_GroupsAndOrders()
    {
        var s1 = Slot(Guid.NewGuid(), Guid.NewGuid(), null, 0, 1);
        var s2 = Slot(Guid.NewGuid(), Guid.NewGuid(), null, 0, 2);
        var s3 = Slot(Guid.NewGuid(), Guid.NewGuid(), null, 3, 1);
        var grouped = TimetableRules.ByDay(new[] { s3, s2, s1 });
        Assert.Equal(2, grouped[0].Count);
        Assert.Single(grouped[3]);
        Assert.Equal(1, grouped[0][0].PeriodIndex);
    }

    [Theory]
    [InlineData(0, "شنبه")]
    [InlineData(4, "چهارشنبه")]
    [InlineData(6, "جمعه")]
    public void DayFa_Mapping(int day, string expected) =>
        Assert.Equal(expected, TimetableRules.DayFa(day));
}