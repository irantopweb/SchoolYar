<#
  SchoolYar environment switcher (Operational Readiness 03 - TASK 10)

  Usage:
    powershell -ExecutionPolicy Bypass -File scripts\switch-env.ps1 -TargetEnv Test    # test env  -> port 5099, SchoolYar_Test
    powershell -ExecutionPolicy Bypass -File scripts\switch-env.ps1 -TargetEnv Dev     # main env  -> port 5007, SchoolYar_Dev

  Guarantees:
    - Stops any running SchoolYar instance first (prevents multiple simultaneous instances).
    - Verifies the target database EXISTS before starting (prints the DB name).
    - Does NOT modify appsettings permanently (connection string is a session env-var override).
    - The Test environment shows a clear "test environment" badge in the UI (the app detects SchoolYar_Test).
    - Demo logins (4 roles): schooladmin / teacher1 / student01 / parent24  ->  Demo@12345   (admin: Platform@1234)
#>
param(
    [ValidateSet('Dev', 'Test')]
    [string]$TargetEnv = 'Dev'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$project  = Join-Path $repoRoot 'src\SchoolYar.Web\SchoolYar.Web.csproj'

# 1) Stop any running SchoolYar instance (no multiple simultaneous instances)
$running = Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" |
    Where-Object { $_.CommandLine -match 'SchoolYar' }
foreach ($proc in $running) {
    Write-Host ("Stopping running SchoolYar instance (PID " + $proc.ProcessId + ")...")
    Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Seconds 2

# 2) Resolve target database + port; verify the DB exists BEFORE starting anything
if ($TargetEnv -eq 'Test') { $dbName = 'SchoolYar_Test'; $port = 5099 }
else { $dbName = 'SchoolYar_Dev'; $port = 5007 }

$dbCheck = sqlcmd -S . -d master -Q "SET NOCOUNT ON; SELECT CASE WHEN DB_ID('$dbName') IS NOT NULL THEN 1 ELSE 0 END;" -h -1 -W
if (($dbCheck | Select-Object -Last 1).Trim() -ne '1') {
    Write-Host ("ERROR: target database '$dbName' does not exist. Aborting - nothing was started.")
    exit 1
}
Write-Host ("Target database verified: " + $dbName + "  (port " + $port + ")")

# 3) Start with a session-scoped connection string override (NO permanent config change)
if ($TargetEnv -eq 'Test') {
    Write-Host 'TEST ENVIRONMENT: the UI shows a warning badge and runs on SchoolYar_Test. Do NOT enter operational data.'
} else {
    Write-Host 'MAIN ENVIRONMENT: SchoolYar_Dev on port 5007 (operational data).'
}
Write-Host 'Demo logins (4 roles): schooladmin / teacher1 / student01 / parent24  ->  Demo@12345   (admin: Platform@1234)'
Write-Host ('Starting SchoolYar on http://localhost:' + $port + ' ...')

# OR-06.2 TASK 05: پایداری Instance در طول نشست‌های عامل
# مشکل قبلی: Start-Process -WindowStyle Hidden از طریق «Job Object» نشست والد اجرا می‌شد و
# با پایان نشست، هم dotnet و هم فرزند SchoolYar.Web.exe کشته می‌شدند (پورت 5099 → Connection Refused).
# راه‌حل: اجرای مستقل از Job Object با WMI (Win32_Process.Create) + انتقال صریح env varها
# به فرمان (چون env نشست والد به فرزندِ WMI ارث نمی‌رسد).
# نکتهٔ امنیتی: Connection String به‌عنوان env موقت در همان فرمان Inherit می‌شود؛
# هیچ فایل پیکربندی دائمی تغییر نمی‌کند (appsettings دست‌نخورده).
$conn = "Server=.;Database=$dbName;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
$dotnetExe = (Get-Command dotnet -ErrorAction Stop).Source
# فایل لانچر موقت: env را صریحاً در همان پروسه ست می‌کند (مقاوم به نقل‌قول‌های cmd)
# و WMI آن را مستقل از Session/Job Object اجرا می‌کند.
$launcher = Join-Path $env:TEMP ("schoolyar-start-" + $TargetEnv.ToLower() + ".cmd")
$content = "@echo off`r`n" +
           "chcp 65001 >nul`r`n" +
           "set `"ASPNETCORE_ENVIRONMENT=Development`"`r`n" +
           "set `"ConnectionStrings__SchoolYarDb=$conn`"`r`n" +
           "cd /d `"$repoRoot`"`r`n" +
           "`"$dotnetExe`" run --project `"$project`" --urls http://localhost:$port`r`n"
# نوشتن با UTF-8 بدون BOM (cmd با chcp 65001 مسیرهای ACII را خوب می‌بیند)
[System.IO.File]::WriteAllText($launcher, $content, (New-Object System.Text.UTF8Encoding($false)))

# روش WMI شیء Win32_Process.Create — مستقل از Job Object نشست.
$started = $false
try {
    $cmdLine = 'cmd.exe /c "' + $launcher + '"'
    $r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmdLine }
    if ($r -and ($r.ReturnValue -eq 0)) { $started = $true }
} catch { }
if (-not $started) {
    # fallback: روش ساده؛ در برخی محیط‌ها ممکن است با بستن نشست پایان یابد
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ConnectionStrings__SchoolYarDb = $conn
    Start-Process -FilePath 'dotnet' -ArgumentList 'run', '--project', $project, '--urls', "http://localhost:$port" -WindowStyle Hidden
    Write-Host 'NOTE: WMI start unavailable — used fallback Start-Process (may end with the session).'
}

# 4) Wait for health and report
$url = "http://localhost:$port/healthz"
$ok = $false
for ($i = 0; $i -lt 25; $i++) {
    Start-Sleep -Seconds 2
    try {
        $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 3
        if ($r.StatusCode -eq 200) { $ok = $true; break }
    } catch { }
}
if ($ok) { Write-Host ("SUCCESS: SchoolYar is up on " + $url + " using " + $dbName + ".") }
else { Write-Host 'WARNING: health check did not confirm within 50s. Check the dotnet window / logs.' }