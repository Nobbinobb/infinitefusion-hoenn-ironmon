<#
.SYNOPSIS
Builds the packaged BST category lists from the released normal species roster.
.DESCRIPTION
Run with -Check to verify a reviewed catalogue without writing to it. Each
zero-based row identifies one unordered pair in ascending body, then head order.
Earlier catalogues remain available to runs pinned to their original BSTs.
#>
param(
    [string]$BaseCatalog = (Join-Path $PSScriptRoot '../../data/generation_base_catalog.json'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '../../resources/fusion/material_categories'),
    [switch]$Check
)
$ErrorActionPreference = 'Stop'
$catalog = Get-Content -LiteralPath $BaseCatalog -Raw | ConvertFrom-Json
$count = [int]$catalog.normal_species_count
if ($count -lt 1 -or $count -gt 1023) { throw 'Invalid normal species count.' }
$totals = [int[]]::new($count)
$fingerprintBytes = [byte[]]::new(2 * $count)
$stats = 'HP', 'ATTACK', 'DEFENSE', 'SPECIAL_ATTACK', 'SPECIAL_DEFENSE', 'SPEED'
foreach ($species in $catalog.species) {
    $id = [int]$species.id_number
    if ($species.form -ne 0 -or $id -lt 1 -or $id -gt $count) { continue }
    if ($totals[$id - 1]) { throw "Duplicate normal species ID $id." }
    foreach ($stat in $stats) {
        $value = [int]$species.base_stats.$stat
        if ($value -lt 1 -or $value -gt 255) { throw "Invalid $stat for species $id." }
        $totals[$id - 1] += $value
    }
    $fingerprintBytes[2 * ($id - 1)] = $totals[$id - 1] -band 255
    $fingerprintBytes[2 * ($id - 1) + 1] = $totals[$id - 1] -shr 8
}
if ($totals -contains 0) { throw 'The base catalogue is missing normal species.' }
$fingerprint = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($fingerprintBytes)).ToLowerInvariant()
$path = Join-Path $OutputDirectory "$fingerprint.json"
$maximumBstGaps = 40, 100, 150, 200, 250, 300
$groups = [Collections.Generic.List[int][]]::new($maximumBstGaps.Length + 1)
for ($index = 0; $index -lt $groups.Length; $index++) {
    $groups[$index] = [Collections.Generic.List[int]]::new()
}
$row = 0
for ($body = 0; $body -lt $count; $body++) {
    for ($head = $body; $head -lt $count; $head++) {
        $gap = [Math]::Abs($totals[$body] - $totals[$head])
        $group = 0
        while ($group -lt $maximumBstGaps.Length -and $gap -gt $maximumBstGaps[$group]) {
            $group++
        }
        $groups[$group].Add($row++)
    }
}
$sections = foreach ($group in $groups) {
    $lines = for ($start = 0; $start -lt $group.Count; $start += 32) {
        $group.GetRange($start, [Math]::Min(32, $group.Count - $start)) -join ','
    }
    '    [' + [char]10 + '      ' + ($lines -join ",`n      ") + [char]10 + '    ]'
}
$json = @(
    '{'
    '  "schema_version": 2,'
    "  `"normal_species_count`": $count,"
    ('  "max_bst_gap": [' + ($maximumBstGaps -join ',') + ',null],')
    '  "pair_rows": ['
    $sections -join ",`n"
    '  ]'
    '}'
    ''
) -join [char]10
if ($Check) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -or [IO.File]::ReadAllText($path).Replace("`r`n", "`n") -cne $json) {
        throw "Missing or stale BST category catalogue for this roster. Run Generate-Fusion-MaterialCategories.ps1 and review $fingerprint.json."
    }
} else {
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    [IO.File]::WriteAllText($path, $json, [Text.UTF8Encoding]::new($false))
}
$sizes = ($groups | ForEach-Object { $_.Count }) -join ', '
Write-Output "$row material pairs, category sizes $sizes, roster $fingerprint."
