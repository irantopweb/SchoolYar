$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5088'
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

function Get-Token([string]$html) {
    $m = [regex]::Match($html, '__RequestVerificationToken"[^>]*value="([^"]+)"')
    if (-not $m.Success) { throw 'antiforgery token not found' }
    return $m.Groups[1].Value
}

# 0. health
$health = Invoke-RestMethod -Uri "$base/healthz"
Write-Output "HEALTH: $($health.status)"

# 1. login as schooladmin
$loginPage = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $session -UseBasicParsing
$token = Get-Token $loginPage.Content
$body = @{ UserName = 'schooladmin'; Password = 'Demo@12345'; RememberMe = 'false'; returnUrl = ''; __RequestVerificationToken = $token }
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method Post -Body $body -WebSession $session -UseBasicParsing
Write-Output 'LOGIN: done'

# 2. planning center
$planning = Invoke-WebRequest -Uri "$base/Planning" -WebSession $session -UseBasicParsing
if ($planning.StatusCode -ne 200) { throw "Planning Index: $($planning.StatusCode)" }
Write-Output 'PLANNING-INDEX: 200'
$yearMatch = [regex]::Match($planning.Content, 'name="yearId" value="([^"]+)"')
if (-not $yearMatch.Success) { throw 'yearId not found on Index (DataReady false?)' }
$yearId = $yearMatch.Groups[1].Value
$token = Get-Token $planning.Content
Write-Output "YEAR: $yearId"

# 3. generate (follow redirect to Status page, capture groupId from final URI)
$gen = Invoke-WebRequest -Uri "$base/Planning/Generate?yearId=$yearId" -Method Post -Body @{ yearId = $yearId; __RequestVerificationToken = $token } -WebSession $session -UseBasicParsing
$finalUri = $gen.BaseResponse.ResponseUri.AbsoluteUri
Write-Output "GENERATE: final uri $finalUri"
$gidMatch = [regex]::Match($finalUri, 'groupId=([0-9a-fA-F-]+)')
if (-not $gidMatch.Success) { throw "no groupId in final uri (generate may have been blocked)" }
$groupId = $gidMatch.Groups[1].Value
Write-Output "GROUP: $groupId"

# 4. poll progress until job finishes (max 12 minutes)
$deadline = (Get-Date).AddMinutes(12)
$last = $null
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 3
    $p = Invoke-RestMethod -Uri "$base/Planning/Progress?groupId=$groupId" -WebSession $session
    $last = $p
    Write-Output "PROGRESS: running=$($p.running) percent=$($p.percent)"
    if (-not $p.running) { break }
}
if ($null -eq $last -or $last.running) { throw 'timed out waiting for job' }
if ($last.errorFa) { Write-Output "JOB-ERROR: $($last.errorFa)" }

# 5. status page -> preview links of generated plans
$status = Invoke-WebRequest -Uri "$base/Planning/Status?groupId=$groupId" -WebSession $session -UseBasicParsing
$planIds = [regex]::Matches($status.Content, '/Planning/Preview/([0-9a-fA-F-]+)') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
Write-Output "PREVIEW-LINKS: $($planIds -join ', ')"
if ($planIds.Count -eq 0) { throw 'no generated plans found on Status page' }
$planId = $planIds[0]
Write-Output "PLAN: $planId"

# 6. preview -> approve -> publish
$preview = Invoke-WebRequest -Uri "$base/Planning/Preview?id=$planId" -WebSession $session -UseBasicParsing
$token = Get-Token $preview.Content
Write-Output 'PREVIEW: 200'
$null = Invoke-WebRequest -Uri "$base/Planning/Approve?id=$planId" -Method Post -Body @{ __RequestVerificationToken = $token } -WebSession $session -UseBasicParsing
Write-Output 'APPROVE: done'
$null = Invoke-WebRequest -Uri "$base/Planning/Preview?id=$planId" -WebSession $session -UseBasicParsing
$null = Invoke-WebRequest -Uri "$base/Planning/Publish?id=$planId" -Method Post -Body @{ __RequestVerificationToken = $token } -WebSession $session -UseBasicParsing
Write-Output 'PUBLISH: done'
$preview3 = Invoke-WebRequest -Uri "$base/Planning/Preview?id=$planId" -WebSession $session -UseBasicParsing
if ($preview3.StatusCode -eq 200) { Write-Output 'PREVIEW-AFTER-PUBLISH: 200' } else { throw "preview after publish: $($preview3.StatusCode)" }

# 7. also exercise the Inputs page (GET) and Analysis page (GET)
$null = Invoke-WebRequest -Uri "$base/Planning/Inputs" -WebSession $session -UseBasicParsing
Write-Output 'INPUTS-PAGE: 200'
$null = Invoke-WebRequest -Uri "$base/Planning/Analysis?yearId=$yearId" -WebSession $session -UseBasicParsing
Write-Output 'ANALYSIS-PAGE: 200'

Write-Output "E2E-DONE planId=$planId groupId=$groupId"