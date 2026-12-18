using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Services;

// ===================== انتزاع ارائه‌دهندهٔ کلاس مجازی =====================

public sealed record VirtualMeetingRequest(
    Guid SessionId,
    string SchoolDisplayName,
    string ClassroomName,
    string? SubjectName,
    string? Title,
    DateTime ScheduledStartUtc,
    DateTime? ScheduledEndUtc,
    bool RecordingEnabled,
    int? Capacity,
    string? ModeratorSecretHint);

public sealed record VirtualMeetingInfo(
    string MeetingId,
    string? Name,
    bool IsRunning,
    int? AttendeeCount,
    int? Capacity,
    string? ModeratorUrl,
    string? ViewerUrl);

public sealed record VirtualRecording(string RecordingId, string? Name);

/// <summary>
/// قرارداد ارائه‌دهندهٔ کلاس مجازی. BigBlueButton اولین Provider است و این Interface
/// امکان اتصال به ارائه‌دهندگان دیگر را بدون تغییر در لایهٔ کسب‌وکار فراهم می‌کند.
/// تمام تماس‌ها از Backend انجام می‌شود؛ Secret هرگز به Frontend راه نمی‌یابد.
/// </summary>
public interface IVirtualClassProvider
{
    VirtualProviderKind Kind { get; }
    Task<VirtualMeetingInfo> CreateMeetingAsync(VirtualMeetingRequest request, CancellationToken ct = default);
    Task<VirtualMeetingInfo?> GetMeetingAsync(string meetingId, CancellationToken ct = default);
    Task<bool> EndMeetingAsync(string meetingId, CancellationToken ct = default);
    Task<IReadOnlyList<VirtualRecording>> GetRecordingsAsync(string meetingId, CancellationToken ct = default);
    /// <summary>آزمون اتصال (برای پنل تنظیمات سرور).</summary>
    Task<(bool Ok, string MessageFa)> TestConnectionAsync(string serverUrl, string? apiEndpoint, string? secret, CancellationToken ct = default);
}

/// <summary>انتخاب Provider بر اساس نوع سرور پیکربندی‌شده.</summary>
public interface IVirtualClassProviderFactory
{
    IVirtualClassProvider GetProvider(VirtualProviderKind kind);
}

public sealed class VirtualClassProviderFactory(
    BigBlueButtonProvider bbb,
    MockVirtualClassProvider mock) : IVirtualClassProviderFactory
{
    public IVirtualClassProvider GetProvider(VirtualProviderKind kind) => kind switch
    {
        VirtualProviderKind.BigBlueButton => bbb,
        VirtualProviderKind.Mock => mock,
        _ => throw new NotSupportedException("نوع ارائه‌دهنده پشتیبانی نمی‌شود."),
    };
}

// ===================== Provider شبیه‌ساز توسعه (Mock) =====================

/// <summary>
/// شبیه‌ساز سبک و مستقل برای محیط توسعه — بدون سرور واقعی. حالت شبیه‌سازی در UI
/// کاملاً مشخص است و در Production به‌صورت پیش‌فرض فعال نیست. semantics جلسه واقعی BBB:
/// جلسه از لحظهٔ ایجاد «در حال اجرا» است؛ gate ورود دانش‌آموزان در لایهٔ اپلیکیشن
/// (وضعیت جلسه) اعمال می‌شود، نه در Provider.
/// </summary>
public sealed class MockVirtualClassProvider : IVirtualClassProvider
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, MockMeeting> _meetings = new();

    public VirtualProviderKind Kind => VirtualProviderKind.Mock;

    private sealed class MockMeeting
    {
        public required string MeetingId { get; init; }
        public required string Name { get; init; }
        public bool Running { get; set; } = true;
        public int Attendees { get; set; }
        public int? Capacity { get; set; }
        public List<VirtualRecording> Recordings { get; } = [];
    }

    public Task<VirtualMeetingInfo> CreateMeetingAsync(VirtualMeetingRequest request, CancellationToken ct = default)
    {
        var meetingId = "mock-" + request.SessionId.ToString("N")[..12];
        var name = $"{request.ClassroomName}{(request.SubjectName is null ? "" : " — " + request.SubjectName)}{(request.Title is null ? "" : " — " + request.Title)}";
        var meeting = new MockMeeting { MeetingId = meetingId, Name = name, Capacity = request.Capacity };
        _meetings[meetingId] = meeting;
        return Task.FromResult(new VirtualMeetingInfo(
            meetingId, name, true, 0, request.Capacity,
            ModeratorUrl: $"https://mock.local/join/{meetingId}?role=moderator",
            ViewerUrl: $"https://mock.local/join/{meetingId}?role=viewer"));
    }

    public Task<VirtualMeetingInfo?> GetMeetingAsync(string meetingId, CancellationToken ct = default)
    {
        if (!_meetings.TryGetValue(meetingId, out var m)) return Task.FromResult<VirtualMeetingInfo?>(null);
        return Task.FromResult<VirtualMeetingInfo?>(new VirtualMeetingInfo(
            m.MeetingId, m.Name, m.Running, m.Attendees, m.Capacity,
            ModeratorUrl: $"https://mock.local/join/{m.MeetingId}?role=moderator",
            ViewerUrl: $"https://mock.local/join/{m.MeetingId}?role=viewer"));
    }

    public Task<bool> EndMeetingAsync(string meetingId, CancellationToken ct = default)
    {
        if (_meetings.TryGetValue(meetingId, out var m))
        {
            m.Running = false;
            // ضبط جلسه (در صورت فعال بودن) در پایان در دسترس است
            m.Recordings.Add(new VirtualRecording("mock-rec-" + meetingId, "ضبط جلسه " + m.Name));
            return Task.FromResult(true);
        }
        return Task.FromResult(false);
    }

    public Task<IReadOnlyList<VirtualRecording>> GetRecordingsAsync(string meetingId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VirtualRecording>>(
            _meetings.TryGetValue(meetingId, out var m) ? m.Recordings : []);

    public Task<(bool Ok, string MessageFa)> TestConnectionAsync(string serverUrl, string? apiEndpoint, string? secret, CancellationToken ct = default)
        => Task.FromResult((true, "شبیه‌ساز توسعه: اتصال Mock همواره برقرار است (بدون سرور واقعی)."));
}
// ===================== Provider واقعی BigBlueButton =====================

