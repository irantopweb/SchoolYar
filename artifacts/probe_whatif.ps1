$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5088'
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing
$t = ($login.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value
$body = @{ UserName = 'schooladmin'; Password = 'Demo@12345'; __RequestVerificationToken = $t }
$null = Invoke-WebRequest -Uri "$base/Account/Login" -Method POST -Body $body -WebSession $s -UseBasicParsing -MaximumRedirection 5

$wi = Invoke-WebRequest -Uri "$base/WhatIf" -WebSession $s -UseBasicParsing
Write-Output ('WHATIF INDEX len=' + $wi.Content.Length)
$m = [regex]::Match($wi.Content, '<input[^>]*name="yearId"[^>]*>')
Write-Output ('RAW INPUT: ' + $m.Value)
$yid = [regex]::Match($wi.Content, 'name="yearId" value="([^"]*)"').Groups[1].Value
Write-Output ('EXTRACTED yearId=[' + $yid + ']')
$tok = [regex]::Match($wi.Content, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value
Write-Output ('TOKEN len=' + $tok.Length)
$sb = @{ yearId = $yid; teacherDelta = '-1'; __RequestVerificationToken = $tok }
try {
    $sim = Invoke-WebRequest -Uri "$base/WhatIf/Simulate" -Method POST -Body $sb -WebSession $s -UseBasicParsing -MaximumRedirection 5
    Write-Output ('SIMULATE OK len=' + $sim.Content.Length)
    $sim.Content | Out-File 'g:\Project\test\artifacts\whatif_result.html' -Encoding utf8
} catch {
    Write-Output ('SIMULATE FAIL: ' + $_.Exception.Message)
    try {
        $reader = New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())
        $errBody = $reader.ReadToEnd()
        $errBody | Out-File 'g:\Project\test\artifacts\whatif_error.html' -Encoding utf8
        Write-Output ('ERRLEN=' + $errBody.Length)
    } catch { Write-Output 'no error body' }
}