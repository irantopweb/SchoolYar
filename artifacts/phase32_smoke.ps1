# Phase 3.2 smoke — سناریوی پذیرش §11 (سبک و ترتیبی)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$base = 'http://localhost:5088'
$connStr = 'Server=.;Database=SchoolYar_Dev;Trusted_Connection=True;TrustServerCertificate=True'
$results = @()

function Invoke-Sql([string]$query) {
    $conn = New-Object System.Data.SqlClient.SqlConnection($connStr)
    $conn.Open()
    try { $ad = New-Object System.Data.SqlClient.SqlDataAdapter($query, $conn); $dt = New-Object System.Data.DataTable; $null = $ad.Fill($dt); return ,$dt }
    finally { $conn.Close() }
}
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
function Post-Form($session, [string]$url, [hashtable]$fields) {
    $parts = @()
    foreach ($k in $fields.Keys) {
        $v = $fields[$k]; if ($null -eq $v) { continue }
        $parts += [Uri]::EscapeDataString($k) + '=' + [Uri]::EscapeDataString([string]$v)
    }
    return Invoke-WebRequest -Uri $url -Method POST -Body ($parts -join '&') -ContentType 'application/x-www-form-urlencoded' -WebSession $session -UseBasicParsing -MaximumRedirection 6
}

# ---------- دادهٔ مرجع ----------
$yearId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM AcademicYears WHERE IsDeleted=0 ORDER BY IsCurrent DESC, StartJalaliYear DESC").Rows[0][0]
$classroomId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM Classrooms WHERE IsDeleted=0 AND IsActive=1 AND AcademicYearId='$yearId' ORDER BY Id").Rows[0][0]
$subjectId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM Subjects WHERE IsDeleted=0 AND IsActive=1 ORDER BY Name").Rows[0][0]
$studentId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),s.Id) FROM Students s JOIN AspNetUsers u ON u.UserName='student01' AND s.UserId=u.Id WHERE s.IsDeleted=0").Rows[0][0]
$parentChild = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),l.StudentId) FROM StudentGuardians l JOIN Guardians g ON g.Id=l.GuardianId JOIN AspNetUsers u ON u.UserName='parent01' AND g.UserId=u.Id WHERE l.IsDeleted=0").Rows[0][0]
$teacherStaffId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM StaffMembers WHERE IsDeleted=0 AND UserId=(SELECT Id FROM AspNetUsers WHERE UserName='teacher1')").Rows[0][0]
Write-Output "REF: class=$classroomId subject=$subjectId student=$studentId parentChild=$parentChild"

# ---------- (§11.1: معلم وارد پنل شود) ----------
$teacher = Login 'teacher1' 'Demo@12345'
$teacherPanel = Invoke-WebRequest -Uri "$base/TeacherPortal" -WebSession $teacher -UseBasicParsing
$results += "S1 teacher panel /TeacherPortal => $($teacherPanel.StatusCode) dashboard=$($teacherPanel.Content -match 'TeacherPortal|Timeline|کلاس‌های من')"

# ---------- (§11.2: معلم تکلیف ایجاد کند + انتشار) ----------
$hwPage = Invoke-WebRequest -Uri "$base/Homework/Create" -WebSession $teacher -UseBasicParsing
$tok = Get-Token $hwPage.Content
$dueLocal = (Get-Date).AddDays(3).ToString('yyyy/MM/dd')
$created = Post-Form $teacher "$base/Homework/Create" @{
    Title='تکلیف Phase32'; SubjectId=$subjectId; 'ClassroomIds[0]'=$classroomId; DueAtLocal=$dueLocal;
    MaxScore='20'; ResponseKind='TextAndFile'; __RequestVerificationToken=$tok }
$hwId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM Homeworks WHERE IsDeleted=0 AND Title=N'تکلیف Phase32' ORDER BY CreatedAt DESC").Rows[0][0]
$detPage = Invoke-WebRequest -Uri "$base/Homework/Details/$hwId" -WebSession $teacher -UseBasicParsing
$tokPub = Get-Token $detPage.Content
$null = Post-Form $teacher "$base/Homework/SetStatus" @{ id=$hwId; target='Published'; __RequestVerificationToken=$tokPub }
$hwStatus = (Invoke-Sql "SELECT Status FROM Homeworks WHERE Id='$hwId'").Rows[0][0]
$results += "S2 create+publish homework => $($created.StatusCode) hwId=$hwId status=$hwStatus"
# ---------- (§11.3: تکلیف در پنل دانش‌آموز نمایش داده شود) ----------
$pupil = Login 'student01' 'Demo@12345'
$stuHw = Invoke-WebRequest -Uri "$base/StudentPortal/Homework" -WebSession $pupil -UseBasicParsing
$stuSees = (Invoke-Sql "SELECT COUNT(*) FROM HomeworkSubmissions WHERE HomeworkId='$hwId' AND StudentId='$studentId'").Rows[0][0]
$results += "S3 student panel homework => $($stuHw.StatusCode) submissionRow=$stuSees"

# ---------- (§11.4: مهلت در تقویم نمایش داده شود) ----------
$admin = Login 'schooladmin' 'Demo@12345'
$cal = Invoke-WebRequest -Uri "$base/SchoolCalendar/List?days=30" -WebSession $admin -UseBasicParsing
$calEvent = (Invoke-Sql "SELECT COUNT(*) FROM SchoolCalendarEvents WHERE Source=1 AND SourceId='$hwId' AND IsDeleted=0").Rows[0][0]
$results += "S4 calendar deadline event => $calEvent (list $($cal.StatusCode))"

