# e2e_item6_scenarios.ps1 -- Phase 2.1 item 6: nine emergency rescheduling scenarios.
# Runs against the dev app on :5088 and the dev DB; collects real metrics per scenario.
# DB access uses SqlClient (Unicode-safe). Outputs: item6_scenarios.json + item6_scenarios.md
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$base = 'http://localhost:5088'
$yearId = 'bbc35ff0-f4fa-4e30-9443-9072a0319398'
$schoolId = 'dbbebb05-1417-4fd0-a368-b8f9d89ba284'
$connStr = 'Server=.;Database=SchoolYar_Dev;Trusted_Connection=True;TrustServerCertificate=True'
$today = (Get-Date).ToString('yyyy-MM-dd')
$todayEnd = (Get-Date).AddDays(7).ToString('yyyy-MM-dd')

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

# PS 5.1 hashtable body does not bind array form fields reliably; encode manually
# with repeated keys + UTF-8 percent-encoding (also guarantees correct Persian text).
function Encode-Form($fields) {
    $parts = @()
    foreach ($k in $fields.Keys) {
        $v = $fields[$k]
        if ($null -eq $v) { continue }
        if ($v -is [array]) {
            foreach ($item in $v) { $parts += [Uri]::EscapeDataString([string]$k) + '=' + [Uri]::EscapeDataString([string]$item) }
        } else {
            $parts += [Uri]::EscapeDataString([string]$k) + '=' + [Uri]::EscapeDataString([string]$v)
        }
    }
    return $parts -join '&'
}

# 1) login
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
$t = ($login.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body @{ UserName = 'schooladmin'; Password = 'Demo@12345'; __RequestVerificationToken = $t } -WebSession $s -UseBasicParsing -MaximumRedirection 5
Write-Output 'LOGIN OK'

# 2) reference data
$teacherRows = (Invoke-Sql "SELECT CONVERT(varchar(36),Id) AS Id, FirstName + ' ' + LastName AS Name FROM StaffMembers WHERE IsDeleted=0 AND IsActive=1 AND Position=0 ORDER BY FirstName").Rows
$classRows = (Invoke-Sql "SELECT CONVERT(varchar(36),Id) AS Id, Name FROM Classrooms WHERE IsDeleted=0 AND IsActive=1 AND AcademicYearId='$yearId' ORDER BY GradeLevel, Name").Rows
$teachers = @(); foreach ($r in $teacherRows) { $teachers += [pscustomobject]@{ Id = $r.Id; Name = $r.Name } }
$classrooms = @(); foreach ($r in $classRows) { $classrooms += [pscustomobject]@{ Id = $r.Id; Name = $r.Name } }
Write-Output ("REF: teachers={0} classrooms={1}" -f $teachers.Count, $classrooms.Count)
if ($teachers.Count -lt 5) { throw 'not enough teachers' }
if ($classrooms.Count -lt 2) { throw 'not enough classrooms' }

# 3) base schedule fingerprint (for publish/restore verification)
function Get-Fingerprint {
    $dt = Invoke-Sql "SELECT COUNT(*) AS C, ISNULL(SUM(CONVERT(bigint, CHECKSUM(CONCAT(CONVERT(varchar(36),ClassroomId),'|',CONVERT(varchar(36),SubjectId),'|',ISNULL(CONVERT(varchar(36),TeacherStaffId),''),'|',DayOfWeek,'|',PeriodIndex)))), 0) AS H FROM ScheduleSlots WHERE IsDeleted=0 AND SchoolId='$schoolId'"
    return [pscustomobject]@{ Count = [int]$dt.Rows[0].C; Hash = [long]$dt.Rows[0].H }
}
# 4) scenario building blocks
function New-Event([int]$type, [string]$reason, [string[]]$teacherIds, [string[]]$classroomIds, [string]$spaceType, [string]$startDate, [string]$endDate, [int]$periodFrom, [int]$periodTo) {
    $page = Invoke-WebRequest -Uri "$base/Emergency/NewEvent?yearId=$yearId" -WebSession $s -UseBasicParsing
    $tok = Get-Token $page.Content
    $body = @{ YearId = $yearId; Type = $type; StartDate = $startDate; Priority = 1; ReasonFa = $reason; __RequestVerificationToken = $tok }
    if ($endDate) { $body['EndDate'] = $endDate }
    if ($teacherIds -and $teacherIds.Count -gt 0) { $body['TeacherIds'] = $teacherIds }
    if ($classroomIds -and $classroomIds.Count -gt 0) { $body['ClassroomIds'] = $classroomIds }
    if ($spaceType) { $body['SpaceType'] = $spaceType }
    if ($periodFrom) { $body['PeriodFrom'] = $periodFrom }
    if ($periodTo) { $body['PeriodTo'] = $periodTo }
    $null = Invoke-WebRequest -Uri "$base/Emergency/CreateEvent" -Method POST -Body (Encode-Form $body) -ContentType 'application/x-www-form-urlencoded' -WebSession $s -UseBasicParsing -MaximumRedirection 5
    $dt = Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) AS Id FROM SchoolEvents WHERE IsDeleted=0 AND SchoolId='$schoolId' ORDER BY CreatedAt DESC"
    if ($dt.Rows.Count -eq 0) { throw 'event not created' }
    return $dt.Rows[0].Id
}

