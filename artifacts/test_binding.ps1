$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5088'
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
function Get-Token { param($html) [regex]::Match($html, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value }
$login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
$t = Get-Token $login.Content
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body @{ UserName='schooladmin'; Password='Demo@12345'; __RequestVerificationToken=$t } -WebSession $s -UseBasicParsing -MaximumRedirection 5
$ne = Invoke-WebRequest -Uri "$base/Emergency/NewEvent" -WebSession $s -UseBasicParsing
$yearId = [regex]::Match($ne.Content, 'name="YearId" value="([^"]+)"').Groups[1].Value
$selMatch = [regex]::Match($ne.Content, '(?s)<select[^>]*name="TeacherIds".*?</select>')
$teacherId = [regex]::Match($selMatch.Value, '<option[^>]*value="([0-9a-f\-]{36})"').Groups[1].Value
Write-Output ("YEAR=" + $yearId + " TEACHER=" + $teacherId)
$tok = Get-Token $ne.Content
# حالت الف: آرایه‌ای
$body1 = @{ YearId=$yearId; Type='TeacherAbsence'; StartDate=(Get-Date).ToString('yyyy-MM-dd'); EndDate=(Get-Date).AddDays(1).ToString('yyyy-MM-dd'); ReasonFa='تست باندینگ الف'; Priority='Normal'; TeacherIds=@($teacherId); __RequestVerificationToken=$tok }
$r1 = Invoke-WebRequest -Uri "$base/Emergency/CreateEvent" -Method POST -Body $body1 -WebSession $s -UseBasicParsing -MaximumRedirection 5
Write-Output 'POST1 done'
# حالت ب: رشته‌ای
$body2 = @{ YearId=$yearId; Type='TeacherAbsence'; StartDate=(Get-Date).ToString('yyyy-MM-dd'); EndDate=(Get-Date).AddDays(1).ToString('yyyy-MM-dd'); ReasonFa='تست باندینگ ب'; Priority='Normal'; TeacherIds=$teacherId; __RequestVerificationToken=$tok }
$r2 = Invoke-WebRequest -Uri "$base/Emergency/CreateEvent" -Method POST -Body $body2 -WebSession $s -UseBasicParsing -MaximumRedirection 5
Write-Output 'POST2 done'