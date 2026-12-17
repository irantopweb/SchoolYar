using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Common;

namespace SchoolYar.Infrastructure.Services;

/// <summary>
/// worker پس‌زمینهٔ بازبرنامه‌ریزی اضطراری (Phase 2): مصرف‌کنندهٔ تک‌نفرهٔ صف
/// اضطراری. هر job با CTS لینک‌شده اجرا می‌شود تا لغو کاربر به solver منتقل گردد.
/// </summary>
public class EmergencyRescheduleWorker(
    EmergencyRescheduleQueue queue,
    TimetableJobStore store,
    IServiceScopeFactory scopeFactory,
    ILogger<EmergencyRescheduleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("worker بازبرنامه‌ریزی اضطراری فعال شد.");
        await foreach (var request in queue.ReadAllAsync(stoppingToken))
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            store.RegisterCancellation(request.RunId, cts);
            try
            {
                using var scope = scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<EmergencyReschedulingService>();
                await service.RunJobAsync(request, cts.Token);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation("worker اضطراری هنگام خاموش‌شدن متوقف شد (run {RunId}).", request.RunId);
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "خطای غيرمنتظره در worker بازبرنامه‌ریزی اضطراری (run {RunId}).", request.RunId);
                store.Complete(request.RunId, "خطا در اجرا");
            }
            finally
            {
                store.DisposeCancellation(request.RunId);
            }
        }
    }
}

/// <summary>
/// watcher دوره‌ای ران‌های اضطراری منقضی (Phase 2.1 — بند ۶، سناریوی بازگشت خودکار):
/// هر ۳۰ ثانیه <see cref="EmergencyReschedulingService.ProcessExpiredRunsAsync"/> را صدا
/// می‌زند تا «بازگشت خودکار پس از پایان اعتبار» واقعاً خودکار باشد (نه فقط در startup
/// یا هنگام ساخت ران جدید).
/// </summary>
public sealed class ExpiredEmergencyRunWatcher(
    IServiceScopeFactory scopeFactory,
    ILogger<ExpiredEmergencyRunWatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
            catch (OperationCanceledException) { break; }
            try
            {
                using var scope = scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<EmergencyReschedulingService>();
                var restored = await service.ProcessExpiredRunsAsync(stoppingToken);
                if (restored > 0)
                    logger.LogInformation("{Count} ران اضطراری منقضی شد؛ به برنامهٔ پایه بازگردانده شد.", restored);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "بررسی دوره‌ای ران‌های منقضی اضطراری ناموفق بود");
            }
        }
    }
}

/// <summary>
/// worker پس‌زمینهٔ تولید برنامهٔ هوشمند: مصرف‌کنندهٔ تک‌نفرهٔ صف.
/// هر job با CTS لینک‌شده اجرا می‌شود تا لغو کاربر به solver منتقل گردد (بند ۱۱).
/// DbContext به ازای هر job از scope جدید ساخته می‌شود (worker singleton است).
/// </summary>
public class TimetablePlanningWorker(
    TimetableJobQueue queue,
    TimetableJobStore store,
    IServiceScopeFactory scopeFactory,
    ILogger<TimetablePlanningWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("worker تولید هوشمند برنامهٔ هفتگی فعال شد.");
        await foreach (var request in queue.ReadAllAsync(stoppingToken))
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            store.RegisterCancellation(request.GroupId, cts);
            try
            {
                using var scope = scopeFactory.CreateScope();
                // ICurrentUser در پس‌زمینه هویت HTTP ندارد؛ scope جدید به‌طور پیش‌فرض null برمی‌گرداند
                // و کوئری‌های سرویس صریح با IgnoreQueryFilters + schoolId فیلتر می‌شوند.
                var service = scope.ServiceProvider.GetRequiredService<TimetablePlanningService>();
                await service.RunJobAsync(request, cts.Token);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // خاموش‌شدن سرور: job ناتمام توسط RecoverStaleJobsAsync در startup بعدی بازیابی می‌شود
                logger.LogInformation("worker هنگام خاموش‌شدن متوقف شد (گروه {GroupId}).", request.GroupId);
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "خطای غيرمنتظره در worker تولید برنامه (گروه {GroupId}).", request.GroupId);
                store.Complete(request.GroupId, "خطا در اجرا");
            }
            finally
            {
                store.DisposeCancellation(request.GroupId);
            }
        }
    }
}