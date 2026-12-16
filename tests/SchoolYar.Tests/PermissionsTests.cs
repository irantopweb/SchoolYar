using System.Linq;
using SchoolYar.Domain.Security;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>تست ساختار نگاشت نقش→مجوز (فاز ۳: مجوزهای برنامه هفتگی).</summary>
public class PermissionsTests
{
    [Theory]
    [InlineData(AppRoles.SchoolAdmin)]
    [InlineData(AppRoles.Principal)]
    [InlineData(AppRoles.DeputyEducation)]
    public void ManagementRoles_HaveScheduleManageAndView(string role)
    {
        var perms = Permissions.DefaultRolePermissions[role];
        Assert.Contains(Permissions.ScheduleManage, perms);
        Assert.Contains(Permissions.ScheduleView, perms);
    }

    [Fact]
    public void Teacher_HasScheduleViewButNotManage()
    {
        var perms = Permissions.DefaultRolePermissions[AppRoles.Teacher];
        Assert.Contains(Permissions.ScheduleView, perms);
        Assert.DoesNotContain(Permissions.ScheduleManage, perms);
    }

    [Theory]
    [InlineData(AppRoles.Parent)]
    [InlineData(AppRoles.Student)]
    public void PortalRoles_HaveNoDirectPermissions(string role) =>
        Assert.Empty(Permissions.DefaultRolePermissions[role]);

    [Fact]
    public void BusinessRoles_AreAllMapped()
    {
        foreach (var role in AppRoles.All.Where(r => r != AppRoles.PlatformAdmin))
            Assert.True(Permissions.DefaultRolePermissions.ContainsKey(role), $"نقش «{role}» نگاشت مجوز ندارد.");
    }
}