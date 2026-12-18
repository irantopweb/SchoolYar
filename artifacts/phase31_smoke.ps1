# Phase 3.1 smoke — سناریوهای پذیرش (§11) + رفع مغایرت‌های ارزیاب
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

$png1x1 = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==')
$pngDataUrl = 'data:image/png;base64,' + [Convert]::ToBase64String($png1x1)

# ---------- دادهٔ مرجع ----------
$yearId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM AcademicYears WHERE IsDeleted=0 ORDER BY IsCurrent DESC, StartJalaliYear DESC").Rows[0][0]
$clsRow = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),c.Id) AS Id, CONVERT(varchar(36),c2.Id) AS Id2 FROM Classrooms c LEFT JOIN Classrooms c2 ON c2.Id<>c.Id AND c2.AcademicYearId=c.AcademicYearId AND c2.IsDeleted=0 WHERE c.IsDeleted=0 AND c.AcademicYearId='$yearId' ORDER BY c.Id").Rows[0]
$classroomId = $clsRow[0]
$otherClassroomId = if ($clsRow[1] -ne [DBNull]::Value) { $clsRow[1] } else { $classroomId }
$teacherStaffId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM StaffMembers WHERE IsDeleted=0 AND UserId=(SELECT Id FROM AspNetUsers WHERE UserName='teacher1')").Rows[0][0]
$subjectId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM Subjects WHERE IsDeleted=0 AND IsActive=1 ORDER BY Name").Rows[0][0]
$parentChild = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),l.StudentId) AS Id FROM StudentGuardians l JOIN Guardians g ON g.Id=l.GuardianId JOIN AspNetUsers u ON u.UserName='parent01' AND g.UserId=u.Id WHERE l.IsDeleted=0").Rows[0]
Write-Output "REF: year=$yearId class=$classroomId other=$otherClassroomId teacher=$teacherStaffId"

# ---------- ورود ----------
$admin = Login 'schooladmin' 'Demo@12345'
$teacher = Login 'teacher1' 'Demo@12345'
$pupil = Login 'student01' 'Demo@12345'
$parent = Login 'parent01' 'Demo@12345'
Write-Output 'LOGINS OK'

# ============ S11/S1: فرم ثبت + ثبت دانش‌آموز دارای تصویر ============
$createForm = Invoke-WebRequest -Uri "$base/Students/Create" -WebSession $admin -UseBasicParsing
$widgetOk = $createForm.Content -match 'data-pw-drop' -and $createForm.Content -match 'PhotoDataUrl'
$results += "S11 create form has photo widget => $($createForm.StatusCode) widget=$widgetOk"
$tok = Get-Token $createForm.Content
$fileNumber = 'T3' + (Get-Date).ToString('HHmmss')
$newStudent = Post-Form $admin "$base/Students/Create" @{
    FileNumber=$fileNumber; FirstName='دودمانی'; LastName='فاز31'; Gender='0'; BirthDateJalali='1390/01/01';
    Status='Active'; AcademicYearId=$yearId; ClassroomId=$classroomId; EnrollmentDateJalali=(Get-Date).ToString('yyyy/MM/dd');
    FatherName='پدر آزمون'; Mobile='09120000099'; PhotoDataUrl=$pngDataUrl; __RequestVerificationToken=$tok }
$newIdRow = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id), PhotoPath FROM Students WHERE FileNumber='$fileNumber'").Rows[0]
$newStudentId = $newIdRow[0]
$photoPath1 = $newIdRow[1]
$results += "S1 create student with photo => $($newStudent.StatusCode) photoPath=$photoPath1"

# ============ S2: ویرایش و تعویض تصویر ============
$editForm = Invoke-WebRequest -Uri "$base/Students/Edit/$newStudentId" -WebSession $admin -UseBasicParsing
$tok2 = Get-Token $editForm.Content
$png2 = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==')
$edit = Post-Form $admin "$base/Students/Edit/$newStudentId" @{
    Id=$newStudentId; FileNumber=$fileNumber; FirstName='دودمانی'; LastName='فاز31'; Gender='0'; BirthDateJalali='1390/01/01';
    Status='Active'; AcademicYearId=$yearId; ClassroomId=$classroomId; FatherName='پدر آزمون'; Mobile='09120000099';
    PhotoDataUrl='data:image/png;base64,' + [Convert]::ToBase64String($png2); __RequestVerificationToken=$tok2 }
