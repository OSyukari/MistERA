# Generator-only. Conditions always read the original sheet and appearance.
function Get-EraTalentKeys($Conditions) {
    foreach ($node in $Conditions) {
        foreach ($key in $node.Keys) {
            if ($key -eq 'talent') { $node[$key].Keys }
            elseif ($key -in 'any','all','not') { Get-EraTalentKeys $node[$key] }
        }
    }
}

function Test-EraValue($Actual, $Expected) {
    if ($Expected -isnot [Collections.IDictionary]) { return ($null -ne $Actual -and $Actual -ceq $Expected) }
    foreach ($key in $Expected.Keys) {
        $v = $Expected[$key]
        if ($key -eq 'exists') {
            if (($null -ne $Actual) -ne $v) { return $false }
            continue
        }
        if ($null -eq $Actual) { return $false }
        $ok = switch ($key) {
            eq { $Actual -ceq $v }
            ne { $Actual -cne $v }
            lt { $Actual -lt $v }
            lte { $Actual -le $v }
            gt { $Actual -gt $v }
            gte { $Actual -ge $v }
            in { $Actual -cin $v }
            default { throw "Unknown ERA comparison '$key'" }
        }
        if (!$ok) { return $false }
    }
    return $true
}

function Test-EraCondition($Context, $When) {
    foreach ($key in $When.Keys) {
        $expr = $When[$key]
        switch ($key) {
            all { foreach ($child in $expr) { if (!(Test-EraCondition $Context $child)) { return $false } } }
            any {
                $match = $false
                foreach ($child in $expr) { if (Test-EraCondition $Context $child) { $match = $true; break } }
                if (!$match) { return $false }
            }
            not { if (Test-EraCondition $Context $expr) { return $false } }
            { $_ -in 'talent','base','flag','ability' } {
                foreach ($id in $expr.Keys) {
                    if (!(Test-EraValue $Context[$key][$id] $expr[$id])) { return $false }
                }
            }
            { $_ -in 'appearance','number','race','cardRace' } {
                if (!(Test-EraValue $Context[$key] $expr)) { return $false }
            }
            default { throw "Unknown ERA condition '$key'" }
        }
    }
    return $true
}

function Resolve-EraValue($Context, $Value, $Seed) {
    if ($Value -isnot [Collections.IDictionary]) { return ,$Value }
    if ($Value.Contains('from')) {
        $section, $id = $Value.from.Split('.')
        $n = $Context[$section][$id]
        if ($null -eq $n) { throw "$Seed needs missing $($Value.from)" }
        $scale = $Value['scale'] ?? 1
        return [int][Math]::Round(($n * [double]$scale), [MidpointRounding]::AwayFromZero)
    }
    # Stable across PowerShell sessions, machines, rule order and unrelated additions.
    $bytes = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Seed))
    $draw = [Convert]::ToUInt32([Convert]::ToHexString($bytes,0,4),16)
    if ($Value.Contains('choose')) {
        if (!$Value.choose.Count) { throw "$Seed has no choices" }
        return $Value.choose[$draw % $Value.choose.Count]
    }
    if ($Value.Contains('range')) {
        $low, $high = $Value.range
        if ($Value.range.Count -ne 2 -or $high -lt $low) { throw "$Seed invalid range" }
        return $low + ($draw % ($high - $low + 1))
    }
    throw "$Seed unknown value expression"
}

function Get-EraTraitCatalog($Root) {
    $catalog = @{}
    foreach ($file in 'Traits','Traits_Body','Traits_DerivedStats','Traits_nsfw') {
        $groups = ([IO.File]::ReadAllText((Join-Path $Root "Data/PawnDefs/$file.json")) | ConvertFrom-Json -AsHashtable).Traits_Groups
        foreach ($category in $groups.Keys) {
            $field = switch ($category) { traits_BODY { 'traits_body' } traits_BODY_SEX { 'traits_body_sex' } default { 'traits' } }
            foreach ($group in $groups[$category]) {
                $catalog[$group.ID] = @{
                    field = $field
                    exclusive = $group['SortType'] -in 'SortedList','UnsortedList'
                    ids = @($group.entries | ForEach-Object { $_.trait_ID })
                }
            }
        }
    }
    return $catalog
}

function New-EraContext($Definition, $Number, $Card, $Sheet) {
    $sheet = $Sheet ?? @{}
    $card = $Card ?? @{}
    return @{
        number = $Number; baseID = $Definition.baseID; race = $Definition.race; appearance = $Definition.Template.Appearance
        cardRace = $card['race']; talent = $sheet['talent'] ?? @{}; flag = $sheet['flag'] ?? @{}
        ability = $sheet['ability'] ?? @{}; base = $sheet['base'] ?? @{}
    }
}

