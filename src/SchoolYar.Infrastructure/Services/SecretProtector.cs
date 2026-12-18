using Microsoft.AspNetCore.DataProtection;

namespace SchoolYar.Infrastructure.Services;

/// <summary>
/// رمزنگاری/رمزگشایی اطلاعات محرمانه (مثل Shared Secret سرور BigBlueButton).
/// کلیدها توسط DataProtection در App_Data/keyring نگهداری می‌شوند (خارج از Git).
/// اطلاعات رمزنگاری‌شده هرگز به Frontend، Log عمومی یا Git راه نمی‌یابند.
/// </summary>
public interface ISecretProtector
{
    string Protect(string plaintext);
    string? Unprotect(string? protectedText);
    bool IsProtected(string? value);
}

public sealed class DataProtectionSecretProtector : ISecretProtector
{
    private readonly IDataProtector _protector;

    public DataProtectionSecretProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("SchoolYar.Secrets.v1");
    }

    public string Protect(string plaintext) => _protector.Protect(plaintext);

    public string? Unprotect(string? protectedText)
    {
        if (string.IsNullOrEmpty(protectedText)) return null;
        try { return _protector.Unprotect(protectedText); }
        catch (ArgumentException) { return null; } // دادهٔ قدیمی/نامعتبر — بی‌صدا null
    }

    public bool IsProtected(string? value) => !string.IsNullOrEmpty(value) && value!.StartsWith(".Cf");
}