$photoPath2 = (Invoke-Sql "SELECT PhotoPath FROM Students WHERE Id='$newStudentId'").Rows[0][0]
$results += "S2 photo replaced => $($edit.StatusCode) changed=$($photoPath2 -ne $photoPath1)"
# ============ S3: پروندهٔ جامع + تب‌ها ============
$details = Invoke-WebRequest -Uri "$base/Students/Details/$newStudentId" -WebSession $admin -UseBasicParsing
$hasTabs = $details.Content -match 'profileTabs' -and $details.Content -match 'loadTab'
$results += "S3 student360 details => $($details.StatusCode) tabs=$hasTabs"
$tabGrades = Invoke-WebRequest -Uri "$base/Students/TabContent/$newStudentId/grades" -WebSession $admin -UseBasicParsing
$tabGuardians = Invoke-WebRequest -Uri "$base/Students/TabContent/$newStudentId/guardians" -WebSession $admin -UseBasicParsing
$tabEnroll = Invoke-WebRequest -Uri "$base/Students/TabContent/$newStudentId/enrollment" -WebSession $admin -UseBasicParsing
$results += "S3 tabs (grades/guardians/enrollment) => $($tabGrades.StatusCode)/$($tabGuardians.StatusCode)/$($tabEnroll.StatusCode)"

# ============ S4: دانلود PDFها از UI ============
foreach ($a in @('StudentProfilePdf','StudentSummaryPdf','EnrollmentFormPdf','CertificatePdf','StudentCardPdf','AttendanceReportPdf')) {
    $r = Invoke-WebRequest -Uri "$base/Reports/$a/$newStudentId" -WebSession $admin -UseBasicParsing
    $isPdf = $r.Content[0] -eq '%' -and $r.Content[3] -eq 'F'
    $results += "S4 $a => $($r.StatusCode) bytes=$($r.Content.Length) pdf=$isPdf"
}
$roster = Invoke-WebRequest -Uri "$base/Reports/ClassRosterPdf/$classroomId" -WebSession $admin -UseBasicParsing
$results += "S4 ClassRosterPdf => $($roster.StatusCode) bytes=$($roster.Content.Length)"
$reportsPage = Invoke-WebRequest -Uri "$base/Reports" -WebSession $admin -UseBasicParsing
# ============ S5: تقویم — مهلت تکلیف برای مدیر قابل مشاهده (رفع باگ audience) ============
$calList = Invoke-WebRequest -Uri "$base/SchoolCalendar/List?days=30" -WebSession $admin -UseBasicParsing
$hasHwEvent = $calList.Content -match 'مهلت تحویل'
$results += "S5 calendar shows homework deadline (admin) => $($calList.StatusCode) event=$hasHwEvent"
$calWeek = Invoke-WebRequest -Uri "$base/SchoolCalendar/Week" -WebSession $admin -UseBasicParsing
$results += "S5 calendar week view => $($calWeek.StatusCode)"
$calStudent = Invoke-WebRequest -Uri "$base/SchoolCalendar/List?days=30" -WebSession $pupil -UseBasicParsing
$results += "S5 calendar (student) => $($calStudent.StatusCode) (دانش‌آموز فقط مخاطبان خودش)"