# OPTION_VARIABLE.ERB HAN_KOJO_AUTO_SELECT. Evaluate the source sheet at import,
# before MistERA traits are reduced. Personal dialogue can override this generic
# voice through a per-character set.personalityID rule and fallbackID.
function Get-EraGenericProfile($Talent) {
    if (!$Talent.Count -or $Talent['2'] -eq 2) { return }
    $preset = [int]$Talent['192']
    if ($preset -in 1..15) { return $preset }
    $bright = [int]($Talent['24'] -ge 1)
    $polite = [int]([int]$Talent['11'] -le -1)
    $soft = [int]([int]$Talent['12'] -le -1)
    $proud = [int]($Talent['13'] -ge 1)
    $brave = [int]($Talent['10'] -ge 1)
    $chaste = [int]($Talent['30'] -ge 1)
    $control = [int]($Talent['20'] -ge 1)
    $older = [int]($Talent['117'] -ge 1)
    $scores = @(
        0
        2 * $bright + $polite + $soft
        2 * $proud + 2 * [int]($Talent['26'] -ge 1) + [int]($Talent['27'] -ge 1) + [int]($Talent['28'] -ge 1) + 2 * $proud * $bright
        2 * $bright + 2 * $polite + 2 * [int]([int]$Talent['14'] -le -1) + [int]($Talent['29'] -ge 1)
        2 * $brave + 2 * $proud + 2 * [int]($Talent['191'] -eq 4) + $chaste
        3 * [int]($Talent['62'] -ge 1) + $control + $soft
        2 * $brave + 2 * $older + $proud + $control
        $polite + $brave + $chaste
        2 * [int]($Talent['12'] -ge 1) + 2 * [int]($Talent['86'] -ge 1) + $older + $bright
        2 * [int]([int]$Talent['24'] -le -1) + 2 * [int]([int]$Talent['30'] -le -1) + [int]($Talent['37'] -ge 1)
        5 * [int]($Talent['14'] -ge 1)
        3 * [int]($Talent['22'] -ge 1) + 3 * [int]($Talent['21'] -ge 1) + $control
        2 * [int]($Talent['117'] -ge 2) + 2 * [int]([int]$Talent['23'] -le -1) + 2 * [int]($Talent['90'] -ge 1 -or $Talent['91'] -ge 1)
    )
    $best = 7
    for ($i = 1; $i -le 12; $i++) {
        if ($scores[$i] -gt $scores[$best]) { $best = $i }
    }
    return $best
}

function Invoke-EraRules($Context, $Config, $Catalog, $Report) {
    $result = [ordered]@{}
    $override = $Config.overrides[[string]$Context.number]
    $rules = @($Config.rules)
    if ($null -ne $override) { $rules += @{ id = 'override'; when = @{}; apply = $override } }
    $applied = @()
    $weightPercent = $null
    foreach ($rule in $rules) {
        if (!(Test-EraCondition $Context $rule.when)) { continue }
        $applied += $rule.id
        $seed = "$($Context.number)/$($rule.id)"
        foreach ($op in $rule.apply.Keys) {
            $argsMap = $rule.apply[$op]
            switch ($op) {
                weightPercent {
                    $weightPercent = Resolve-EraValue $Context $argsMap "$seed/weightPercent"
                }
                set {
                    foreach ($key in $argsMap.Keys) {
                        if ($key -in 'traits','traits_body','traits_body_sex','initialInventory','Appearance') {
                            throw "$seed cannot set $key directly. Use trait or inventory operations and keep the source appearance."
                        }
                        if ($result.Contains($key)) { $Report.Add("$seed replaces $key") }
                        $value = $argsMap[$key]
                        if ($key -eq 'Weight' -and $value -is [Collections.IDictionary] -and $value.Contains('fromHeight')) {
                            # Resolve after merging height and body traits, including hand edits.
                            $result[$key] = @{ fromHeight = $value.fromHeight; seed = "$($Context.baseID)/$($rule.id)" }
                        } else {
                            $result[$key] = Resolve-EraValue $Context $value "$seed/$key"
                        }
                    }
                }
                setTrait {
                    foreach ($group in $argsMap.Keys) {
                        $entry = $Catalog[$group]
                        $id = Resolve-EraValue $Context $argsMap[$group] "$seed/$group"
                        if (!$entry -or $id -cnotin $entry.ids) { throw "$seed invalid $group trait '$id'" }
                        $field = $entry.field
                        $existing = @($result[$field] | Where-Object { $_ -and $_ -notin $entry.ids })
                        if ($result.Contains($field) -and $existing.Count -lt $result[$field].Count) { $Report.Add("$seed replaces $group") }
                        $result[$field] = $existing + $id
                    }
                }
                addTrait {
                    foreach ($id in $argsMap) {
                        $group = @($Catalog.Values | Where-Object { $id -cin $_.ids })
                        if ($group.Count -ne 1) { throw "$seed unknown trait '$id'" }
                        $field = $group[0].field
                        if ($group[0].exclusive -and ($result[$field] | Where-Object { $_ -ne $id -and $_ -in $group[0].ids })) {
                            throw "$seed conflicting exclusive trait '$id'. Use setTrait to replace it."
                        }
                        $result[$field] = @($result[$field] | Where-Object { $_ -and $_ -cne $id }) + $id
                    }
                }
                removeTrait {
                    foreach ($field in 'traits','traits_body','traits_body_sex') {
                        if ($result.Contains($field)) { $result[$field] = @($result[$field] | Where-Object { $_ -notin $argsMap }) }
                    }
                }
                addInventory {
                    foreach ($item in $argsMap) {
                        if (!$item.ID) { throw "$seed missing item ID" }
                        $result.initialInventory = @($result['initialInventory'] | Where-Object { $_ -and $_.ID -ne $item.ID }) + $item
                    }
                }
                removeInventory {
                    $result.initialInventory = @($result['initialInventory'] | Where-Object { $_ -and $_.ID -notin $argsMap })
                }
                default { throw "$seed unknown operation $op" }
            }
        }
    }
    if ($result['Weight'] -is [Collections.IDictionary]) { $result.Weight['percent'] = $weightPercent }
    $Report.Add("$($Context.baseID) applied: $($applied -join ', ')")
    return $result
}