/// <summary>
/// پیاده‌سازی واقعی بر پایهٔ BigBlueButton API (مستندات رسمی API BBB).
///
/// ⚠ وضعیت تأیید: این پیاده‌سازی مطابق مستندات API پیاده‌سازی شده اما در این محیط
/// توسعه سرور واقعی BBB در دسترس نبوده؛ بنابراین «اتصال واقعی» آزمون نشده و نباید
/// موفق اعلام شود. پیش از استقرار، با سرور واقعی آزمون اتصال (TestConnection) بگیرید.
///
/// الگوریتم checksum مطابق مستندات BBB: SHA-256(secret + query-string) با پارامترها
/// به ترتیب مستند API و بدون پارامتر checksum؛ خروجی hex. پاسخ‌ها با format=json
/// درخواست می‌شوند. تمام تماس‌ها سمت Backend است.
/// </summary>
public sealed class BigBlueButtonProvider : IVirtualClassProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ISecretProtector _secrets;
    private readonly ILogger<BigBlueButtonProvider> _logger;

    public VirtualProviderKind Kind => VirtualProviderKind.BigBlueButton;

    public BigBlueButtonProvider(
        IHttpClientFactory httpClientFactory,
        ISecretProtector secrets,
        ILogger<BigBlueButtonProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _secrets = secrets;
        _logger = logger;
    }

    public async Task<VirtualMeetingInfo> CreateMeetingAsync(VirtualMeetingRequest request, CancellationToken ct = default)
    {
        var meetingId = request.SessionId.ToString("N");
        var name = $"{request.SchoolDisplayName} | {request.ClassroomName}" +
                   (request.SubjectName is null ? "" : $" | {request.SubjectName}") +
                   (request.Title is null ? "" : $" | {request.Title}");
        var validUntil = (request.ScheduledEndUtc ?? request.ScheduledStartUtc.AddHours(2))
            .ToUniversalTime().Subtract(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["meetingID"] = meetingId,
            ["name"] = name,
            ["record"] = request.RecordingEnabled ? "true" : "false",
            ["welcome"] = "false",
            ["validUntil"] = validUntil.ToString("F0", CultureInfo.InvariantCulture),
            // رمزهای مشتق‌شده از session — پایدار بین تلاش‌های دوباره (idempotency)
            ["moderatorPW"] = GenerateSessionPassword(request.SessionId, "mod"),
            ["attendeePW"] = GenerateSessionPassword(request.SessionId, "att"),
        };
        if (request.Capacity is int cap) parameters["capacity"] = cap.ToString(CultureInfo.InvariantCulture);

        var (ok, body, errorFa) = await CallAsync("create", parameters, null, null, ct);
        if (!ok) throw new InvalidOperationException(errorFa ?? "ایجاد جلسه ناموفق بود.");
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var returnCode = root.TryGetProperty("returncode", out var rc) ? rc.GetString() : null;
        if (returnCode != "SUCCESS")
            throw new InvalidOperationException("سرور BBB ایجاد جلسه را رد کرد: " +
                (root.TryGetProperty("message", out var m) ? m.GetString() : returnCode));
        var modUrl = root.TryGetProperty("moderatorJoinUrl", out var mu) ? mu.GetString() : null;
        var viewerUrl = root.TryGetProperty("joinUrl", out var ju) ? ju.GetString() : null;
        return new VirtualMeetingInfo(meetingId, name, true, null, request.Capacity, modUrl, viewerUrl);
    }

    public async Task<VirtualMeetingInfo?> GetMeetingAsync(string meetingId, CancellationToken ct = default)
    {
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["meetingID"] = meetingId };
        var (ok, body, errorFa) = await CallAsync("getMeeting", parameters, null, null, ct);
        if (!ok) { _logger.LogWarning("getMeeting ناموفق: {Error}", errorFa); return null; }
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (!root.TryGetProperty("returncode", out var rc) || rc.GetString() != "SUCCESS") return null;
        bool running = root.TryGetProperty("features", out var feat) && feat.ValueKind == JsonValueKind.Object &&
                       feat.TryGetProperty("running", out var run) && run.GetString() == "true";
        int? attendees = root.TryGetProperty("features", out var feat2) && feat2.ValueKind == JsonValueKind.Object &&
                       feat2.TryGetProperty("attendees", out var att) && att.TryGetInt32(out var a) ? a : null;
        string? name = root.TryGetProperty("meetingName", out var mn) ? mn.GetString() : null;
        return new VirtualMeetingInfo(meetingId, name, running, attendees, null, null, null);
    }

    public async Task<bool> EndMeetingAsync(string meetingId, CancellationToken ct = default)
    {
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["meetingID"] = meetingId };
        var (ok, _, _) = await CallAsync("end", parameters, null, null, ct);
        return ok;
    }

    public async Task<IReadOnlyList<VirtualRecording>> GetRecordingsAsync(string meetingId, CancellationToken ct = default)
    {
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["meetingID"] = meetingId };
        var (ok, body, _) = await CallAsync("getRecordings", parameters, null, null, ct);
        if (!ok) return [];
        using var doc = JsonDocument.Parse(body);
        var result = new List<VirtualRecording>();
        if (doc.RootElement.TryGetProperty("recordings", out var recs) && recs.ValueKind == JsonValueKind.Array)
            foreach (var r in recs.EnumerateArray())
                result.Add(new VirtualRecording(
                    r.TryGetProperty("recordID", out var rid) ? rid.GetString() : null,
                    r.TryGetProperty("name", out var nm) ? nm.GetString() : null));
        return result;
    }
    public async Task<(bool Ok, string MessageFa)> TestConnectionAsync(string serverUrl, string? apiEndpoint, string? secret, CancellationToken ct = default)
    {
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var (ok, _, errorFa) = await CallAsync("getMeetingCapabilities", parameters, serverUrl, apiEndpoint, ct, secret);
        if (!ok) return (false, errorFa ?? "اتصال برقرار نشد.");
        return (true, "اتصال به سرور BigBlueButton برقرار است.");
    }

    // ---------- هستهٔ تماس API ----------
    private async Task<(bool Ok, string? Body, string? ErrorFa)> CallAsync(
        string apiMethod, SortedDictionary<string, string> parameters,
        string? serverUrlOverride, string? apiEndpointOverride, CancellationToken ct, string? secretOverride = null)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("bbb");
            var baseUrl = (serverUrlOverride ?? string.Empty).TrimEnd('/') + "/" +
                          (string.IsNullOrEmpty(apiEndpointOverride) ? "api.php" : apiEndpointOverride!.TrimStart('/'));
            // checksum بدون خودِ checksum محاسبه می‌شود (مطابق مستندات BBB)
            var queryString = string.Join("&", parameters.Select(kv =>
                Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value)));
            var secret = secretOverride ?? string.Empty;
            var checksum = ComputeChecksum(secret, queryString);
            // ساختار استاندارد BBB: base/api.php?METHOD?params&checksum=...
            var url = baseUrl + "?" + apiMethod + "?" + queryString + "&checksum=" + checksum;
            var response = await client.GetAsync(url, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                return (false, null, $"سرور BBB پاسخ {(int)response.StatusCode} داد.");
            return (true, body, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "تماس با BBB ({Method}) ناموفق بود.", apiMethod);
            return (false, null, "ارتباط با سرور BigBlueButton ممکن نیست.");
        }
    }

    /// <summary>checksum = SHA256(secret + query-string) به‌صورت hex — مطابق مستندات BBB.</summary>
    private static string ComputeChecksum(string secret, string queryString)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(secret + queryString);
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string GenerateSessionPassword(Guid sessionId, string kind)
    {
        // رمز مشتق‌شده از session — پایدار بین تلاش‌های دوباره (idempotency) ولی غیرقابل حدس
        var bytes = System.Text.Encoding.UTF8.GetBytes(sessionId.ToString("N") + kind + "SchoolYar-BBB-v1");
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}