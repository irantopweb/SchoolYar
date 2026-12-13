using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;

namespace SchoolYar.Web.Identity;

/// <summary>
/// افزودن کلیم‌های تجاری به توکن ورود: مدرسه فعال، نقش فعال، نام و تم (بندهای 04.07 و 05.06).
/// </summary>
public class ApplicationUserClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IOptions<IdentityOptions> options,
    SchoolYarDbContext db) : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<Guid>>(userManager, roleManager, options)
{
    public override async Task<ClaimsPrincipal> CreateAsync(ApplicationUser user)
    {
        var principal = await base.CreateAsync(user);

        var identity = new ClaimsIdentity("SchoolYar");
        identity.AddClaim(new Claim("full_name", user.FullName));
        identity.AddClaim(new Claim("theme", user.ThemePreference ?? "light"));
        identity.AddClaim(new Claim("is_active_account", user.IsActiveAccount ? "1" : "0"));

        if (!string.IsNullOrEmpty(user.ActiveRole))
            identity.AddClaim(new Claim("active_role", user.ActiveRole));

        // مدرسه فعال کاربر (از بین تخصیص‌های فعال)
        // IgnoreQueryFilters: در لحظه ورود هنوز school_id در کلیم‌ها نیست
        var assignment = await db.UserSchoolRoles.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.UserId == user.Id && r.IsActive)
            .OrderByDescending(r => r.Role == user.ActiveRole)
            .FirstOrDefaultAsync();
        if (assignment is not null)
        {
            identity.AddClaim(new Claim("school_id", assignment.SchoolId.ToString()));
            var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == assignment.SchoolId)
                .Select(s => s.Name)
                .FirstOrDefaultAsync();
            if (school is not null)
                identity.AddClaim(new Claim("school_name", school));
        }

        ((ClaimsIdentity)principal.Identity!).AddClaims(identity.Claims);
        return principal;
    }
}