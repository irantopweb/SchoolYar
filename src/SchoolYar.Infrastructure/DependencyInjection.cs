using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SchoolYar.Domain.Common;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;

using SchoolYar.Infrastructure.Seeding;

namespace SchoolYar.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSchoolYarInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<SchoolYarDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("SchoolYarDb")));

        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IMessageService, MessageService>();
        services.AddScoped<IErrorLogService, ErrorLogService>();
        services.AddScoped<IPermissionEvaluator, PermissionEvaluator>();
        services.AddScoped<DbSeeder>();

        // مأموریت هوشمند برنامه‌ریزی: صف + وضعیت زنده + worker پس‌زمینه + سرویس تولید
        services.AddSingleton<TimetableJobQueue>();
        services.AddSingleton<TimetableJobStore>();
        services.AddScoped<TimetablePlanningService>();
        services.AddHostedService<TimetablePlanningWorker>();

        return services;
    }
}