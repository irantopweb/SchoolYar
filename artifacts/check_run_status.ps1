$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5088'
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
$t = ($login.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value
$body = @{ UserName = 'schooladmin'; Password = 'Demo@12345'; __RequestVerificationToken = $t }
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body $body -WebSession $s -UseBasicParsing -MaximumRedirection 5
$runId = '4a5fb9d5-860c-4427-bd5f-c77c3bbb1e43'
$prog = Invoke-WebRequest -Uri "$base/Emergency/RunProgress/$runId" -WebSession $s -UseBasicParsing
Write-Output ('PROGRESS: ' + $prog.Content)
$rd = Invoke-WebRequest -Uri "$base/Emergency/RunDetails?runId=$runId" -WebSession $s -UseBasicParsing
$rd.Content | Out-File 'g:\Project\test\artifacts\run_details_now.html' -Encoding utf8
$hasScenarioForm = $rd.Content -match 'name="scenarioFa"'
Write-Output ('RUNDETAILS len=' + $rd.Content.Length + ' scenarioForm=' + $hasScenarioForm)