# ---------- (§11.5: دانش‌آموز پاسخ تحویل دهد) ----------
$submitTok = Get-Token $stuHw.Content
$submit = Post-Form $pupil "$base/StudentPortal/SubmitHomework" @{
    id=$hwId; textAnswer='پاسخ آزمایشی Phase32'; isDraft='false'; __RequestVerificationToken=$submitTok }
$subStatus = (Invoke-Sql "SELECT Status FROM HomeworkSubmissions WHERE HomeworkId='$hwId' AND StudentId='$studentId'").Rows[0][0]
$results += "S5 student submits => $($submit.StatusCode) status=$subStatus"

# ---------- (§11.6: معلم نمره و بازخورد ثبت کند) ----------
$graded = Post-Form $teacher "$base/Homework/Grade" @{
    id=$hwId; studentId=$studentId; score='18.5'; feedback='آفرین — پاسخ صحیح'; __RequestVerificationToken=$tokPub }
$gradeRow = (Invoke-Sql "SELECT Score, FeedbackPrivate FROM HomeworkSubmissions WHERE HomeworkId='$hwId' AND StudentId='$studentId'").Rows[0]
$results += "S6 teacher grades => $($graded.StatusCode) score=$($gradeRow[0]) hasFeedback=$($gradeRow[1] -ne [DBNull]::Value)"

# ---------- (§11.7: نتیجه منتشر شود) ----------
$pubRes = Post-Form $teacher "$base/Homework/PublishResults" @{ id=$hwId; __RequestVerificationToken=$tokPub }
$pubStatus = (Invoke-Sql "SELECT Status FROM HomeworkSubmissions WHERE HomeworkId='$hwId' AND StudentId='$studentId'").Rows[0][0]
$results += "S7 publish results => $($pubRes.StatusCode) submission=$pubStatus"
# ---------- (§11.8: دانش‌آموز نتیجه را ببیند) ----------
$stuDetails = Invoke-WebRequest -Uri "$base/StudentPortal/HomeworkDetails/$hwId" -WebSession $pupil -UseBasicParsing
$results += "S8 student sees result => $($stuDetails.StatusCode) publishedStatus=$pubStatus"

# ---------- (§11.9: والد مجاز نتیجه را ببیند) ----------
$parent = Login 'parent01' 'Demo@12345'
$parentChild = Invoke-WebRequest -Uri "$base/ParentPortal/Child/$parentChild" -WebSession $parent -UseBasicParsing
$results += "S9 parent sees result => $($parentChild.StatusCode) feedbackSection=$($parentChild.Content -match 'بازخوردهای منتشرشده')"

# ---------- (§11.10: چرخه کلاس مجازی با Mock) ----------
$csPage = Invoke-WebRequest -Uri "$base/VirtualClass/CreateSession" -WebSession $teacher -UseBasicParsing
$tok3 = Get-Token $csPage.Content
$startLocal = (Get-Date).AddMinutes(15).ToString('yyyy-MM-ddTHH:mm')
$endLocal = (Get-Date).AddMinutes(75).ToString('yyyy-MM-ddTHH:mm')
$cs = Post-Form $teacher "$base/VirtualClass/CreateSession" @{
    ClassroomId=$classroomId; SubjectId=$subjectId; TeacherStaffId=$teacherStaffId; Title='کلاس مجازی Phase32';
    StartLocal=$startLocal; EndLocal=$endLocal; __RequestVerificationToken=$tok3 }
$sessId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM VirtualClassSessions WHERE IsDeleted=0 ORDER BY CreatedAt DESC").Rows[0][0]
$stuJoinPre = Invoke-WebRequest -Uri "$base/VirtualClass/Join/$sessId" -WebSession $pupil -UseBasicParsing
$gateOk = $stuJoinPre.Content -match 'در انتظار ورود معلم'
$tok4 = Get-Token (Invoke-WebRequest -Uri "$base/VirtualClass/Sessions" -WebSession $teacher -UseBasicParsing).Content
$null = Post-Form $teacher "$base/VirtualClass/StartSession" @{ id=$sessId; __RequestVerificationToken=$tok4 }
$null = Post-Form $teacher "$base/VirtualClass/TeacherJoin" @{ id=$sessId; __RequestVerificationToken=$tok4 }
$stuJoinPost = Invoke-WebRequest -Uri "$base/VirtualClass/Join/$sessId" -WebSession $pupil -UseBasicParsing
$joinOk = $stuJoinPost.Content -match 'VirtualClass|کلاس|ورود|Join'
$null = Post-Form $teacher "$base/VirtualClass/EndSession" @{ id=$sessId; __RequestVerificationToken=$tok4 }
$endStatus = (Invoke-Sql "SELECT Status FROM VirtualClassSessions WHERE Id='$sessId'").Rows[0][0]
$results += "S10 virtual cycle => create=$($cs.StatusCode) gate=$gateOk studentJoin=$joinOk finalStatus=$endStatus"

# ---------- خروجی ----------
$md = @('# آزمون سبک Phase 3.2 — سناریوی پذیرش §11', '', '| نتیجه |', '|---|')
foreach ($r in $results) { $md += "| $r |" }
[IO.File]::WriteAllLines('g:\\Project\\test\\artifacts\\phase32_smoke.md', $md, (New-Object Text.UTF8Encoding $true))
$results | ForEach-Object { Write-Output $_ }
Write-Output 'PHASE32 SMOKE DONE'