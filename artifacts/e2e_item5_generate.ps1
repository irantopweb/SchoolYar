# e2e_item5_generate.ps1 -- Phase 2.1 item 5: enqueue 3 new draft plans (profiles A/B/C)
# with the current school policies, wait for the background worker, report terminal states.
# The currently published plan is NOT touched (generation only creates Draft/Generated rows).
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$base = 'http://localhost:5088'
$yearId = 'bbc35ff0-f4fa-4e30-9443-9072a0319398'

# 1) login
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
$t = ($login.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value
$body = @{ UserName = 'schooladmin'; Password = 'Demo@12345'; __RequestVerificationToken = $t }
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body $body -WebSession $s -UseBasicParsing -MaximumRedirection 5
Write-Output 'LOGIN OK'

# 2) get fresh token from Planning page
$pl = Invoke-WebRequest -Uri "$base/Planning?yearId=$yearId" -WebSession $s -UseBasicParsing
$t2 = ([regex]::Match($pl.Content, '__RequestVerificationToken[^>]*value="([^"]+)"')).Groups[1].Value
if (-not $t2) { $t2 = ([regex]::Match($pl.Content, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"')).Groups[1].Value }
if (-not $t2) { throw 'no antiforgery token found on Planning page' }
Write-Output 'TOKEN OK'

# 3) POST Generate
$gen = Invoke-WebRequest -Uri "$base/Planning/Generate" -Method POST -Body @{ yearId = $yearId; __RequestVerificationToken = $t2 } -WebSession $s -UseBasicParsing -MaximumRedirection 5
Write-Output ('GENERATE -> HTTP ' + $gen.StatusCode + ' url=' + $gen.BaseResponse.ResponseUri.AbsolutePath)

# 4) poll DB until the newest group's 3 plans reach terminal states (3=Generated,4=Failed,5=Cancelled)
$q = "SET NOCOUNT ON; SELECT TOP 1 GroupId FROM TimetablePlans WHERE IsDeleted=0 ORDER BY CreatedAt DESC;"
$gid = (sqlcmd -S . -d SchoolYar_Dev -Q $q -y 0 -W | Where-Object { $_ -match '^[0-9a-fA-F-]{36}$' } | Select-Object -First 1)
Write-Output ("GROUP: " + $gid)
for ($i = 0; $i -lt 40; $i++) {
    Start-Sleep -Seconds 15
    $q2 = "SET NOCOUNT ON; SELECT CAST(Status AS varchar) + '|' + Title FROM TimetablePlans WHERE GroupId='$gid' AND IsDeleted=0;"
    $rows = sqlcmd -S . -d SchoolYar_Dev -Q $q2 -y 0
    $statuses = @()
    foreach ($r in $rows) { if ($r -match '^(\d)\|(.+)$') { $statuses += $Matches[1] } }
    $pending = @($statuses | Where-Object { $_ -notin @('3','4','5') })
    Write-Output ("POLL {0}: statuses=[{1}]" -f $i, ($statuses -join ','))
    if ($statuses.Count -eq 0) { Write-Output 'no plans yet?'; continue }
    if ($pending.Count -eq 0) { Write-Output 'ALL TERMINAL'; break }
}
$q3 = "SET NOCOUNT ON; SELECT Title, Status, ObjectiveValue, SolveDurationSeconds, FailureReasonFa FROM TimetablePlans WHERE GroupId='$gid' AND IsDeleted=0;"
sqlcmd -S . -d SchoolYar_Dev -Q $q3 -y 0 -s '|'