# A card can name the standard generated character before its file exists.
# Never synthesize a custom assignment or another character's numbered ID.
function Test-EraDefinitionRecovery([int]$Number, [string]$AssignedId, [bool]$Exists,
    [bool]$HasArt, [bool]$PortraitsOnly) {
    return !$Exists -and $HasArt -and !$PortraitsOnly -and $AssignedId -ceq "era_duel_$Number"
}

# One index per run. Only narrow expressions with a known literal prefix.
# Arbitrary custom template regexes retain the full address search.
function New-EraImageIndex($Keys) {
    $buckets = @{}
    $folders = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $order = [StringComparer]::OrdinalIgnoreCase
    foreach ($key in $Keys) {
        $slash = $key.LastIndexOf('/')
        if ($slash -lt 0) { continue }
        $folder = $key.Substring(0, $slash + 1)
        if (!$folders.ContainsKey($folder) -or $order.Compare($key,$folders[$folder]) -lt 0) {
            $folders[$folder] = $key
        }
        if ($key -match '^(eraocg_[0-9]+_portrait)/' -or $key -match '^((?:EraCards|Cards)/[0-9]+)') {
            $bucket = $Matches[1]
            if (!$buckets.ContainsKey($bucket)) { $buckets[$bucket] = [Collections.Generic.List[string]]::new() }
            $buckets[$bucket].Add($key)
        }
    }
    return @{
        keys = $Keys; buckets = $buckets; folders = $folders
        # A NUL separator prevents matches across directory boundaries.
        directoryText = [string]::Join([char]0, [string[]]$folders.Keys)
        cache = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    }
}

function Find-EraImage($Index, [string]$Entry, [switch]$ExpandVariant) {
    if ($ExpandVariant -and $Index.keys.Contains($Entry)) { return $Entry }
    $first = $null
    $order = [StringComparer]::OrdinalIgnoreCase
    # Folder matching in the game is a case-sensitive substring test.
    $folder = $Entry.TrimEnd('/') + '/'
    if ($Index.directoryText.Contains($folder)) {
        if ($ExpandVariant) { return $Entry }
        foreach ($pair in $Index.folders.GetEnumerator()) {
            if ($pair.Key.Contains($folder) -and (!$first -or $order.Compare($pair.Value,$first) -lt 0)) {
                $first = $pair.Value
            }
        }
        if ($first) { return $first }
    }
    if ($Entry -match '^(eraocg_[0-9]+_portrait)/[0-9]+_(?:body|nude)(?:_aroused)?_\[0-9\]\+\[\.\]\(webp\|png\|jpg\)$' -or
        $Entry -match '^(eraocg_[0-9]+_portrait)/[0-9]+_\(body\|nude\)\(_aroused\)\?_\[0-9\]\+\[\.\]\(webp\|png\|jpg\|jpeg\)$') {
        $candidates = $Index.buckets[$Matches[1]]
    } elseif ($Entry -match '^(EraCards|Cards)/\(([0-9]+(?:\|[0-9]+)*)\)(?:\(_\[0-9\]\+\)\?)?\[\.\]\(webp\|png\|jpg\)$') {
        $dir = $Matches[1]
        $candidates = foreach ($id in $Matches[2].Split('|')) { $Index.buckets["$dir/$id"] }
    } else {
        # Keep custom template expressions and folder references dynamic.
        if ($ExpandVariant) { return $Entry }
        $candidates = $Index.keys
    }
    try { $regex = [regex]::new("^(?:$Entry)$", 'IgnoreCase, CultureInvariant') } catch { return $null }
    if ($ExpandVariant) {
        # Keep every choice, with the same deterministic first image as the fixed still.
        $images = [Collections.Generic.SortedSet[string]]::new($order)
        foreach ($key in $candidates) {
            if ($null -ne $key -and $regex.IsMatch($key)) { [void]$images.Add($key) }
        }
        return $images
    }
    foreach ($key in $candidates) {
        if ($null -ne $key -and $regex.IsMatch($key) -and (!$first -or $order.Compare($key,$first) -lt 0)) { $first = $key }
    }
    return $first
}

function Resolve-FirstImageRef([string]$entry) {
    if ([string]::IsNullOrEmpty($entry)) { return $null }
    if ($imageIndex.keys.Contains($entry)) { return $entry }
    if (!$imageIndex.cache.ContainsKey($entry)) {
        $imageIndex.cache[$entry] = [string](Find-EraImage $imageIndex $entry)
    }
    if ($imageIndex.cache[$entry]) { return $imageIndex.cache[$entry] }
    return $null
}

function Test-ImageRef([string]$entry) {
    return $null -ne (Resolve-FirstImageRef $entry)
}