function Start-Run([string[]]$eventIds) {
    $page = Invoke-WebRequest -Uri "$base/Emergency?yearId=$yearId" -WebSession $s -UseBasicParsing
    $tok = Get-Token $page.Content
    $body = @{ yearId = $yearId; __RequestVerificationToken = $tok }
    foreach ($eid in $eventIds) { if ($body.ContainsKey('eventIds')) { $body['eventIds'] += $eid } else { $body['eventIds'] = @($eid) } }
    $null = Invoke-WebRequest -Uri "$base/Emergency/StartReschedule" -Method POST -Body (Encode-Form $body) -ContentType 'application/x-www-form-urlencoded' -WebSession $s -UseBasicParsing -MaximumRedirection 5
    $dt = Invoke-Sql "SELECT TOP 1 CONVERT(varchar(36),Id) AS Id, Status FROM RescheduleRuns WHERE IsDeleted=0 AND SchoolId='$schoolId' ORDER BY CreatedAt DESC"
    if ($dt.Rows.Count -eq 0) { throw 'run not created' }
    $st = [int]$dt.Rows[0].Status
    if ($st -notin 0, 1) { throw "StartReschedule did not create a new run (latest status=$st; probably active-run guard or validation error)" }
    return $dt.Rows[0].Id
}

function Wait-Run([string]$runId) {
    for ($i = 0; $i -lt 80; $i++) {
        Start-Sleep -Seconds 15
        $dt = Invoke-Sql "SELECT Status, FailureReasonFa, ScenariosJson, ValidUntil FROM RescheduleRuns WHERE Id='$runId'"
        $st = [int]$dt.Rows[0].Status
        if ($st -in 2, 3, 4, 6, 7) { return $dt.Rows[0] }
        Write-Output ("  ...run {0} status={1} (poll {2})" -f $runId.Substring(0, 8), $st, $i)
    }
    throw "run $runId timed out"
}

function Get-RunMetrics([string]$runId, $row) {
    $metrics = [pscustomobject]@{
        runId = $runId
        status = [int]$row.Status
        failureReasonFa = $row.FailureReasonFa
        validUntil = $row.ValidUntil
        scenarios = @()
    }
    if ([string]::IsNullOrWhiteSpace($row.ScenariosJson)) { return $metrics }
    $list = $row.ScenariosJson | ConvertFrom-Json
    foreach ($sc in $list) {
        $k = $sc.Kpis
        $metrics.scenarios += [pscustomobject]@{
            nameFa = $sc.NameFa
            hasValidSolution = $sc.HasValidSolution
            auditDiff = $sc.AuditDiff
            auditWithinTolerance = $sc.AuditWithinTolerance
            validationViolations = $sc.ValidationViolations
            validationMessages = $sc.ValidationMessages
            uncoveredCount = ($sc.Uncovered | Measure-Object -Property UncoveredCount -Sum).Sum
            kpi_totalSlots = $k.TotalSlots
            kpi_requiredSlots = $k.RequiredSlots
            kpi_uncoveredSlots = $k.UncoveredSlots
            kpi_coveragePercent = $k.CoveragePercent
            kpi_conflicts = $k.Conflicts
            kpi_teacherIdleGaps = $k.TeacherIdleGaps
            kpi_studentIdleGaps = $k.StudentIdleGaps
            kpi_overtimePeriods = $k.OvertimePeriods
            kpi_estimatedCost = $k.EstimatedCost
            kpi_maxTeacherLoad = $k.MaxTeacherLoad
            kpi_teacherReplacements = $k.TeacherReplacements
            kpi_movedClassrooms = $k.MovedClassrooms
            kpi_affectedStudentsUnique = $k.AffectedStudentsUnique
            kpi_retentionPercent = $k.RetentionPercent
            kpi_changedSlots = $k.ChangedSlots
            kpi_solveSeconds = $k.SolveSeconds
            kpi_firstSolutionSeconds = $k.FirstSolutionSeconds
        }
    }
    return $metrics
}

