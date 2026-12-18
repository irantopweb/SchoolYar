# Phase 3 smoke test — ۱۲ سناریوی سبک مأموریت (دادهٔ کوچک، بدون موتور سنگین)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$base = 'http://localhost:5088'
$connStr = 'Server=.;Database=SchoolYar_Dev;Trusted_Connection=True;TrustServerCertificate=True'
$results = @()

function Invoke-Sql([string]$query) {
    $conn = New-Object System.Data.SqlClient.SqlConnection($connStr)
    $conn.Open()
    try {
        $ad = New-Object System.Data.SqlClient.SqlDataAdapter($query, $conn)
        $dt = New-Object System.Data.DataTable
        $null = $ad.Fill($dt)
        return ,$dt
    } finally { $conn.Close() }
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
        $v = $fields[$k]
        if ($null -eq $v) { continue }
        if ($v -is [array]) { foreach ($item in $v) { $parts += [Uri]::EscapeDataString($k) + '=' + [Uri]::EscapeDataString([string]$item) } }
        else { $parts += [Uri]::EscapeDataString($k) + '=' + [Uri]::EscapeDataString([string]$v) }
    }
    return Invoke-WebRequest -Uri $url -Method POST -Body ($parts -join '&') -ContentType 'application/x-www-form-urlencoded' -WebSession $session -UseBasicParsing -MaximumRedirection 6
}

$png1x1 = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==')

# ---------- داده‌های مرجع ----------
$studentRow = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) AS Id, CONVERT(varchar(36),ClassroomId) AS ClassroomId FROM Students WHERE IsDeleted=0 AND UserId IS NOT NULL AND Status=1 ORDER BY FileNumber").Rows[0]
$studentId = $studentRow.Id
$classroomId = $studentRow.ClassroomId
$parentChild = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),l.StudentId) AS Id FROM StudentGuardians l JOIN Guardians g ON g.Id=l.GuardianId JOIN AspNetUsers u ON u.UserName='parent01' AND g.UserId=u.Id WHERE l.IsDeleted=0").Rows[0]
$otherStudent = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) AS Id FROM Students WHERE IsDeleted=0 AND Id<>'$studentId' AND Status=1 ORDER BY FileNumber DESC").Rows[0]
Write-Output "REF: student=$studentId parentChild=$($parentChild.Id) other=$($otherStudent.Id)"

# ---------- ورود ----------
$admin = Login 'schooladmin' 'Demo@12345'
$teacher = Login 'teacher1' 'Demo@12345'
$pupil = Login 'student01' 'Demo@12345'
$parent = Login 'parent01' 'Demo@12345'
Write-Output 'LOGINS OK'

