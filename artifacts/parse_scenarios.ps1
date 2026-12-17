$c = Get-Content 'g:\Project\test\artifacts\scenarios2.json' -Raw -Encoding UTF8
$start = $c.IndexOf('[')
$json = $c.Substring($start)
# sqlcmd may append trailing lines; trim to last ']'
$end = $json.LastIndexOf(']')
$json = $json.Substring(0, $end + 1)
try {
    $o = $json | ConvertFrom-Json
    foreach ($sc in $o) {
        Write-Output ('SCEN=' + $sc.NameFa + ' valid=' + $sc.HasValidSolution + ' viol=' + $sc.ValidationViolations + ' obj=' + $sc.Objective)
        foreach ($m in $sc.ValidationMessages) { Write-Output ('  MSG=' + $m) }
        foreach ($n in $sc.SolverNotes) { Write-Output ('  NOTE=' + $n) }
        foreach ($u in $sc.Uncovered) { Write-Output ('  UNC=' + $u.ClassroomName + '/' + $u.SubjectName + ' x' + $u.UncoveredCount) }
    }
} catch {
    Write-Output ('PARSE-FAIL: ' + $_.Exception.Message)
    Write-Output $json.Substring(0, [Math]::Min(2000, $json.Length))
}