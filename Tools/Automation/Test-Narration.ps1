#requires -Version 7.5
# Compare two independent observations. Multiple TMP lines may represent one message.
param([Parameter(Mandatory)]$Trace, [int]$From = 0, [string[]]$Expected = @(), [switch]$AtPrompt,
    [string[]]$Options = @(), [string]$ExactText = '')
$ErrorActionPreference = 'Stop'
$issues = [Collections.Generic.List[string]]::new()
$review = [Collections.Generic.List[string]]::new()
function Normalize-Line([string]$Text) {
    (($Text -replace '(?i)</?(?:align|link|color|size|b|i|u|s|voffset|font|mark|style|alpha)(?:=[^>]*)?>','') -replace '\s+',' ').Trim()
}
$lines = @($Trace.messages | Where-Object { $_.seq -gt $From })
if (!$lines.Count) { $issues.Add('No new narration observed') }
$last = $null
foreach ($line in $lines) {
    $text = $line.text
    if ([string]::IsNullOrWhiteSpace($text)) { $issues.Add("Empty displayed row $($line.seq)") }
    if ($text -match '\{\{.+?\}\}|\{\d+\}|\$[a-zA-Z_][\w.]*\$|�') { $issues.Add("Unresolved text in row $($line.seq)") }
    if ($text -match '\b(?:ui|event|com|experience|trait)_\w+|\b(?:null|NaN|undefined)\b') { $review.Add("Possible unresolved key in row $($line.seq)") }
    if ($text -ceq $last) { $review.Add("Repeated text in row $($line.seq)") }
    $last = $text
}
$source = @($Trace.queue | Where-Object type -eq Message_Text | ForEach-Object { Normalize-Line $_.text }) -join ' '
$shown = @($Trace.messages | Where-Object type -eq line | ForEach-Object { Normalize-Line $_.text }) -join ' '
$current = @($lines | Where-Object type -eq line | ForEach-Object { Normalize-Line $_.text }) -join ' '
if ($ExactText -and $current -cne $ExactText) { $issues.Add("Expected '$ExactText', displayed '$current'") }
if ($AtPrompt) {
    if (!$Trace.state.waiting -or !$Trace.state.event -or !($lines | Where-Object type -eq question) -or
        !($lines | Where-Object type -eq option)) { $issues.Add('Expected visible question and options') }
    if (!$source.StartsWith($shown,[StringComparison]::Ordinal)) { $issues.Add('Displayed prefix differs from queued text') }
    $buttons = @($lines | Where-Object type -eq option | ForEach-Object text)
    if ($Options.Count -and (($buttons -join "\n") -cne ($Options -join "\n"))) { $issues.Add('Prompt options differ') }
} else {
    if (!$Trace.state.ready -or $Trace.state.view -ne 'View_Room' -or $Trace.state.event -or $Trace.state.pending -or
        $Trace.state.animating -or $Trace.state.updating) { $issues.Add('Log sequence has not returned to a settled room') }
    if ($source -cne $shown) { $issues.Add('Missing, extra, reordered or altered message text') }
}
if ($Trace.state.errors) { $issues.Add('Game errors during transcript') }
$index = 0
foreach ($pattern in $Expected) {
    while ($index -lt $lines.Count -and $lines[$index].text -cnotmatch $pattern) { $index++ }
    if ($index -ge $lines.Count) { $issues.Add("Missing or out-of-order text matching $pattern"); break }
    $index++
}
[ordered]@{pass=($issues.Count -eq 0); from=$From; through=$Trace.messages.Count; atPrompt=$AtPrompt.IsPresent;
    errors=$issues.ToArray(); review=$review.ToArray(); source=$source; displayed=$shown}