function Publish-Scenario([string]$runId, [string]$scenarioFa, [datetime]$validUntilUtc) {
    $page = Invoke-WebRequest -Uri "$base/Emergency/RunDetails?runId=$runId" -WebSession $s -UseBasicParsing
    $tok = Get-Token $page.Content
    $body = @{ runId = $runId; scenarioFa = $scenarioFa; validUntilUtc = $validUntilUtc.ToString('yyyy-MM-dd HH:mm:ss'); acknowledgeUncovered = 'true'; __RequestVerificationToken = $tok }
    $null = Invoke-WebRequest -Uri "$base/Emergency/PublishScenario" -Method POST -Body (Encode-Form $body) -ContentType 'application/x-www-form-urlencoded' -WebSession $s -UseBasicParsing -MaximumRedirection 5
}

function Restore-Base([string]$runId) {
    $page = Invoke-WebRequest -Uri "$base/Emergency?yearId=$yearId" -WebSession $s -UseBasicParsing
    $tok = Get-Token $page.Content
    $null = Invoke-WebRequest -Uri "$base/Emergency/RestoreBase" -Method POST -Body @{ runId = $runId; __RequestVerificationToken = $tok } -WebSession $s -UseBasicParsing -MaximumRedirection 5
}

function Get-RunStatus([string]$runId) {
    $dt = Invoke-Sql "SELECT Status FROM RescheduleRuns WHERE Id='$runId'"
    return [int]$dt.Rows[0].Status
}

$allResults = @()
Write-Output 'HELPERS READY'

# 5) scenarios S1..S7
$baseFp = Get-Fingerprint
Write-Output ("BASE FINGERPRINT: count={0} hash={1}" -f $baseFp.Count, $baseFp.Hash)
$t1 = $teachers[0].Id; $t2 = $teachers[1].Id; $t3 = $teachers[2].Id
$t4 = $teachers[3].Id; $t5 = $teachers[4].Id
$c1 = $classrooms[0].Id; $c2 = $classrooms[1].Id

Write-Output 'S1: teacher absence (single)'
$ev = New-Event 0 'سناریو ۱ — غیبت یک معلم (آزمون Phase 2.1)' @($t1) $null $null $today $todayEnd $null $null
$run = Start-Run @($ev)
$row = Wait-Run $run
$allResults += @{ scenario = 'S1 — غیبت یک معلم'; metrics = (Get-RunMetrics $run $row); extra = @{} }
Write-Output ("S1 done: status={0}" -f $row.Status)

Write-Output 'S2: three teachers absent simultaneously'
$ev = New-Event 0 'سناریو ۲ — غیبت هم‌زمان سه معلم (آزمون Phase 2.1)' @($t1, $t2, $t3) $null $null $today $todayEnd $null $null
$run = Start-Run @($ev)
$row = Wait-Run $run
$allResults += @{ scenario = 'S2 — غیبت هم‌زمان سه معلم'; metrics = (Get-RunMetrics $run $row); extra = @{} }
Write-Output ("S2 done: status={0}" -f $row.Status)

