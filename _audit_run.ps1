$ErrorActionPreference='Continue'
Add-Type -AssemblyName System.Web
$base='http://localhost:5008'
$out = @()
function LoginAs($u,$p) { $s = New-Object Microsoft.PowerShell.Commands.WebRequestSession; $login = Invoke-WebRequest -Uri "$base/Account/Login" -WebSession $s -UseBasicParsing -TimeoutSec 20; $tok = ($login.InputFields | Where-Object { $_.name -eq '__RequestVerificationToken' }).Value; $null = Invoke-WebRequest -Uri "$base/Account/Login" -Method Post -Body @{UserName=$u;Password=$p;RememberMe='false';__RequestVerificationToken=$tok} -WebSession $s -UseBasicParsing -TimeoutSec 30; return $s }
function Info($s,$path) { try { $r = Invoke-WebRequest -Uri "$base$path" -WebSession $s -UseBasicParsing -TimeoutSec 30; $dec=[System.Web.HttpUtility]::HtmlDecode($r.Content); $dec=$dec -replace '(?s)<script.*?</script>',''; $dec=$dec -replace '(?s)<style.*?</style>',''; $opts=([regex]::Matches($dec,'<option[^>]*>([^<]*)</option>') | ForEach-Object { $_.Groups[1].Value.Trim() }) -join ' | '; $t=$dec -replace '<[^>]+>',' ' -replace '\s+',' '; $t=$t.Trim(); $tail=$t.Substring([Math]::Max(0,$t.Length-450)); return "[$($r.StatusCode)] OPTIONS: $opts`nTAIL: $tail" } catch { return "ERR: $($_.Exception.Message)" } }
$s1 = LoginAs 'schooladmin' 'Demo@12345'
$out += '### schooladmin /Schedules ###'; $out += Info $s1 '/Schedules'
$out += '### schooladmin /Attendance/Mark ###'; $out += Info $s1 '/Attendance/Mark'
$out += '### schooladmin /Portal ###'; $out += Info $s1 '/Portal'
$s2 = LoginAs 'teacher1' 'Demo@12345'
$out += '### teacher1 /Portal ###'; $out += Info $s2 '/Portal'
$out += '### teacher1 /Schedules ###'; $out += Info $s2 '/Schedules'
$s3 = LoginAs 'parent01' 'Demo@12345'
$out += '### parent01 /ParentPortal ###'; $out += Info $s3 '/ParentPortal'
$s4 = LoginAs 'student01' 'Demo@12345'
$out += '### student01 /StudentPortal ###'; $out += Info $s4 '/StudentPortal'
$s5 = LoginAs 'admin' 'Platform@1234'
$out += '### admin /Users ###'; $out += Info $s5 '/Users'
$out += '### admin /SystemHealth (expect 404) ###'; $out += Info $s5 '/SystemHealth'
$out += '### admin /SmartPlanning (expect 404) ###'; $out += Info $s5 '/SmartPlanning'
$out -join "`n`n" | Out-File '_audit_report.txt' -Encoding utf8
Write-Output 'DONE'
