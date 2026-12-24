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

        // Phase 2: بازبرنامه‌ریزی اضطراری — صف، سرویس و worker اضطراری
        services.AddSingleton<EmergencyRescheduleQueue>();
        services.AddScoped<EmergencyReschedulingService>();
        services.AddHostedService<EmergencyRescheduleWorker>();
        services.AddHostedService<ExpiredEmergencyRunWatcher>();

        // Phase 2: شبیه‌ساز What-If (محیط مستقل — بدون اثر بر داده‌های عملیاتی)
        services.AddScoped<WhatIfSimulator>();

        // ---------- Phase 3: بلوغ محصول ----------
        // ذخیره‌سازی فایل (خارج از wwwroot) + پردازش تصویر + رمزنگاری اسرار
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IImageService, ImageSharpImageService>();
        services.AddDataProtection();
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();

        // اعلان یکپارچه: کانال داخلی + زیرساخت کانال‌های آینده (پیامک/ایمیل)
        // (Scoped — چون کانال داخلی به IMessageService scoped وابسته است)
        services.AddScoped<INotificationChannel, InAppNotificationChannel>();
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();

        // همگام‌سازی خودکار تقویم با ماژول‌های اصلی (تکالیف/جلسات مجازی/آزمون‌ها)
        services.AddScoped<ICalendarSyncService, CalendarSyncService>();
        // OR-07.2.1 TASK 01: سرویس مرکزی انتقال وضعیت جلسهٔ والد–معلم (ماشین حالت + زمان‌بندی + Audit + تقویم)
        services.AddScoped<IParentMeetingWorkflowService, ParentMeetingWorkflowService>();
        // Phase 4 §4: سرویس مرکزی محاسبات آموزشی (نمرات/معدل/رتبه با قواعد یکسان)
        services.AddScoped<IAcademicEvaluationService, AcademicEvaluationService>();

        // تولید سند رسمی فارسی (QuestPDF + Vazirmatn)
        services.AddSingleton<IPdfReportService, PdfReportService>();

        // کلاس مجازی: Providerهای BBB و Mock + کارخانه انتخاب
        services.AddHttpClient("bbb");
        services.AddSingleton<BigBlueButtonProvider>();
        services.AddSingleton<MockVirtualClassProvider>();
        services.AddSingleton<IVirtualClassProviderFactory, VirtualClassProviderFactory>();

        return services;
    }
}