Write-Output 'S3: teacher early leave mid-day (periods 4-6)'
$ev = New-Event 2 'سناریو ۳ — خروج معلم در میانه روز، از زنگ ۴ (آزمون Phase 2.1)' @($t1) $null $null $today $null 4 6
$run = Start-Run @($ev)
$row = Wait-Run $run
$allResults += @{ scenario = 'S3 — خروج معلم در میانه روز'; metrics = (Get-RunMetrics $run $row); extra = @{} }
Write-Output ("S3 done: status={0}" -f $row.Status)

Write-Output 'S4: laboratory closure'
$ev = New-Event 5 'سناریو ۴ — تعطیلی آزمایشگاه (آزمون Phase 2.1)' $null $null '1' $today $todayEnd $null $null
$run = Start-Run @($ev)
$row = Wait-Run $run
$allResults += @{ scenario = 'S4 — تعطیلی آزمایشگاه'; metrics = (Get-RunMetrics $run $row); extra = @{} }
Write-Output ("S4 done: status={0}" -f $row.Status)

Write-Output 'S5: sports hall closure'
$ev = New-Event 5 'سناریو ۵ — تعطیلی سالن ورزش (آزمون Phase 2.1)' $null $null '3' $today $todayEnd $null $null
$run = Start-Run @($ev)
$row = Wait-Run $run
$allResults += @{ scenario = 'S5 — تعطیلی سالن ورزش'; metrics = (Get-RunMetrics $run $row); extra = @{} }
Write-Output ("S5 done: status={0}" -f $row.Status)

Write-Output 'S6: classroom closure'
$ev = New-Event 3 'سناریو ۶ — تعطیلی یک کلاس فیزیکی (آزمون Phase 2.1)' $null @($c1) $null $today $todayEnd $null $null
$run = Start-Run @($ev)
$row = Wait-Run $run
$allResults += @{ scenario = 'S6 — تعطیلی یک کلاس فیزیکی'; metrics = (Get-RunMetrics $run $row); extra = @{} }
Write-Output ("S6 done: status={0}" -f $row.Status)

Write-Output 'S7: combined multiple events'
$ev1 = New-Event 0 'سناریو ۷ الف — غیبت دو معلم (ترکیبی)' @($t1, $t2) $null $null $today $todayEnd $null $null
$ev2 = New-Event 5 'سناریو ۷ ب — تعطیلی آزمایشگاه (ترکیبی)' $null $null '1' $today $todayEnd $null $null
$ev3 = New-Event 3 'سناریو ۷ ج — تعطیلی کلاس (ترکیبی)' $null @($c2) $null $today $todayEnd $null $null
$run = Start-Run @($ev1, $ev2, $ev3)
$row = Wait-Run $run
$allResults += @{ scenario = 'S7 — ترکیب چند رخداد هم‌زمان'; metrics = (Get-RunMetrics $run $row); extra = @{} }
Write-Output ("S7 done: status={0}" -f $row.Status)
Write-Output 'S1-S7 COMPLETE'

# S8: publish + manual restore to base
Write-Output 'S8: publish scenario + restore to base'
$ev = New-Event 0 'سناریو ۸ — بازگشت به برنامهٔ پایه (آزمون Phase 2.1)' @($t4) $null $null $today $todayEnd $null $null
$run = Start-Run @($ev)
$row = Wait-Run $run
$m = Get-RunMetrics $run $row
if ([int]$row.Status -eq 2) {
    $scen = ($row.ScenariosJson | ConvertFrom-Json)[0].NameFa
    Publish-Scenario $run $scen ((Get-Date).ToUniversalTime().AddHours(24))
    Start-Sleep -Seconds 3
    $fpPublished = Get-Fingerprint
    $changed = ($fpPublished.Count -ne $baseFp.Count) -or ($fpPublished.Hash -ne $baseFp.Hash)
    Restore-Base $run
    Start-Sleep -Seconds 3
    $fpRestored = Get-Fingerprint
    $extra = @{
        publishedFingerprintChanged = $changed
        restoredFingerprintEqualsBase = ($fpRestored.Count -eq $baseFp.Count -and $fpRestored.Hash -eq $baseFp.Hash)
        statusAfterRestore = (Get-RunStatus $run)
    }
    Write-Output ("S8: changed={0} restoredEqualsBase={1} status={2}" -f $changed, $extra.restoredFingerprintEqualsBase, $extra.statusAfterRestore)
} else {
    $extra = @{ skipped = 'run not completed' }
    Write-Output ("S8 skipped: status={0}" -f $row.Status)
}
$allResults += @{ scenario = 'S8 — بازگشت به برنامهٔ پایه'; metrics = $m; extra = $extra }

