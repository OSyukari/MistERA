#Requires -Version 7.0
# ERA character files are line-oriented directives. A semicolon starts a comment
# even in the middle of a field. A missing value must stay distinct from zero.
function Add-EraDuelSheet {
    [CmdletBinding()]
    param(
        [hashtable]$Sheets, [string]$Path, [string[]]$Lines,
        [hashtable]$FieldIds = @{}, [Collections.Generic.HashSet[int]]$Numbers
    )

    # The in-file number is the ERA identity. Some filenames disagree with it.
    $number = $null
    for ($i = 0; $i -lt $Lines.Length; $i++) {
        $line = $Lines[$i].TrimStart([char]0xFEFF).Trim()
        if ($line -notmatch '^番号\s*,') { continue }
        $id = 0
        if ($line -notmatch '^番号\s*,\s*([0-9]+)\s*([,;；]|$)' -or ![int]::TryParse($Matches[1], [ref]$id)) {
            Write-Warning "${Path}:$($i+1) Invalid character number. Skipping sheet."
            return
        }
        if ($null -ne $number) { throw "${Path}:$($i+1) Duplicate character number directive." }
        $number = $id
        $numberLine = $i + 1
    }
    if ($null -eq $number) {
        if ($null -eq $Numbers -or ([IO.Path]::GetFileName($Path) -match '^Chara([0-9]+)' -and $Numbers.Contains([int]$Matches[1]))) {
            Write-Warning "${Path}:1 Missing character number. Skipping sheet."
        }
        return
    }
    if ($null -ne $Numbers -and !$Numbers.Contains($number)) { return }
    if ($Sheets.ContainsKey($number)) { throw "${Path}:${numberLine} Duplicate ERA character $number." }

    $sheet = [ordered]@{ name = $null; talent = @{}; ability = @{}; base = @{}; flag = @{} }
    $groups = @{ '素質' = 'talent'; '能力' = 'ability'; '基礎' = 'base'; 'フラグ' = 'flag' }
    $names = @{}
    for ($i = 0; $i -lt $Lines.Length; $i++) {
        $line = $Lines[$i].TrimStart([char]0xFEFF).Split([char[]]';；', 2)[0].Trim()
        if (!$line) { continue }
        $fields = $line.Split(',')
        $directive = $fields[0].Trim()
        if ($directive -in '名前','呼び名') {
            if ($fields.Length -gt 1 -and !$names[$directive]) { $names[$directive] = $fields[1].Trim() }
            continue
        }
        $group = $groups[$directive]
        if (!$group) { continue }
        $key = if ($fields.Length -gt 1) { $fields[1].Trim() }
        if ($key -and $FieldIds[$group] -and $FieldIds[$group].ContainsKey($key)) { $key = $FieldIds[$group][$key] }
        $id = $value = 0
        $raw = if ($fields.Length -gt 2) { $fields[2].Trim() }
        # Some sheets use a label like 1:サド. Keep colons in names and reject ratios or empty labels.
        if ($raw -match '^([+-]?[0-9]+)\s*[:：]\s*\p{L}') { $raw = $Matches[1] }
        if (![int]::TryParse($key, [ref]$id) -or $id -lt 0 -or ![int]::TryParse($raw, [ref]$value)) {
            Write-Warning "${Path}:$($i+1) Invalid $group ID or value. Skipping '$line'."
            continue
        }
        $key = [string]$id
        if ($sheet[$group].ContainsKey($key)) {
            Write-Warning "${Path}:$($i+1) Duplicate $group ID $key. Keeping the first value."
            continue
        }
        $sheet[$group][$key] = $value
    }
    $sheet.name = $names['呼び名'] ? $names['呼び名'] : $names['名前']
    $sheet.fullName = $names['名前']
    $sheet.callName = $names['呼び名']
    $Sheets[$number] = $sheet
}

function Read-EraDuelSheets {
    [CmdletBinding()]
    param([string]$CsvRoot, [int[]]$Numbers)

    $sheets = @{}
    if (!$CsvRoot) { return $sheets }
    $wanted = if ($null -ne $Numbers) { , [Collections.Generic.HashSet[int]]::new($Numbers) }
    # Some sheets use symbolic keys (e.g. 素質,度胸,1). Resolve from this installation.
    $fieldIds = @{}
    $tables = @{ talent = 'Talent.csv'; ability = 'Abl.csv'; base = 'Base.csv'; flag = 'CFLAG.csv' }
    foreach ($group in $tables.Keys) {
        $path = Join-Path $CsvRoot $tables[$group]
        if (![IO.File]::Exists($path)) { continue }
        $fieldIds[$group] = @{}
        foreach ($line in [IO.File]::ReadLines($path)) {
            if ($line -match '^\s*([0-9]+)\s*,([^,;；]+)') { $fieldIds[$group][$Matches[2].Trim()] = $Matches[1] }
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $CsvRoot -Recurse -File -Filter 'Chara*.csv') {
        Add-EraDuelSheet -Sheets $sheets -Path $file.FullName -Lines ([IO.File]::ReadAllLines($file.FullName)) -FieldIds $fieldIds -Numbers $wanted
    }
    return $sheets
}
