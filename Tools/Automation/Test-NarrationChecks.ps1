#requires -Version 7.5
# Small in-memory controls. Real Editor runs provide separate coverage of TMP capture.
$ErrorActionPreference = 'Stop'
function Check-Trace([string]$Name, [string[]]$Rows, [bool]$ShouldPass, [string[]]$Source = @('First','Second')) {
    $sample = @{
        state=@{ready=$true;view='View_Room'}
        queue=@($Source | ForEach-Object { @{type='Message_Text';text=$_} })
        messages=@(for ($i=0;$i -lt $Rows.Count;$i++) { @{seq=$i+1;type='line';text=$Rows[$i]} })
    }
    $check = & "$PSScriptRoot\Test-Narration.ps1" -Trace $sample
    if ($check.pass -ne $ShouldPass) { throw "Unexpected outcome for $Name" }
    Write-Host "Passed $Name"
}
Check-Trace 'normal' @('First','Second') $true
Check-Trace 'missing' @('First') $false
Check-Trace 'duplicate' @('First','First','Second') $false
Check-Trace 'reordered' @('Second','First') $false
Check-Trace 'unresolved' @('$doer.firstname$') $false @('$doer.firstname$')
Check-Trace 'blank' @('') $false @('')
Check-Trace 'formatted' @('First','Second') $true @('<color=#808080FF>First</color>','Second')