# S9: publish with short validity + automatic restore by the expiry watcher
Write-Output 'S9: auto-restore after validity end'
$ev = New-Event 0 'سناریو ۹ — بازگشت خودکار پس از پایان اعتبار (آزمون Phase 2.1)' @($t5) $null $null $today $todayEnd $null $null
$run = Start-Run @($ev)
$row = Wait-Run $run
$m = Get-RunMetrics $run $row
if ([int]$row.Status -eq 2) {
    $scen = ($row.ScenariosJson | ConvertFrom-Json)[0].NameFa
    Publish-Scenario $run $scen ((Get-Date).ToUniversalTime().AddSeconds(60))
    $expired = $false
    for ($i = 0; $i -lt 14; $i++) {
        Start-Sleep -Seconds 15
        if ((Get-RunStatus $run) -eq 7) { $expired = $true; break }
    }
    $fpAfter = Get-Fingerprint
    $extra = @{
        autoExpired = $expired
        restoredFingerprintEqualsBase = ($fpAfter.Count -eq $baseFp.Count -and $fpAfter.Hash -eq $baseFp.Hash)
        statusAfter = (Get-RunStatus $run)
    }
    Write-Output ("S9: autoExpired={0} restoredEqualsBase={1} status={2}" -f $expired, $extra.restoredFingerprintEqualsBase, $extra.statusAfter)
} else {
    $extra = @{ skipped = 'run not completed' }
    Write-Output ("S9 skipped: status={0}" -f $row.Status)
}
$allResults += @{ scenario = 'S9 — بازگشت خودکار پس از پایان اعتبار'; metrics = $m; extra = $extra }

# 6) outputs
$statusFaMap = @{ 0 = 'در صف'; 1 = 'در حال حل'; 2 = 'تکمیل‌شده'; 3 = 'ناموفق'; 4 = 'لغوشده'; 5 = 'منتشرشده'; 6 = 'بازگشت به پایه'; 7 = 'پایان اعتبار' }
$json = $allResults | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText('g:\Project\test\artifacts\item6_scenarios.json', $json, (New-Object Text.UTF8Encoding $true))
Write-Output 'WROTE item6_scenarios.json'

$md = New-Object System.Collections.Generic.List[string]
$md.Add('# آزمون واقعی بازبرنامه‌ریزی اضطراری — Phase 2.1 بند ۶')
$md.Add('')
$md.Add('| سناریو | وضعیت ران | سناریو موتور | زنگ بدون پوشش | جایگزینی معلم | کلاس جابه‌شده | دانش‌آموز یکتا | حفظ٪ | هزینه | حل (ثانیه) | اولین جواب | Validator | Audit |')
$md.Add('|---|---|---|---|---|---|---|---|---|---|---|---|---|')
foreach ($r in $allResults) {
    $stFa = $statusFaMap[[int]$r.metrics.status]
    foreach ($sc in $r.metrics.scenarios) {
        $md.Add(('| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7:F1} | {8} | {9:F1} | {10} | نقض={11} | diff={12} |' -f `
            $r.scenario, $stFa, $sc.nameFa, $sc.uncoveredCount, $sc.kpi_teacherReplacements, $sc.kpi_movedClassrooms,
            $sc.kpi_affectedStudentsUnique, $sc.kpi_retentionPercent, $sc.kpi_estimatedCost, $sc.kpi_solveSeconds,
            $sc.kpi_firstSolutionSeconds, $sc.validationViolations, $sc.auditDiff))
    }
    if ($r.extra.Count -gt 0) {
        foreach ($kv in $r.extra.GetEnumerator()) { $md.Add(('> {0}: **{1}**' -f $r.scenario, ($kv.Key + '=' + $kv.Value))) }
    }
}
[IO.File]::WriteAllLines('g:\Project\test\artifacts\item6_scenarios.md', $md, (New-Object Text.UTF8Encoding $true))
Write-Output 'WROTE item6_scenarios.md'
Write-Output 'ALL SCENARIOS DONE'