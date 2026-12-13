using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SchoolYar.Domain.Common;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Web.Infrastructure;

/// <summary>
/// ثبت متمرکز خطاها با کد رهگیری و نمایش پیام کاربرپسند فارسی (بندهای 14.01 تا 14.06).
/// </summary>
public class GlobalExceptionFilter(
    IErrorLogService errorLogService,
    ICurrentUser currentUser,
    ILogger<GlobalExceptionFilter> logger,
    IHostEnvironment environment) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            // خطای موردانتظار تجاری: رکورد هم‌زمان توسط کاربر دیگر تغییر کرده (بند 14.09)
            logger.LogWarning(context.Exception, "تعارض هم‌زمانی در ویرایش رکورد");
            context.Result = new ContentResult
            {
                StatusCode = StatusCodes.Status409Conflict,
                ContentType = "text/html; charset=utf-8",
                Content = "<div dir='rtl' style='font-family:tahoma;padding:20px'>این رکورد هم‌زمان توسط کاربر دیگری تغییر کرده است. لطفاً صفحه را بازخوانی کرده و تغییرات خود را دوباره اعمال کنید.</div>",
            };
            context.ExceptionHandled = true;
            return;
        }

        var entry = errorLogService.RecordAsync(
            context.Exception,
            context.HttpContext.Request.Path,
            context.HttpContext.Request.Method,
            currentUser.UserId,
            environment.ApplicationName + " " + (typeof(Program).Assembly.GetName().Version?.ToString() ?? "0.0.0"))
            .GetAwaiter().GetResult();

        logger.LogError(context.Exception, "خطای مدیریت‌نشده با کد رهگیری {ErrorId}", entry.ErrorId);

        context.Result = new ContentResult
        {
            StatusCode = StatusCodes.Status500InternalServerError,
            ContentType = "text/html; charset=utf-8",
            Content = $@"<div dir='rtl' style='font-family:tahoma;padding:24px;max-width:640px;margin:40px auto;border:1px solid #eee;border-radius:8px'>
<h3 style='color:#c0392b'>متأسفانه خطایی رخ داد</h3>
<p>تیم فنی در حال بررسی است. لطفاً کد رهگیری زیر را هنگام گزارش مشکل به پشتیبانی ارائه کنید:</p>
<p><code style='background:#f5f5f5;padding:4px 8px;border-radius:4px'>{entry.ErrorId}</code></p>
</div>",
        };
        context.ExceptionHandled = true;
    }
}