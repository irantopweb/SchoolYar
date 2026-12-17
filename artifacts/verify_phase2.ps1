$ProgressPreference = 'SilentlyContinue'
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$login = Invoke-WebRequest -Uri 'http://localhost:5088/Account/Login' -WebSession $s -UseBasicParsing
$t = ($login.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value
$body = @{ UserName = 'schooladmin'; Password = 'Demo@12345'; __RequestVerificationToken = $t }
$null = Invoke-WebRequest -Uri 'http://localhost:5088/Account/Login' -Method POST -Body $body -WebSession $s -UseBasicParsing -MaximumRedirection 5
try {
    $p = Invoke-WebRequest -Uri 'http://localhost:5088/WhatIf' -WebSession $s -UseBasicParsing
    Write-Output ("WHATIF OK len=" + $p.Content.Length)
} catch {
    $reader = New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())
    $err = $reader.ReadToEnd()
    $err | Out-File 'g:\Project\test\artifacts\whatif_error.html' -Encoding utf8
    Write-Output ("WHATIF 500 SAVED, length=" + $err.Length)
}