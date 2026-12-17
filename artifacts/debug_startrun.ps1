$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5088'
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
function Get-Token { param($html) [regex]::Match($html, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value }
$login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
$t = Get-Token $login.Content
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body @{ UserName='schooladmin'; Password='Demo@12345'; __RequestVerificationToken=$t } -WebSession $s -UseBasicParsing -MaximumRedirection 5
$idx = Invoke-WebRequest -Uri "$base/Emergency" -WebSession $s -UseBasicParsing
$evIds = [regex]::Matches($idx.Content, 'name="eventIds" value="([0-9a-f\-]+)"') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
Write-Output ("EVENTS=" + ($evIds -join ','))
$yearId = [regex]::Match($idx.Content, 'name="yearId" value="([0-9a-f\-]+)"').Groups[1].Value
$tok = Get-Token $idx.Content
$sr = Invoke-WebRequest -Uri "$base/Emergency/StartReschedule" -Method POST -Body @{ yearId=$yearId; eventIds=@($evIds)[0]; __RequestVerificationToken=$tok } -WebSession $s -UseBasicParsing -MaximumRedirection 5
Write-Output ("FINAL URL=" + $sr.BaseResponse.ResponseUri.AbsoluteUri)
$m = [regex]::Match($sr.Content, 'alert[^>]*>([\s\S]{0,300}?)</div>')
if ($m.Success) { Write-Output ("ALERT: " + ($m.Groups[1].Value -replace '<[^>]+>','' ).Trim()) }
$sr.Content | Out-File 'g:\Project\test\artifacts\after_startrun.html' -Encoding utf8