# OR-04 operational acceptance test on SchoolYar_Test (port 5099). ASCII-only.
# Tests the 4 deferred tasks: 06r (grade year/term labels), 03r (homework upload+deadline time),
# 07 (gradebook filters/normalized/Excel), 08 (report-card PDF). No Dev data written.
$ErrorActionPreference = 'Continue'
$base = 'http://localhost:5099'
$pass = 'Demo@12345'

function Get-AntiForgeryToken($html) {
    $m = [regex]::Match($html, '__RequestVerificationToken"[^>]*value="([^"]+)"')
    if (-not $m.Success) { $m = [regex]::Match($html, 'value="([^"]+)"[^>]*__RequestVerificationToken') }
    if ($m.Success) { return $m.Groups[1].Value }
    return $null
}

function Login($session, $user) {
    $login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $session -UseBasicParsing -TimeoutSec 30
    $token = Get-AntiForgeryToken $login.Content
    if (-not $token) { Write-Output "  LOGIN-FAIL: no token for $user"; return $false }
    $body = @{ UserName = $user; Password = $pass; RememberMe = 'false'; '__RequestVerificationToken' = $token }
    $r = Invoke-WebRequest -Uri "$base/Account/Login" -Method Post -Body $body -WebSession $session -UseBasicParsing -TimeoutSec 30 -MaximumRedirection 10
    Write-Output ("  LOGIN $user -> " + $r.StatusCode + ' ' + $r.BaseResponse.ResponseUri.AbsolutePath)
    return $true
}

function Check($name, $resp) {
    $code = $resp.StatusCode
    $mark = if ($code -eq 200) { 'PASS' } else { 'CHECK' }
    Write-Output ("  [$mark] $name -> HTTP $code")
}

function Try-Get($name, $url, $session) {
    try {
        $r = Invoke-WebRequest -Uri $url -WebSession $session -UseBasicParsing -TimeoutSec 60 -MaximumRedirection 10 -ErrorAction Stop
        Check $name $r
        return $r
    } catch {
        $code = 0
        if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
        Write-Output ("  [ERR ] $name -> HTTP $code " + $_.Exception.Message)
        return $null
    }
}

# ---------- ADMIN session ----------
Write-Output '=== ADMIN (schooladmin) ==='
$admin = New-Object Microsoft.PowerShell.Commands.WebRequestSession
Login $admin 'schooladmin' | Out-Null

# TASK 07: gradebook + filters + export (admin can access all classrooms)
$classroom = 'F0B142A4-67A2-4363-9669-E7AAC2BD8412'
$r = Try-Get 'Gradebook (all columns)' "$base/TeacherPortal/Gradebook/$classroom" $admin
if ($r) {
    $hasFilters = $r.Content -match 'name="yearId"' -and $r.Content -match 'name="term"' -and $r.Content -match 'name="subjectId"'
    $hasAvgMode = $r.Content -match 'name="avgMode"'
    $hasExcelBtn = $r.Content -match 'GradebookExport'
    $hasPrintBtn = $r.Content -match 'window.print'
    Write-Output ("  [TASK07] filters=$hasFilters avgMode=$hasAvgMode excelBtn=$hasExcelBtn printBtn=$hasPrintBtn")
    # normalized percentage shown when a score exists
    $hasPct = $r.Content -match 'gradebook-pct'
    Write-Output ("  [TASK07] normalizedPctCells=$hasPct")
}
$r = Try-Get 'Gradebook (filters+weighted)' "$base/TeacherPortal/Gradebook/$classroom?yearId=8AC4E343-9568-47D3-B637-013B89F5F405&term=1&avgMode=weighted" $admin
if ($r) { Write-Output ("  [TASK07] weightedView HTTP " + $r.StatusCode + " hasWeightedHeader=" + ($r.Content -match 'میانگین وزنی' -or $r.Content -match 'weighted')) }
$r = Try-Get 'GradebookExport (xlsx)' "$base/TeacherPortal/GradebookExport/$classroom" $admin
if ($r) {
    $isXlsx = $r.Headers['Content-Type'] -match 'spreadsheetml'
    $pdfMagic = $r.Content.Length -gt 100
    Write-Output ("  [" + $(if ($isXlsx -and $r.StatusCode -eq 200) { 'PASS' } else { 'CHECK' }) + "] [TASK07] GradebookExport -> HTTP " + $r.StatusCode + " type=" + $r.Headers['Content-Type'] + " bytes=" + $r.Content.Length)
}

# TASK 08: report-card PDF (student with scores in classroom 770E41AA)
$stu = '770E41AA-7388-4999-9A79-054854C0FF9A'
$r = Try-Get 'ReportCards/Card' "$base/ReportCards/Card/$stu" $admin
if ($r) { Write-Output ("  [TASK08] Card view HTTP " + $r.StatusCode + " hasPdfButton=" + ($r.Content -match 'ReportCards/Pdf')) }
$r = Try-Get 'ReportCards/Pdf' "$base/ReportCards/Pdf/$stu" $admin
if ($r) {
    $isPdf = $r.Headers['Content-Type'] -match 'pdf' -and $r.Content.Length -gt 1000
    $pdfSig = $r.Content.StartsWith('%PDF')
    Write-Output ("  [" + $(if ($isPdf -and $r.StatusCode -eq 200) { 'PASS' } else { 'CHECK' }) + "] [TASK08] ReportCards/Pdf -> HTTP " + $r.StatusCode + " type=" + $r.Headers['Content-Type'] + " bytes=" + $r.Content.Length + " pdfSig=$pdfSig")
}

# TASK 03r: homework create form (file upload + deadline time fields)
$r = Try-Get 'Homework/Create form' "$base/Homework/Create" $admin
if ($r) {
    $hasUpload = $r.Content -match 'name="Attachments"'
    $hasTime = $r.Content -match 'name="DueTime"'
    $hasMultipart = $r.Content -match 'multipart/form-data'
    Write-Output ("  [" + $(if ($hasUpload -and $hasTime -and $hasMultipart) { 'PASS' } else { 'CHECK' }) + "] [TASK03r] Homework/Create -> upload=$hasUpload time=$hasTime multipart=$hasMultipart")
}

# ---------- TEACHER session (teacher1) ----------
Write-Output '=== TEACHER (teacher1) ==='
$teacher = New-Object Microsoft.PowerShell.Commands.WebRequestSession
Login $teacher 'teacher1' | Out-Null
$r = Try-Get 'Teacher Gradebook (scoped)' "$base/TeacherPortal/Gradebook/$classroom" $teacher
$r = Try-Get 'Teacher Homework/Create' "$base/Homework/Create" $teacher

# ---------- STUDENT session (student01) ----------
Write-Output '=== STUDENT (student01) ==='
$student = New-Object Microsoft.PowerShell.Commands.WebRequestSession
Login $student 'student01' | Out-Null
$r = Try-Get 'StudentPortal dashboard' "$base/StudentPortal" $student
if ($r) { Write-Output ("  [TASK06r] dashboard hasYearTermLabel=" + ($r.Content -match 'سال ' -or $r.Content -match 'نوبت')) }

# ---------- PARENT session (parent24) ----------
Write-Output '=== PARENT (parent24) ==='
$parent = New-Object Microsoft.PowerShell.Commands.WebRequestSession
Login $parent 'parent24' | Out-Null
$r = Try-Get 'ParentPortal index' "$base/ParentPortal" $parent

Write-Output '=== DONE ==='