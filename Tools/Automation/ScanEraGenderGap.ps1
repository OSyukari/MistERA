param()
$ErrorActionPreference = 'Stop'
$ocgFiles = Get-ChildItem 'Data/Cards/OCG' -Filter *.json
$eraFiles = Get-ChildItem 'Data/Cards/ERAOCG_nsfw' -Filter *.json | Where-Object Name -ne 'ADAPTATIONS.md'
$ocgCards = @{}
foreach ($f in $ocgFiles) {
  $j = Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
  foreach ($mod in $j.Cards.modules.PSObject.Properties) {
    foreach ($c in $mod.Value.data) {
      $ocgCards[[string]$c.id] = [pscustomobject]@{ id=$c.id; name=$c.name; gender=$c.eraGender; file=$f.Name }
    }
  }
}
Write-Output ("OCG total cards: " + $ocgCards.Count)
$withGender = ($ocgCards.Values | Where-Object { $_.gender }).Count
Write-Output ("OCG cards with eraGender: " + $withGender)

$eraRefs = @{}
foreach ($f in $eraFiles) {
  $j = Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
  foreach ($mod in $j.Cards.modules.PSObject.Properties) {
    foreach ($c in $mod.Value.data) {
      if ($c.references -and $c.references.cards) {
        foreach ($r in $c.references.cards) {
          $rid = [string]$r
          if (-not $eraRefs.ContainsKey($rid)) { $eraRefs[$rid] = @() }
          $eraRefs[$rid] += [pscustomobject]@{ eraName=$c.name; gender=$c.eraGender; eraId=$c.id; file=$f.Name }
        }
      }
    }
  }
}
Write-Output ("Distinct OCG ids referenced by ERAOCG cards: " + $eraRefs.Count)

$missing = @()
foreach ($id in $eraRefs.Keys) {
  if ($ocgCards.ContainsKey($id) -and -not $ocgCards[$id].gender) { $missing += $id }
}
Write-Output ("--- OCG cards referenced by ERAOCG but lacking eraGender: " + $missing.Count)
foreach ($id in $missing) {
  $o = $ocgCards[$id]
  $g = ($eraRefs[$id] | ForEach-Object { $_.gender } | Select-Object -Unique) -join ','
  Write-Output ("{0}  {1}  [{2}]  -> ERA gender: {3}" -f $id, $o.name, $o.file, $g)
}

# Also referenced ids that do NOT exist in OCG set (informational)
$notFound = $eraRefs.Keys | Where-Object { -not $ocgCards.ContainsKey($_) }
Write-Output ("--- Referenced ids not found in OCG data: " + $notFound.Count)
foreach ($id in $notFound) {
  $e = $eraRefs[$id] | Select-Object -First 1
  Write-Output ("{0}  referenced by ERA card {1} ({2})" -f $id, $e.eraId, $e.eraName)
}

# OCG cards WITH gender already (to verify no conflicts with ERA gender)
Write-Output "--- Existing OCG eraGender values:"
$ocgCards.Values | Where-Object { $_.gender } | Sort-Object gender, name | ForEach-Object { Write-Output ("{0}  {1}  {2}  [{3}]" -f $_.id, $_.name, $_.gender, $_.file) }
