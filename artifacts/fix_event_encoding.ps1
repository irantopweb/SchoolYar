# fix_event_encoding.ps1 -- Repair double-encoded (mojibake) Persian text in SchoolEvents.
# Corruption pattern: UTF-8 bytes of the original text were interpreted as CP1252 and stored.
# Recovery: UTF8.Decode(CP1252.Encode(stored)) -- applied ONLY when a full round-trip proof holds:
#   1) stored string round-trips through CP1252 (no undefined-byte loss)
#   2) recovered string contains no U+FFFD
#   3) re-encoding recovered as UTF-8 then decoding as CP1252 reproduces the stored string exactly
# Backup table: SchoolEvents_Bak_PhaseFix (created before this script runs).
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$connStr = 'Server=.;Database=SchoolYar_Dev;Trusted_Connection=True;TrustServerCertificate=True'
$conn = New-Object System.Data.SqlClient.SqlConnection($connStr)
$conn.Open()

$enc1252 = [Text.Encoding]::GetEncoding(1252)
$encUtf8 = [Text.Encoding]::UTF8

function Test-Mojibake([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return $false }
    # Persian text never contains Latin-1 supplement chars; mojibake always does.
    return ($s -match '[\u0080-\u00FF]')
}

function Try-Repair([string]$s) {
    if (-not (Test-Mojibake $s)) { return $null }
    $bytes = $enc1252.GetBytes($s)
    # (1) stored string must round-trip through CP1252 without loss
    if ($enc1252.GetString($bytes) -ne $s) { return $null }
    $recovered = $encUtf8.GetString($bytes)
    # (2) no replacement chars in recovered text
    if ($recovered.Contains([char]0xFFFD)) { return $null }
    # (3) full round-trip proof: recovered -> UTF8 bytes -> CP1252 chars == stored
    if ($enc1252.GetString($encUtf8.GetBytes($recovered)) -ne $s) { return $null }
    return $recovered
}

$cmd = $conn.CreateCommand()
$cmd.CommandText = 'SELECT Id, ReasonFa, NotesFa FROM SchoolEvents'
$reader = $cmd.ExecuteReader()
$rows = @()
while ($reader.Read()) {
    $rows += [pscustomobject]@{
        Id      = $reader.GetGuid(0)
        Reason  = if ($reader.IsDBNull(1)) { $null } else { $reader.GetString(1) }
        Notes   = if ($reader.IsDBNull(2)) { $null } else { $reader.GetString(2) }
    }
}
$reader.Close()

$updated = 0; $skipped = 0; $verified = 0
$upd = $conn.CreateCommand()
$upd.CommandText = 'UPDATE SchoolEvents SET ReasonFa = @r, NotesFa = @n WHERE Id = @id'
$pR = $upd.Parameters.Add('@r', [System.Data.SqlDbType]::NVarChar, -1)
$pN = $upd.Parameters.Add('@n', [System.Data.SqlDbType]::NVarChar, -1)
$pGuid = $upd.Parameters.Add('@id', [System.Data.SqlDbType]::UniqueIdentifier)

foreach ($row in $rows) {
    $newReason = $row.Reason; $newNotes = $row.Notes
    $r1 = Try-Repair $row.Reason
    $r2 = Try-Repair $row.Notes
    if ($null -eq $r1 -and $null -eq $r2) {
        if ((Test-Mojibake $row.Reason) -or (Test-Mojibake $row.Notes)) {
            $skipped++
            Write-Output ("SKIP (no proof): {0}" -f $row.Id)
        }
        continue
    }
    if ($null -ne $r1) { $newReason = $r1 }
    if ($null -ne $r2) { $newNotes = $r2 }
    # final verification: read back after update and compare
    $pR.Value = if ($null -eq $newReason) { [DBNull]::Value } else { $newReason }
    $pN.Value = if ($null -eq $newNotes) { [DBNull]::Value } else { $newNotes }
    $pGuid.Value = $row.Id
    $null = $upd.ExecuteNonQuery()
    $chk = $conn.CreateCommand()
    $chk.CommandText = 'SELECT ReasonFa, NotesFa FROM SchoolEvents WHERE Id = @id'
    $null = $chk.Parameters.Add('@id', [System.Data.SqlDbType]::UniqueIdentifier)
    $chk.Parameters['@id'].Value = $row.Id
    $rd = $chk.ExecuteReader()
    $ok = $false
    if ($rd.Read()) {
        $dbR = if ($rd.IsDBNull(0)) { $null } else { $rd.GetString(0) }
        $dbN = if ($rd.IsDBNull(1)) { $null } else { $rd.GetString(1) }
        $ok = (($dbR -ceq $newReason) -or ($null -eq $newReason -and $null -eq $dbR)) -and
              (($dbN -ceq $newNotes) -or ($null -eq $newNotes -and $null -eq $dbN))
    }
    $rd.Close(); $chk.Dispose()
    if ($ok) {
        $updated++; $verified++
        Write-Output ("FIXED+VERIFIED: {0}" -f $row.Id)
        Write-Output ("  OLD: {0}" -f $row.Reason)
        Write-Output ("  NEW: {0}" -f $newReason)
    } else {
        $skipped++
        Write-Output ("VERIFY-FAIL (rollback needed): {0}" -f $row.Id)
    }
}

Write-Output ("SUMMARY: rows={0} fixedVerified={1} skippedUnproven={2}" -f $rows.Count, $updated, $skipped)
$conn.Close()