function Get-EraWeight($Template, $Recipe) {
    $settings = $Recipe.fromHeight
    $height = [decimal]($Template['Height'] ?? 162) # CharaTemplate.Height in cm
    $min, $max = $settings.normalHeightCm
    if ($height -le 0 -or $min -le 0 -or $max -lt $min) { throw "$($Recipe.seed) invalid height or bounds" }
    $index = [decimal](Resolve-EraValue $null @{range=$settings.indexTenths} "$($Recipe.seed)/Weight") / 10
    $percent = $Recipe.percent
    if ($null -eq $percent) {
        $percent = 0
        foreach ($trait in $Template['traits_body']) {
            if ($settings.buildPercent.Contains($trait)) {
                $percent = Resolve-EraValue $null @{range=$settings.buildPercent[$trait]} "$($Recipe.seed)/$trait"
                break
            }
        }
    }
    # Outside the regular interval, scale cubically from the nearest boundary.
    # Keep half-kilogram ties exact until the final whole-kg rounding.
    $boundary = [Math]::Clamp($height, [decimal]$min, [decimal]$max)
    $kg = $index * $height * $height * $height * (100 + $percent) / ($boundary * 1000000)
    return [Math]::Max(1, [int][Math]::Round($kg, [MidpointRounding]::AwayFromZero))
}

# Keep ownership outside the shipped definitions. A manual edit (including deletion)
# locks that field, while unrelated generated fields can still be refreshed.
function Merge-EraTemplate($Definition, $Desired, $Baseline, $Report) {
    $id = $Definition.baseID
    $template = $Definition.Template
    $old = $Baseline[$id] ?? @{}
    $owned = [ordered]@{}
    $keys = @(@($old.Keys) + @($Desired.Keys) | Select-Object -Unique)
    if ($Desired['Weight'] -is [Collections.IDictionary]) {
        $keys = @($keys | Where-Object { $_ -ne 'Weight' }) + 'Weight'
    }
    foreach ($key in $keys) {
        $target = $Desired[$key]
        if ($key -eq 'Weight' -and $target -is [Collections.IDictionary]) {
            $target = Get-EraWeight $template $target
            $Report.Add("$id calculated $target kg")
        }
        # Completing a previously interrupted write is safe when the field already
        # matches this run exactly, even if the baseline still has the old value.
        if ($template.Contains($key) -and $Desired.Contains($key) -and
            (ConvertTo-Json -InputObject $template[$key] -Compress -Depth 20) -ceq
            (ConvertTo-Json -InputObject $target -Compress -Depth 20)) {
            $custom = $false
        } elseif ($old.Contains($key)) {
            $custom = !$template.Contains($key) -or
                (ConvertTo-Json -InputObject $template[$key] -Compress -Depth 20) -cne
                (ConvertTo-Json -InputObject $old[$key] -Compress -Depth 20)
        } else {
            $custom = $template.Contains($key) -and !($key -eq 'personalityID' -and $template[$key] -ceq 'personality_default')
        }
        if ($custom) {
            $Report.Add("$id preserved custom $key")
            if ($old.Contains($key)) { $owned[$key] = $old[$key] }
        } elseif ($Desired.Contains($key)) {
            $template[$key] = $target
            $owned[$key] = $target
        } elseif ($key -eq 'personalityID') {
            $template[$key] = 'personality_default'
        } else {
            $template.Remove($key)
        }
    }
    $Baseline[$id] = $owned
}

function Format-EraBaseline($Baseline) {
    $lines = foreach ($id in ($Baseline.Keys | Sort-Object)) {
        '    "' + $id + '": ' + (ConvertTo-Json -InputObject $Baseline[$id] -Depth 20 -Compress)
    }
    return "{`n" + ($lines -join ",`n") + "`n}`n"
}
