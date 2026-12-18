# Phase 3.2.1 — آزمون بسیار سبک (§6): باز شدن DemoAccounts و جابه‌جایی نقش‌ها
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$base = 'http://localhost:5088'
$results = @()

function Get-Token([string]$content) {
    $m = [regex]::Match($content, '__RequestVerificationToken[^>]*?value="([^"]+)"')
    if (-not $m.Success) { $m = [regex]::Match($content, 'value="([^"]+)"[^>]*?name="__RequestVerificationToken"') }
    if (-not $m.Success) { throw 'antiforgery token not found' }
    return $m.Groups[1].Value
}
function Login([string]$user, [string]$pass) {
    $s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    $l = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
    $t = ($l.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value
    $null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body @{ UserName=$user; Password=$pass; __RequestVerificationToken=$t } -WebSession $s -UseBasicParsing -MaximumRedirection 5
    return $s
}
function Demo-LoginAs($session, [string]$userName) {
    $page = Invoke-WebRequest -Uri "$base/Development/DemoAccounts" -WebSession $session -UseBasicParsing
    $tok = Get-Token $page.Content
    # بدون دنبال کردن ریدایرکت — سپس خودمان به پرتال می‌رویم
    $r = Invoke-WebRequest -Uri "$base/Development/DemoAccounts/Login" -Method POST -Body @{ userName=$userName; __RequestVerificationToken=$tok } -ContentType 'application/x-www-form-urlencoded' -WebSession $session -UseBasicParsing -MaximumRedirection 0 -ErrorAction SilentlyContinue
    return $r
}

# ۱) باز شدن DemoAccounts بدون خطا (ورود به‌عنوان مدیر)
$admin = Login 'schooladmin' 'Demo@12345'
$demo = Invoke-WebRequest -Uri "$base/Development/DemoAccounts" -WebSession $admin -UseBasicParsing
$cards = ([regex]::Matches($demo.Content, 'ورود به محیط نمایشی')).Count
$noDi = ($demo.Content -notmatch 'InvalidOperationException|Unable to resolve')
$results += "1) DemoAccounts opens => $($demo.StatusCode) cards=$cards noDiError=$noDi"

# ۲+۳) ورود به حساب معلم و مشاهده داشبورد
$null = Demo-LoginAs $admin 'teacher1'
$tp = Invoke-WebRequest -Uri "$base/TeacherPortal" -WebSession $admin -UseBasicParsing
$results += "2-3) teacher demo login + dashboard => $($tp.StatusCode) hasTimeline=$($tp.Content -match 'Timeline|برنامهٔ امروز|کلاس‌های من')"

# بازگشت‌پذیری: معلم می‌تواند به DemoAccounts برگردد
$backT = Invoke-WebRequest -Uri "$base/Development/DemoAccounts" -WebSession $admin -UseBasicParsing
$results += "3b) teacher can return to DemoAccounts => $($backT.StatusCode)"

# ۴+۵) ورود به حساب دانش‌آموز و مشاهده داشبورد
$null = Demo-LoginAs $admin 'student01'
$sp = Invoke-WebRequest -Uri "$base/StudentPortal" -WebSession $admin -UseBasicParsing
$results += "4-5) student demo login + dashboard => $($sp.StatusCode) hasPortal=$($sp.Content -match 'پنل دانش‌آموز|داشبورد|تکالیف')"
$backS = Invoke-WebRequest -Uri "$base/Development/DemoAccounts" -WebSession $admin -UseBasicParsing
$results += "5b) student can return to DemoAccounts => $($backS.StatusCode)"

# ۶+۷) ورود به حساب والد و مشاهده داشبورد
$null = Demo-LoginAs $admin 'parent08'
$pp = Invoke-WebRequest -Uri "$base/ParentPortal" -WebSession $admin -UseBasicParsing
$results += "6-7) parent demo login + dashboard => $($pp.StatusCode) hasPortal=$($pp.Content -match 'پنل والدین|فرزند|والدین')"
$backP = Invoke-WebRequest -Uri "$base/Development/DemoAccounts" -WebSession $admin -UseBasicParsing
$results += "7b) parent can return to DemoAccounts => $($backP.StatusCode)"

# ۸) بازگشت به مدیر
$null = Demo-LoginAs $admin 'schooladmin'
$dash = Invoke-WebRequest -Uri "$base/Dashboard" -WebSession $admin -UseBasicParsing
$finalDemo = Invoke-WebRequest -Uri "$base/Development/DemoAccounts" -WebSession $admin -UseBasicParsing
$results += "8) return to admin => Dashboard=$($dash.StatusCode) DemoAccounts=$($finalDemo.StatusCode)"

# ---------- خروجی ----------
$md = @('# آزمون بسیار سبک Phase 3.2.1 (§6)', '', '| نتیجه |', '|---|')
foreach ($r in $results) { $md += "| $r |" }
[IO.File]::WriteAllLines('g:\\Project\\test\\artifacts\\phase321_smoke.md', $md, (New-Object Text.UTF8Encoding $true))
$results | ForEach-Object { Write-Output $_ }
Write-Output 'PHASE321 SMOKE DONE'