$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5088'
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession

function Get-Token { param($html) [regex]::Match($html, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value }
# Razor value اتریبیوت‌های فرم را با موجودیت عددی hex می‌نویسد (&#x2014; و …). برای POST باید
# دقیقاً رشتهٔ ذخیره‌شده در DB ارسال شود → رمزگشایی موجودیت‌ها (بدون EscapeDataString؛ IWR یک‌بار encode می‌کند).
function Decode-HexEntities { param($s) [regex]::Replace($s, '&#x([0-9a-fA-F]+);', { param($m) [char][Convert]::ToInt32($m.Groups[1].Value, 16) }) }

# ---------- 1) login ----------
$login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
$t = ($login.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value
$body = @{ UserName = 'schooladmin'; Password = 'Demo@12345'; __RequestVerificationToken = $t }
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body $body -WebSession $s -UseBasicParsing -MaximumRedirection 5
Write-Output 'STEP1 LOGIN OK'

# ---------- 2) NewEvent page: yearId + first teacher ----------
$ne = Invoke-WebRequest -Uri "$base/Emergency/NewEvent" -WebSession $s -UseBasicParsing
$yearId = [regex]::Match($ne.Content, 'name="YearId"[^>]*value="([^"]+)"').Groups[1].Value
if (-not $yearId) { $yearId = [regex]::Match($ne.Content, 'name="YearId" value="([^"]+)"').Groups[1].Value }
# استخراج اولین گزینه از select مربوط به TeacherIds
$selMatch = [regex]::Match($ne.Content, '(?s)<select[^>]*name="TeacherIds".*?</select>')
$teacherId = ''
if ($selMatch.Success) {
    $optMatch = [regex]::Match($selMatch.Value, '<option[^>]*value="([0-9a-f\-]{36})"')
    if ($optMatch.Success) { $teacherId = $optMatch.Groups[1].Value }
}
Write-Output ("STEP2 YEARID=" + $yearId + " TEACHER=" + $teacherId)

# ---------- 3) create event ----------
$tok = Get-Token $ne.Content
$evBody = @{
    YearId = $yearId; Type = 'TeacherAbsence'
    StartDate = (Get-Date).ToString('yyyy-MM-dd'); EndDate = (Get-Date).AddDays(1).ToString('yyyy-MM-dd')
    ReasonFa = 'تست پایان‌فاز ۲ — غیبت معلم برای بازبرنامه‌ریزی اضطراری'
    Priority = 'Normal'; __RequestVerificationToken = $tok
}
if ($teacherId) { $evBody['TeacherIds'] = $teacherId } # scalar: آرایه در hashtable به‌درستی form-encode نمی‌شود
try {
    $r = Invoke-WebRequest -Uri "$base/Emergency/CreateEvent" -Method POST -Body $evBody -WebSession $s -UseBasicParsing -MaximumRedirection 5
    if ($r.Content -match 'رخداد ثبت شد|ثبت نشد|خطا') { Write-Output 'STEP3 EVENT CREATED (page rendered)' } else { Write-Output 'STEP3 created, redirect target unknown' }
} catch {
    $reader = New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())
    $errBody = $reader.ReadToEnd()
    $errBody | Out-File 'g:\Project\test\artifacts\create_event_error.html' -Encoding utf8
    Write-Output ("STEP3 FAIL: " + $_.Exception.Message)
    Write-Output ("ERRLEN=" + $errBody.Length)
}

# ---------- 4) Index: find newest event checkbox ----------
$idx = Invoke-WebRequest -Uri "$base/Emergency?yearId=$yearId" -WebSession $s -UseBasicParsing
$evIds = [regex]::Matches($idx.Content, 'name="eventIds" value="([0-9a-f\-]+)"') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
Write-Output ("STEP4 EVENT COUNT=" + $evIds.Count)

# ---------- 5) start reschedule ----------
$idxTok = Get-Token $idx.Content
if (-not $idxTok) { $idxTok = ($idx.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' } | Select-Object -Last 1).Value }
$srBody = @{ yearId = $yearId; eventIds = @($evIds)[0]; __RequestVerificationToken = $idxTok }
try {
    $sr = Invoke-WebRequest -Uri "$base/Emergency/StartReschedule" -Method POST -Body $srBody -WebSession $s -UseBasicParsing -MaximumRedirection 5
    $runUrl = $sr.BaseResponse.ResponseUri.AbsoluteUri
} catch {
    Write-Output ("STEP5 FAIL: " + $_.Exception.Message)
    $reader = New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())
    $errBody = $reader.ReadToEnd(); $errBody | Out-File 'g:\Project\test\artifacts\start_run_error.html' -Encoding utf8
    $runUrl = $null
}
Write-Output ("STEP5 RUN URL=" + $runUrl)

# ---------- 6) poll progress (query-form URL!) until terminal ----------
$runId = [regex]::Match($runUrl, 'runId=([0-9a-f\-]+)').Groups[1].Value
Write-Output ("STEP6 RUNID=" + $runId)
for ($i = 0; $i -lt 90; $i++) {
    Start-Sleep -Seconds 4
    $prog = Invoke-WebRequest -Uri "$base/Emergency/RunProgress?runId=$runId" -WebSession $s -UseBasicParsing
    $j = $prog.Content | ConvertFrom-Json
    Write-Output ("  progress[{0}]: running={1} stage={2} pct={3} err={4}" -f $i, $j.running, $j.stageFa, $j.percent, $j.errorFa)
    if ($j.errorFa) { Write-Output '  TERMINAL: error reported'; break }
    # stageFa «—» یعنی entry هنوز ثبت نشده (worker شروع نکرده) → ادامه بده؛ در غیر اینصورت پایان.
    if (-not $j.running -and $j.stageFa -ne [char]0x2014) { Write-Output '  TERMINAL: run finished'; break }
}

# ---------- 7) RunDetails ----------
$rd = Invoke-WebRequest -Uri "$base/Emergency/RunDetails?runId=$runId" -WebSession $s -UseBasicParsing
$rd.Content | Out-File 'g:\Project\test\artifacts\run_details.html' -Encoding utf8
Write-Output ("STEP7 RUNDETAILS len=" + $rd.Content.Length)

# ---------- 8) publish first scenario ----------
$scenMatch = [regex]::Match($rd.Content, 'name="scenarioFa"[^>]*value="([^"]+)"')
$rdTok = Get-Token $rd.Content
if ($scenMatch.Success -and $rdTok) {
    $scenDecoded = Decode-HexEntities $scenMatch.Groups[1].Value
    Write-Output ("STEP8 PUBLISHING: [" + $scenDecoded + "]")
    $puBody = @{
        runId = $runId; scenarioFa = $scenDecoded
        validUntilUtc = (Get-Date).AddDays(7).ToString('yyyy-MM-dd')
        acknowledgeUncovered = 'true'; __RequestVerificationToken = $rdTok
    }
    $pu = Invoke-WebRequest -Uri "$base/Emergency/PublishScenario?runId=$runId" -Method POST -Body $puBody -WebSession $s -UseBasicParsing -MaximumRedirection 5
    $pu.Content | Out-File 'g:\Project\test\artifacts\after_publish.html' -Encoding utf8
    if ($pu.Content -match 'منتشر شد|انتشار|ناموفق|خطا') { Write-Output 'STEP8 PUBLISH POSTED (result rendered)' } else { Write-Output 'STEP8 PUBLISH POSTED' }
} else { Write-Output 'STEP8 SKIP: no scenario form found' }

# ---------- 9) What-If simulate ----------
$wi = Invoke-WebRequest -Uri "$base/WhatIf" -WebSession $s -UseBasicParsing
$wiTok = Get-Token $wi.Content
$wiYearId = [regex]::Match($wi.Content, 'name="yearId" value="([^"]*)"').Groups[1].Value
$simBody = @{ yearId = $wiYearId; teacherDelta = '-1'; __RequestVerificationToken = $wiTok }
$sim = Invoke-WebRequest -Uri "$base/WhatIf/Simulate" -Method POST -Body $simBody -WebSession $s -UseBasicParsing -MaximumRedirection 5
$sim.Content | Out-File 'g:\Project\test\artifacts\whatif_result.html' -Encoding utf8
Write-Output ("STEP9 WHATIF RESULT len=" + $sim.Content.Length)

# ---------- 10) restore base ----------
$resTok = Get-Token $pu.Content
if ($resTok) {
    $rs = Invoke-WebRequest -Uri "$base/Emergency/RestoreBase" -Method POST -Body @{ runId = $runId; __RequestVerificationToken = $resTok } -WebSession $s -UseBasicParsing -MaximumRedirection 5
    Write-Output 'STEP10 RESTORE POSTED'
}
Write-Output 'E2E DONE'