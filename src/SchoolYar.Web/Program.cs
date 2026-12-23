using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Common;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;
using SchoolYar.Infrastructure.Seeding;
using SchoolYar.Web.Infrastructure;
using SchoolYar.Web.Security;

var builder = WebApplication.CreateBuilder(args);

// سرویس مرکزی زمان/تاریخ — منطقهٔ زمانی مدرسه از تنظیمات قابل تغییر است (Phase 3.2 §2)
SchoolYar.Domain.Services.PersianDateHelper.DefaultTimeZoneId =
    builder.Configuration["School:TimeZoneId"] ?? "Asia/Tehran";

var configuration = builder.Configuration;

builder.Services.AddSchoolYarInfrastructure(configuration);

builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        // سیاست رمز عبور (بند 04.03)
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequireUppercase = false;
        options.Password.RequireDigit = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
        options.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<SchoolYarDbContext>()
    .AddErrorDescriber<PersianIdentityErrorDescriber>();

var isDev = builder.Environment.IsDevelopment();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    // در Production الزامی است (بند 04.12)؛ در Development برای تست HTTP محلی
    options.Cookie.SecurePolicy = isDev ? CookieSecurePolicy.None : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>,
    SchoolYar.Web.Identity.ApplicationUserClaimsPrincipalFactory>();

builder.Services.AddControllersWithViews(options =>
    {
        options.Filters.Add<GlobalExceptionFilter>();
    })
    .AddApplicationPart(typeof(Program).Assembly);

// مجوزها: Policy پویا بر اساس «permission» از RolePermissions
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionHandler>();

builder.Services.AddHealthChecks();
builder.Services.AddResponseCompression();

builder.Services.AddMemoryCache();

// Phase 2.1 (بند ۸): داشبورد آزمایش موتور — بنچمارک مصنوعی مستقل از دادهٔ عملیاتی
builder.Services.AddSingleton<SchoolYar.Web.Services.BenchmarkRunStore>();
builder.Services.AddSingleton<SchoolYar.Web.Services.BenchmarkRunner>();
builder.Services.AddScoped<SchoolYar.Web.Services.AdmissionCapacityService>();
builder.Services.AddScoped<SchoolYar.Web.Services.IEducationAccessService, SchoolYar.Web.Services.EducationAccessService>();
builder.Services.AddScoped<SchoolYar.Web.Services.FinalEnrollmentService>();
// OR-05 فاز B: میز کار یکپارچگی ثبت‌نام و تخصیص کلاس
builder.Services.AddScoped<SchoolYar.Web.Services.IEnrollmentIntegrityService, SchoolYar.Web.Services.EnrollmentIntegrityService>();
builder.Services.AddScoped<SchoolYar.Web.Services.IAdmissionAssessmentService, SchoolYar.Web.Services.AdmissionAssessmentService>();
// OR-06 TASK 03/04: منبع یگانهٔ ساعت‌بندی مدرسه (زنگ‌ها) برای داشبورد، پرتال‌ها و میز کار معلم
builder.Services.AddScoped<SchoolYar.Web.Services.IBellScheduleService, SchoolYar.Web.Services.BellScheduleService>();
// OR-06 TASK 07: نهایی‌سازی کارنامهٔ رسمی + نسخه‌بندی اسنپ‌شات
builder.Services.AddScoped<SchoolYar.Web.Services.IReportCardSnapshotService, SchoolYar.Web.Services.ReportCardSnapshotService>();

var app = builder.Build();

// ساخت/به‌روزرسانی دیتابیس و Seed در Development (بند 03.04) — در Production فقط Migration
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SchoolYarDbContext>();
    var env = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
    if (db.Database.IsRelational() && (env.IsDevelopment() || configuration.GetValue<bool>("ApplyMigrationsOnStartup")))
    {
        var pending = db.Database.GetPendingMigrations().Any();
        if (pending)
            db.Database.Migrate();
        var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
        await seeder.SeedAsync();

        // بازیابی jobهای بلوکه‌ماندهٔ برنامه‌ریزی هوشمند (ردیف‌های Queued/Solving از اجرای قبلی سرور)
        var planningService = scope.ServiceProvider
            .GetRequiredService<SchoolYar.Infrastructure.Services.TimetablePlanningService>();
        await planningService.RecoverStaleJobsAsync();

        // Phase 2: بازیابی اجرای‌های اضطراری بلوکه‌مانده + بازگشت خودکار برنامه‌های منقضی
        var emergencyService = scope.ServiceProvider
            .GetRequiredService<SchoolYar.Infrastructure.Services.EmergencyReschedulingService>();
        await emergencyService.RecoverStaleRunsAsync();
        await emergencyService.ProcessExpiredRunsAsync();
    }
}

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.WriteAsync(@"<div dir='rtl' style='font-family:tahoma;padding:24px;max-width:640px;margin:40px auto;border:1px solid #eee;border-radius:8px'>
<h3 style='color:#c0392b'>متأسفانه خطایی رخ داد</h3>
<p>تیم فنی در حال بررسی است. لطفاً این مشکل را به پشتیبانی اطلاع دهید.</p>
</div>");
    });
});
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

if (!app.Environment.IsDevelopment())
    app.UseHttpsRedirection(); // HTTPS در محیط عملیاتی الزامی است (بند 04.12)
app.UseResponseCompression();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.MapHealthChecks("/healthz", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString() }),
        }));
    },
});

app.Run();

/// <summary>برای دسترسی پروژه‌های تست به Program (WebApplicationFactory).</summary>
public partial class Program { }
