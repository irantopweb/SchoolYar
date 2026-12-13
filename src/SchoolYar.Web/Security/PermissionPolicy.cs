using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Web.Security;

/// <summary>
/// Policy پویا: [HasPermission("student.view")] به‌صورت سروری بررسی می‌شود (بند 04.05).
/// </summary>
public class PermissionPolicyProvider : IAuthorizationPolicyProvider
{
    private const string Prefix = "Permission:";
    private readonly DefaultAuthorizationPolicyProvider _fallback;

    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
        => _fallback = new DefaultAuthorizationPolicyProvider(options);

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            var policy = new AuthorizationPolicyBuilder();
            policy.AddRequirements(new PermissionRequirement(policyName[Prefix.Length..]));
            return Task.FromResult<AuthorizationPolicy?>(policy.Build());
        }
        return _fallback.GetPolicyAsync(policyName);
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();
    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();
}

public class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

public class PermissionHandler(IPermissionEvaluator evaluator) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (!context.User.Identity?.IsAuthenticated == true)
            return;

        var userIdValue = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdValue, out var userId))
            return;

        var role = context.User.FindFirst("active_role")?.Value;
        if (await evaluator.HasPermissionAsync(userId, requirement.Permission, role))
            context.Succeed(requirement);
    }
}

/// <summary>Attribute برای declarative کردن مجوز روی Controller/Action.</summary>
public class HasPermissionAttribute(string permission) : AuthorizeAttribute("Permission:" + permission)
{
}