# ============ S6/S7: کلاس مجازی — الزام معلم/درس + کنترل تداخل + تقویم ============
# پایان جلسات قدیمی رهاشده در همین کلاس (تست تداخل بعدی)
$oldSessions = (Invoke-Sql "SELECT CONVERT(varchar(36),Id) FROM VirtualClassSessions WHERE IsDeleted=0 AND ClassroomId='$classroomId' AND Status IN (0,1,3)").Rows
foreach ($oldId in $oldSessions) {
    try { $null = Post-Form $teacher "$base/VirtualClass/EndSession/$oldId" @{ __RequestVerificationToken=(Get-Token (Invoke-WebRequest -Uri "$base/VirtualClass/Sessions" -WebSession $teacher -UseBasicParsing).Content) } } catch { }
}
$csPage = Invoke-WebRequest -Uri "$base/VirtualClass/CreateSession" -WebSession $teacher -UseBasicParsing
$tok3 = Get-Token $csPage.Content
$startLocal = (Get-Date).AddMinutes(10).ToString('yyyy-MM-ddTHH:mm')
$endLocal = (Get-Date).AddMinutes(70).ToString('yyyy-MM-ddTHH:mm')
$cs = Post-Form $teacher "$base/VirtualClass/CreateSession" @{
    ClassroomId=$classroomId; SubjectId=$subjectId; TeacherStaffId=$teacherStaffId; Title='کلاس مجازی Phase31';
    StartLocal=$startLocal; EndLocal=$endLocal; __RequestVerificationToken=$tok3 }
$sessId = (Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) FROM VirtualClassSessions WHERE IsDeleted=0 ORDER BY CreatedAt DESC").Rows[0][0]
$results += "S6 create session (teacher+subject required) => $($cs.StatusCode) id=$sessId"
# تداخل: جلسهٔ هم‌پوشان در همین کلاس باید رد شود
$tok4 = Get-Token (Invoke-WebRequest -Uri "$base/VirtualClass/CreateSession" -WebSession $teacher -UseBasicParsing).Content
$conflict = Post-Form $teacher "$base/VirtualClass/CreateSession" @{
    ClassroomId=$classroomId; SubjectId=$subjectId; TeacherStaffId=$teacherStaffId; Title='جلسهٔ متداخل';
    StartLocal=$startLocal; EndLocal=$endLocal; __RequestVerificationToken=$tok4 }
$conflictBlocked = $conflict.Content -match 'هم‌پوشان'
$results += "S7 conflict blocked => $($conflict.StatusCode) blocked=$conflictBlocked"
# رویداد جلسه در تقویم (مدیر)
$calList2 = Invoke-WebRequest -Uri "$base/SchoolCalendar/List?days=30" -WebSession $admin -UseBasicParsing
$results += "S6 virtual session in calendar => $($calList2.Content -match 'کلاس مجازی')"

# ============ S8/S9/S10: پنل‌ها ============
$teacherPanel = Invoke-WebRequest -Uri "$base/Portal/Dashboard" -WebSession $teacher -UseBasicParsing
$results += "S8 teacher panel => $($teacherPanel.StatusCode) sections=$($teacherPanel.Content -match 'کلاس‌های امروز')"
$studentPanel = Invoke-WebRequest -Uri "$base/StudentPortal/Dashboard" -WebSession $pupil -UseBasicParsing
$results += "S9 student panel => $($studentPanel.StatusCode) grades=$($studentPanel.Content -match 'آخرین نمرات') virtual=$($studentPanel.Content -match 'کلاس‌های مجازی من')"
$studentHw = Invoke-WebRequest -Uri "$base/StudentPortal/Homework" -WebSession $pupil -UseBasicParsing
$results += "S9 student homework list => $($studentHw.StatusCode)"
$parentPanel = Invoke-WebRequest -Uri "$base/ParentPortal" -WebSession $parent -UseBasicParsing
$parentChild = Invoke-WebRequest -Uri "$base/ParentPortal/Child/$($parentChild.Id)" -WebSession $parent -UseBasicParsing
$results += "S10 parent panel => $($parentPanel.StatusCode) child => $($parentChild.StatusCode) hw=$($parentChild.Content -match 'تکالیف فرزند') events=$($parentChild.Content -match 'رویدادهای ۱۴ روز')"

# ---------- خروجی ----------
$md = @('# آزمون سبک Phase 3.1 — سناریوهای پذیرش', '', '| نتیجه |', '|---|')
foreach ($r in $results) { $md += "| $r |" }
[IO.File]::WriteAllLines('g:\\Project\\test\\artifacts\\phase31_smoke.md', $md, (New-Object Text.UTF8Encoding $true))
$results | ForEach-Object { Write-Output $_ }
Write-Output 'PHASE31 SMOKE DONE'
$results += "S4 reports page picker => $($reportsPage.StatusCode) picker=$($reportsPage.Content -match 'reportStudent')"