# ============ سناریو ۱ و ۲: آپلود و تعویض تصویر ============
function Upload-Photo($session, [byte[]]$bytes, [string]$fileName) {
    $boundary = '----sy' + [Guid]::NewGuid().ToString('N')
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.StreamWriter($ms, [Text.Encoding]::UTF8)
    $w.Write("--$boundary`r`nContent-Disposition: form-data; name=`"file`"; filename=`"$fileName`"`r`nContent-Type: image/png`r`n`r`n")
    $w.Flush(); $ms.Write($bytes, 0, $bytes.Length); $w.Write("`r`n")
    $w.Write("--$boundary--`r`n"); $w.Flush()
    return Invoke-WebRequest -Uri "$base/Files/UploadPhoto?ownerType=Student&ownerId=$studentId" -Method POST -Body $ms.ToArray() -ContentType "multipart/form-data; boundary=$boundary" -WebSession $session -UseBasicParsing -MaximumRedirection 6
}
$r1 = Upload-Photo $admin $png1x1 'test-photo.png'
$hasPhoto = (Invoke-Sql "SELECT PhotoPath FROM Students WHERE Id='$studentId'").Rows[0][0]
$results += "S1 photo upload => $($r1.StatusCode) photoPath=$hasPhoto"
$r2 = Upload-Photo $admin $png1x1 'replacement.png'
$newPhoto = (Invoke-Sql "SELECT PhotoPath FROM Students WHERE Id='$studentId'").Rows[0][0]
$results += "S2 photo replaced => $($r2.StatusCode) changed=$($newPhoto -ne $hasPhoto)"

# ============ سناریو ۳: پرونده + PDF فارسی ============
$prof = Invoke-WebRequest -Uri "$base/Students/Profile/$studentId" -WebSession $admin -UseBasicParsing
$results += "S3 profile page => $($prof.StatusCode) len=$($prof.Content.Length)"
$pdf = Invoke-WebRequest -Uri "$base/Reports/StudentProfilePdf/$studentId" -WebSession $admin -UseBasicParsing
$isPdf = $pdf.Content[0] -eq '%' -and $pdf.Content[1] -eq 'P' -and $pdf.Content[2] -eq 'D' -and $pdf.Content[3] -eq 'F'
$results += "S3 profile PDF => $($pdf.StatusCode) bytes=$($pdf.Content.Length) validPdf=$isPdf"
$card = Invoke-WebRequest -Uri "$base/Reports/StudentCardPdf/$studentId" -WebSession $admin -UseBasicParsing
$results += "S3 student card PDF => $($card.StatusCode) bytes=$($card.Content.Length)"
# ============ سناریو ۴: معلم تکلیف ایجاد و منتشر می‌کند ============
$subjId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM Subjects WHERE IsDeleted=0 AND IsActive=1 ORDER BY Name").Rows[0][0]
$hwPage = Invoke-WebRequest -Uri "$base/Homework/Create" -WebSession $teacher -UseBasicParsing
$tok = Get-Token $hwPage.Content
$dueJalali = (Get-Date).AddDays(3).ToString('yyyy/MM/dd')
$hwPost = Post-Form $teacher "$base/Homework/Create" @{
    Title='آزمون دودمانی فاز ۳'; Description='پاسخ تشریحی بنویسید'; SubjectId=$subjId;
    ClassroomIds=$classroomId; DueAtLocal=$dueJalali; MaxScore='20'; ResponseKind='Text'; AllowLateSubmission='true'; __RequestVerificationToken=$tok }
$hwId = ($hwPost.BaseResponse.ResponseUri.AbsolutePath -split '/')[-1]
$results += "S4 create homework => $($hwPost.StatusCode) id=$hwId"
$detPage = Invoke-WebRequest -Uri "$base/Homework/Details/$hwId" -WebSession $teacher -UseBasicParsing
$tok2 = Get-Token $detPage.Content
$pub = Post-Form $teacher "$base/Homework/SetStatus/$hwId" @{ target='Published'; __RequestVerificationToken=$tok2 }
$hwStatus = (Invoke-Sql "SELECT Status FROM Homeworks WHERE Id='$hwId'").Rows[0][0]
$results += "S4 publish => $($pub.StatusCode) status=$hwStatus (2=Published)"

# ============ سناریو ۸: مهلت تکلیف در تقویم منعکس می‌شود ============
$calEvent = (Invoke-Sql "SELECT COUNT(*) FROM SchoolCalendarEvents WHERE SourceId='$hwId' AND Source=1 AND IsDeleted=0").Rows[0][0]
$results += "S8 calendar deadline event => $calEvent"
$calPage = Invoke-WebRequest -Uri "$base/SchoolCalendar" -WebSession $pupil -UseBasicParsing
$results += "S8 calendar page (student) => $($calPage.StatusCode)"

# ============ سناریو ۵: دانش‌آموز تکلیف را تحویل می‌دهد ============
$hwList = Invoke-WebRequest -Uri "$base/StudentPortal/Homework" -WebSession $pupil -UseBasicParsing
$results += "S5 homework list => $($hwList.StatusCode) contains=$($hwList.Content -match 'دودمانی')"
$hwDet = Invoke-WebRequest -Uri "$base/StudentPortal/Homework/$hwId" -WebSession $pupil -UseBasicParsing
$tok3 = Get-Token $hwDet.Content
$sub = Post-Form $pupil "$base/StudentPortal/SubmitHomework/$hwId" @{ textAnswer='پاسخ من: ۲، ۳، ۵، ۶'; isDraft='false'; __RequestVerificationToken=$tok3 }
$subStatus = (Invoke-Sql "SELECT TOP 1 Status FROM HomeworkSubmissions WHERE HomeworkId='$hwId' ORDER BY CreatedAt").Rows[0][0]
$results += "S5 submit => $($sub.StatusCode) submissionStatus=$subStatus (2=Submitted)"

# ============ سناریو ۶: تصحیح و انتشار نمره ============
$subRow = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),StudentId) FROM HomeworkSubmissions WHERE HomeworkId='$hwId' ORDER BY CreatedAt").Rows[0]
$detT = Invoke-WebRequest -Uri "$base/Homework/Details/$hwId" -WebSession $teacher -UseBasicParsing
$tok4 = Get-Token $detT.Content
$grade = Post-Form $teacher "$base/Homework/Grade/$hwId" @{ studentId=$subRow[0]; score='18.5'; feedback='آفرین — پاسخ درست'; __RequestVerificationToken=$tok4 }
$pubRes = Post-Form $teacher "$base/Homework/PublishResults/$hwId" @{ publicFeedback='پاسخ‌ها خوب بود'; __RequestVerificationToken=$tok4 }
$pubStatus = (Invoke-Sql "SELECT TOP 1 Status FROM HomeworkSubmissions WHERE HomeworkId='$hwId' ORDER BY CreatedAt").Rows[0][0]
$results += "S6 grade+publish => $($grade.StatusCode)/$($pubRes.StatusCode) status=$pubStatus (7=PublishedResult)"

# ============ سناریو ۷: دانش‌آموز نمره و بازخورد را می‌بیند ============
$hwDet2 = Invoke-WebRequest -Uri "$base/StudentPortal/Homework/$hwId" -WebSession $pupil -UseBasicParsing
$seesScore = ($hwDet2.Content -match '18.5' -or $hwDet2.Content -match '18,5') -and ($hwDet2.Content -match 'آفرین')
$results += "S7 student sees grade+feedback => $($hwDet2.StatusCode) sees=$seesScore"
# ============ سناریو ۹ و ۱۰: کلاس مجازی با Mock Provider ============
$csPage = Invoke-WebRequest -Uri "$base/VirtualClass/CreateSession" -WebSession $teacher -UseBasicParsing
$tok5 = Get-Token $csPage.Content
$startLocal = (Get-Date).AddMinutes(5).ToString('yyyy-MM-ddTHH:mm')
$cs = Post-Form $teacher "$base/VirtualClass/CreateSession" @{ ClassroomId=$classroomId; Title='کلاس مجازی آزمون'; StartLocal=$startLocal; __RequestVerificationToken=$tok5 }
# redirect به فهرست Sessions است — شناسه از دیتابیس خوانده می‌شود (جدیدترین جلسه)
$sessId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM VirtualClassSessions WHERE IsDeleted=0 ORDER BY CreatedAt DESC").Rows[0][0]
$vcStatus0 = (Invoke-Sql "SELECT Status FROM VirtualClassSessions WHERE Id='$sessId'").Rows[0][0]
$results += "S9/10 create session => $($cs.StatusCode) status=$vcStatus0 (0=Scheduled)"

$studentJoinBefore = Invoke-WebRequest -Uri "$base/VirtualClass/Join/$sessId" -WebSession $pupil -UseBasicParsing
$blocked = $studentJoinBefore.Content -match 'در انتظار ورود معلم'
$results += "S9 student blocked before teacher => $($studentJoinBefore.StatusCode) waitingPage=$blocked"

$sessPage = Invoke-WebRequest -Uri "$base/VirtualClass/Sessions" -WebSession $teacher -UseBasicParsing
$tok6 = Get-Token $sessPage.Content
$tj = Post-Form $teacher "$base/VirtualClass/TeacherJoin/$sessId" @{ __RequestVerificationToken=$tok6 }
$vcStatus1 = (Invoke-Sql "SELECT Status FROM VirtualClassSessions WHERE Id='$sessId'").Rows[0][0]
$results += "S10 teacher join => $($tj.StatusCode) status=$vcStatus1 (3=Live)"

$studentJoinAfter = Invoke-WebRequest -Uri "$base/VirtualClass/Join/$sessId" -WebSession $pupil -UseBasicParsing
$canJoin = ($studentJoinAfter.Content -match 'mock\.local') -or ($studentJoinAfter.Content -match 'ورود شما توسط سرور تأیید')
$results += "S10 student join after teacher => $($studentJoinAfter.StatusCode) joinAvailable=$canJoin"
$attendCount = (Invoke-Sql "SELECT COUNT(*) FROM VirtualClassAttendances WHERE SessionId='$sessId'").Rows[0][0]
$results += "S10 attendance records => $attendCount (teacher+student=2)"

# ============ سناریو ۱۱ و ۱۲: والدین — فرزند مجاز / غیرمجاز ============
$childPage = Invoke-WebRequest -Uri "$base/ParentPortal/Child/$($parentChild.Id)" -WebSession $parent -UseBasicParsing
$results += "S11 parent sees own child => $($childPage.StatusCode)"
try {
    $null = Invoke-WebRequest -Uri "$base/ParentPortal/Child/$($otherStudent.Id)" -WebSession $parent -UseBasicParsing
    $results += "S12 parent blocked from other child => UNEXPECTED-200"
} catch {
    $results += "S12 parent blocked from other child => blocked"
}

# ---------- خروجی ----------
$md = @('# آزمون سبک Phase 3 — سناریوهای مأموریت', '', '| نتیجه |', '|---|')
foreach ($r in $results) { $md += "| $r |" }
[IO.File]::WriteAllLines('g:\\Project\\test\\artifacts\\phase3_smoke.md', $md, (New-Object Text.UTF8Encoding $true))
$results | ForEach-Object { Write-Output $_ }
Write-Output 'PHASE3 SMOKE DONE'