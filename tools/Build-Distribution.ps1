<#
.SYNOPSIS
Builds canonical runtime scripts and player data for the selected game installation.

.PARAMETER GameRoot
The existing game directory. Defaults to the normal local installation;
acceptance checks supply an owned copy.

.PARAMETER DistributionRoot
Optional isolated distribution output below ignored data. Defaults to the normal dist folder.

.PARAMETER ReuseGeneratedAssets
Use presentation assets already verified by the release generation cache.
Standalone builds regenerate these assets by default.
#>
param([string]$GameRoot, [string]$DistributionRoot, [switch]$ReuseGeneratedAssets)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "generation\GameRuntime-Tooling.ps1")
if (-not $GameRoot) { $GameRoot = Split-Path -Parent $projectRoot }
$gameRoot = [IO.Path]::GetFullPath($GameRoot)
if (-not (Test-Path -LiteralPath (Join-Path $gameRoot 'InfiniteFusion2.exe') -PathType Leaf)) { throw 'The selected game directory has no InfiniteFusion2.exe.' }
if ($DistributionRoot) {
    $DistributionRoot = [IO.Path]::GetFullPath($DistributionRoot)
    Assert-PathWithinDirectory -Path $DistributionRoot -Directory (Join-Path $projectRoot 'data')
} else { $DistributionRoot = Join-Path $projectRoot 'dist' }
Restore-IronmonGameRuntimeArchive -GameRoot $gameRoot | Out-Null
$sourceRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot "src"))
$sourceManifest = Join-Path $sourceRoot "load_order.json"
$catalog = Join-Path $projectRoot "data\area_catalog.dat"
$generationProfile = Join-Path $projectRoot "data\generation_profile.json"
$generationBaseCatalog = Join-Path $projectRoot "data\generation_base_catalog.json"
$generationCustomFusionPool = Join-Path $projectRoot "data\generation_custom_fusion_pool.bin"
$generationCustomSprites = Join-Path $projectRoot "data\generation_custom_sprites.json"
$obtainabilitySourceCatalog = Join-Path $projectRoot "data\obtainability_source_catalog.json"
$movePowerPresentationCatalog = Join-Path $projectRoot "data\move_power_presentation.json"
$defensePresentationCatalog = Join-Path $projectRoot "data\defense_presentation.json"
$fusionPredecessorIndex = Join-Path $projectRoot "data\fusion_predecessor_index.dat"
$battleMoveColorSource = Join-Path $projectRoot "data\graphics\Battle"
$distribution = Join-Path $DistributionRoot "Data\Scripts\997_Ironmon"
$distributionData = Join-Path $DistributionRoot "Data\Ironmon"
$distributionBattleGraphics = Join-Path $distributionData "graphics\Battle"
$distributionReadme = Join-Path $projectRoot "docs\DISTRIBUTION_README.md"
$installationGuide = Join-Path $projectRoot "docs\guides\INSTALLATION.md"
[xml]$trackerVersionDocument = Get-Content -LiteralPath (Join-Path $projectRoot 'tracker/src/Tracker/Ironmon.Tracker.App/Ironmon.Tracker.App.csproj') -Raw
$releaseVersion = [string]$trackerVersionDocument.Project.PropertyGroup.ApplicationDisplayVersion
if ($releaseVersion -notmatch '^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?$') { throw 'Invalid tracker release version.' }
$releaseNotes = Join-Path $projectRoot "docs\releases\RELEASE_NOTES_$releaseVersion.md"
$projectLicense = Join-Path $projectRoot "LICENSE"
$thirdPartyNotices = Join-Path $projectRoot "THIRD_PARTY_NOTICES.md"
$openSansLicense = Join-Path $projectRoot "OPEN-SANS-LICENSE.txt"
$installation = Join-Path $gameRoot "Data\Scripts\997_Ironmon"
$installationData = Join-Path $gameRoot "Data\Ironmon"
$installationBattleGraphics = Join-Path $installationData "graphics\Battle"
$generationProfileDocument = Get-Content -LiteralPath $generationProfile -Raw |
    ConvertFrom-Json
$generationProfileId = $generationProfileDocument.profile_id.ToString()
if ($generationProfileId -notmatch '^[0-9a-f]{64}$') {
    throw "The generated profile identity is invalid."
}
$distributionProfileStore = Join-Path $distributionData "generation_profiles"
$installationProfileStore = Join-Path $installationData "generation_profiles"
$distributionProfileDirectory = Join-Path $distributionProfileStore $generationProfileId
$installationProfileDirectory = Join-Path $installationProfileStore $generationProfileId

if ($ReuseGeneratedAssets) {
    foreach ($asset in @($movePowerPresentationCatalog, $defensePresentationCatalog,
        (Join-Path $battleMoveColorSource 'cursor_fight.png'),
        (Join-Path $battleMoveColorSource 'cursor_fight_dark.png'))) {
        if (-not (Test-Path -LiteralPath $asset -PathType Leaf) -or (Get-Item -LiteralPath $asset).Length -eq 0) {
            throw "Prepared presentation asset is missing or empty: '$asset'."
        }
    }
} else {
    & (Join-Path $PSScriptRoot "generation\Generate-Move-Power-Presentation.ps1") `
        -OutputPath $movePowerPresentationCatalog
    & (Join-Path $PSScriptRoot "generation\Generate-Battle-Move-Type-Colors.ps1") `
        -GameRoot $gameRoot `
        -OutputDirectory $battleMoveColorSource
}
if (-not (Test-Path -LiteralPath $defensePresentationCatalog)) {
    & (Join-Path $PSScriptRoot "generation\Generate-Defense-Presentation.ps1") -GameRoot $gameRoot -OutputPath $defensePresentationCatalog
}

$manifestDocument = Get-Content -LiteralPath $sourceManifest -Raw |
    ConvertFrom-Json
$manifest = @(
    foreach ($entry in $manifestDocument) {
        $entry
    }
)
if ($manifest.Count -eq 0) {
    throw "The Ironmon Ruby source manifest is empty."
}

$sourcePrefix = $sourceRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) +
    [IO.Path]::DirectorySeparatorChar
$seenSources = @{}
$seenOutputs = @{}
$scripts = foreach ($entry in $manifest) {
    if (!$entry.source -or !$entry.output) {
        throw "Every Ruby manifest entry requires source and output values."
    }
    $relativeSource = $entry.source.ToString().Replace(
        '/', [IO.Path]::DirectorySeparatorChar
    )
    $outputName = $entry.output.ToString()
    if ([IO.Path]::IsPathRooted($relativeSource)) {
        throw "Ruby source paths must be relative: '$relativeSource'."
    }
    $sourcePath = [IO.Path]::GetFullPath(
        (Join-Path $sourceRoot $relativeSource)
    )
    if (!$sourcePath.StartsWith(
        $sourcePrefix, [StringComparison]::OrdinalIgnoreCase
    )) {
        throw "Ruby source path escapes src: '$relativeSource'."
    }
    if (!(Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
        throw "Manifest Ruby source does not exist: '$relativeSource'."
    }
    if ([IO.Path]::GetExtension($sourcePath) -ne ".rb") {
        throw "Manifest source is not Ruby: '$relativeSource'."
    }
    if ($outputName -notmatch '^\d{3}_[A-Za-z0-9_]+\.rb$' -or
        [IO.Path]::GetFileName($outputName) -ne $outputName) {
        throw "Invalid flat runtime Ruby name: '$outputName'."
    }
    if ($seenSources.ContainsKey($sourcePath)) {
        throw "Ruby source is listed more than once: '$relativeSource'."
    }
    if ($seenOutputs.ContainsKey($outputName)) {
        throw "Runtime Ruby name is listed more than once: '$outputName'."
    }
    $seenSources[$sourcePath] = $true
    $seenOutputs[$outputName] = $true
    [pscustomobject]@{
        Source = $sourcePath
        Output = $outputName
        Hash = (Get-FileHash -LiteralPath $sourcePath).Hash
        Bootstrap = ($entry.bootstrap -eq $true)
    }
}

$discoveredSources = @(
    Get-ChildItem -LiteralPath $sourceRoot -Recurse -File -Filter "*.rb" |
        ForEach-Object { $_.FullName }
)
$unlistedSources = @($discoveredSources | Where-Object {
    !$seenSources.ContainsKey($_)
})
if ($unlistedSources.Count -gt 0 -or
    $discoveredSources.Count -ne $scripts.Count) {
    $unlisted = $unlistedSources -join "', '"
    throw "Every canonical Ruby source must appear once in the manifest. Unlisted: '$unlisted'."
}

$sortedOutputs = [string[]]($scripts.Output)
[Array]::Sort($sortedOutputs, [StringComparer]::Ordinal)
for ($index = 0; $index -lt $scripts.Count; $index++) {
    if ($scripts[$index].Output -cne $sortedOutputs[$index]) {
        throw "Ruby manifest entries must follow ordinal runtime load order."
    }
}

& (Join-Path $PSScriptRoot 'generation/Generate-Game-Compatibility.ps1')

New-Item -ItemType Directory -Force -Path $distribution | Out-Null
New-Item -ItemType Directory -Force -Path $distributionData | Out-Null
New-Item -ItemType Directory -Force -Path $installation | Out-Null
New-Item -ItemType Directory -Force -Path $installationData | Out-Null
New-Item -ItemType Directory -Force -Path $distributionBattleGraphics | Out-Null
New-Item -ItemType Directory -Force -Path $installationBattleGraphics | Out-Null

if (Test-Path -LiteralPath $distributionProfileStore) {
    $resolvedDistributionData = [IO.Path]::GetFullPath($distributionData).
        TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    $resolvedProfileStore = [IO.Path]::GetFullPath($distributionProfileStore)
    if (!$resolvedProfileStore.StartsWith(
        $resolvedDistributionData, [StringComparison]::OrdinalIgnoreCase
    )) {
        throw "The distribution profile store escapes the distribution data directory."
    }
    Remove-Item -LiteralPath $resolvedProfileStore -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $distributionProfileDirectory |
    Out-Null
New-Item -ItemType Directory -Force -Path $installationProfileDirectory |
    Out-Null

Get-ChildItem -LiteralPath $distribution -Filter "*.rb" | Remove-Item -Force
Get-ChildItem -LiteralPath $installation -Filter "*.rb" | Remove-Item -Force
Remove-Item -LiteralPath (Join-Path $distributionData "area_catalog.json") -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $installationData "area_catalog.json") -Force -ErrorAction SilentlyContinue
foreach ($script in $scripts) {
    if ($script.Bootstrap) { continue }
    Copy-Item -LiteralPath $script.Source -Destination (
        Join-Path $distribution $script.Output
    )
    Copy-Item -LiteralPath $script.Source -Destination (
        Join-Path $installation $script.Output
    )
}
foreach ($runtimeRoot in $distribution, $installation) {
    $nestedRuby = @(Get-ChildItem -LiteralPath $runtimeRoot -Recurse -File `
        -Filter "*.rb" | Where-Object {
            $_.DirectoryName -ne $runtimeRoot
        })
    $runtimeRuby = @(Get-ChildItem -LiteralPath $runtimeRoot -File `
        -Filter "*.rb")
    if ($nestedRuby.Count -gt 0 -or $runtimeRuby.Count -ne @($scripts | Where-Object { !$_.Bootstrap }).Count) {
        throw "Generated Ironmon runtime scripts must be complete and flat."
    }
    foreach ($script in $scripts) {
        if ($script.Bootstrap) { continue }
        $runtimePath = Join-Path $runtimeRoot $script.Output
        if ($script.Hash -ne (Get-FileHash -LiteralPath $runtimePath).Hash) {
            throw "Generated runtime Ruby differs from '$($script.Source)'."
        }
    }
}
Copy-Item -LiteralPath $catalog -Destination (Join-Path $distributionData "area_catalog.dat")
Copy-Item -LiteralPath $catalog -Destination (Join-Path $installationData "area_catalog.dat")
Copy-Item -LiteralPath $generationProfile -Destination (Join-Path $distributionData "generation_profile.json")
Copy-Item -LiteralPath $generationProfile -Destination (Join-Path $installationData "generation_profile.json")
Copy-Item -LiteralPath $generationBaseCatalog -Destination (Join-Path $distributionData "generation_base_catalog.json")
Copy-Item -LiteralPath $generationBaseCatalog -Destination (Join-Path $installationData "generation_base_catalog.json")
Copy-Item -LiteralPath $generationCustomFusionPool -Destination (Join-Path $distributionData "generation_custom_fusion_pool.bin")
Copy-Item -LiteralPath $generationCustomFusionPool -Destination (Join-Path $installationData "generation_custom_fusion_pool.bin")
Copy-Item -LiteralPath $obtainabilitySourceCatalog -Destination (Join-Path $distributionData "obtainability_source_catalog.json")
Copy-Item -LiteralPath $obtainabilitySourceCatalog -Destination (Join-Path $installationData "obtainability_source_catalog.json")
$generationPackageFiles = @(
    [pscustomobject]@{ Source = $generationProfile; Name = "generation_profile.json" },
    [pscustomobject]@{ Source = $catalog; Name = "area_catalog.dat" },
    [pscustomobject]@{ Source = $generationBaseCatalog; Name = "generation_base_catalog.json" },
    [pscustomobject]@{ Source = $generationCustomFusionPool; Name = "generation_custom_fusion_pool.bin" },
    [pscustomobject]@{ Source = $obtainabilitySourceCatalog; Name = "obtainability_source_catalog.json" }
)
if ($generationProfileDocument.manifest.components.name -contains "custom_sprites") {
    $generationPackageFiles += [pscustomobject]@{ Source = $generationCustomSprites; Name = "generation_custom_sprites.json" }
    Copy-Item -LiteralPath $generationCustomSprites -Destination (Join-Path $distributionData "generation_custom_sprites.json")
    Copy-Item -LiteralPath $generationCustomSprites -Destination (Join-Path $installationData "generation_custom_sprites.json")
}
foreach ($packageFile in $generationPackageFiles) {
    Copy-Item -LiteralPath $packageFile.Source -Destination (
        Join-Path $distributionProfileDirectory $packageFile.Name
    )
    Copy-Item -LiteralPath $packageFile.Source -Destination (
        Join-Path $installationProfileDirectory $packageFile.Name
    )
}
Copy-Item -LiteralPath $movePowerPresentationCatalog -Destination (Join-Path $distributionData "move_power_presentation.json")
Copy-Item -LiteralPath $movePowerPresentationCatalog -Destination (Join-Path $installationData "move_power_presentation.json")
Copy-Item -LiteralPath $defensePresentationCatalog -Destination (Join-Path $distributionData "defense_presentation.json")
Copy-Item -LiteralPath $defensePresentationCatalog -Destination (Join-Path $installationData "defense_presentation.json")
Copy-Item -LiteralPath $fusionPredecessorIndex -Destination (Join-Path $distributionData "fusion_predecessor_index.dat")
Copy-Item -LiteralPath $fusionPredecessorIndex -Destination (Join-Path $installationData "fusion_predecessor_index.dat")
foreach ($battleMoveSheet in "cursor_fight.png", "cursor_fight_dark.png") {
    $sourceSheet = Join-Path $battleMoveColorSource $battleMoveSheet
    $distributionSheet = Join-Path $distributionBattleGraphics $battleMoveSheet
    $installationSheet = Join-Path $installationBattleGraphics $battleMoveSheet
    Copy-Item -LiteralPath $sourceSheet -Destination $distributionSheet
    Copy-Item -LiteralPath $sourceSheet -Destination $installationSheet
    $sourceHash = (Get-FileHash -LiteralPath $sourceSheet).Hash
    if ($sourceHash -ne (Get-FileHash -LiteralPath $distributionSheet).Hash -or
        $sourceHash -ne (Get-FileHash -LiteralPath $installationSheet).Hash) {
        throw "Generated battle move sheet '$battleMoveSheet' was not copied exactly."
    }
}
Copy-Item -LiteralPath $distributionReadme -Destination (Join-Path $distributionRoot "README.md")
Copy-Item -LiteralPath $installationGuide -Destination (Join-Path $distributionRoot "INSTALLATION.md")
Copy-Item -LiteralPath $releaseNotes -Destination (Join-Path $distributionRoot "RELEASE_NOTES.md")
Copy-Item -LiteralPath $projectLicense -Destination (Join-Path $distributionRoot "LICENSE")
Copy-Item -LiteralPath $thirdPartyNotices -Destination (Join-Path $distributionRoot "THIRD_PARTY_NOTICES.md")
Copy-Item -LiteralPath $openSansLicense -Destination (Join-Path $distributionRoot "OPEN-SANS-LICENSE.txt")


$bootstrap = @($scripts | Where-Object { $_.Bootstrap })
if ($bootstrap.Count -ne 1 -or $bootstrap[0].Output -cne '000_Ironmon_Guard.rb') { throw 'The fixed early bootstrap is required.' }
foreach ($scriptsRoot in (Split-Path -Parent $distribution), (Split-Path -Parent $installation)) {
    $bootstrapPath = Join-Path $scriptsRoot $bootstrap[0].Output
    Copy-Item -LiteralPath $bootstrap[0].Source -Destination $bootstrapPath -Force
    if ((Get-FileHash -LiteralPath $bootstrapPath).Hash -cne $bootstrap[0].Hash) { throw "The early bootstrap was not copied exactly." }
}
foreach ($dataRoot in $distributionData, $installationData) {
    $nicknameGraphics = Join-Path $dataRoot 'graphics/Nicknames'
    New-Item -ItemType Directory -Force -Path $nicknameGraphics | Out-Null
    foreach ($image in 'duo.png', 'solo.png', 'scape.png', 'icons.png') {
        Copy-Item -LiteralPath (Join-Path $projectRoot "resources/nicknames/$image") -Destination $nicknameGraphics -Force
    }
    Copy-Item -LiteralPath (Join-Path $projectRoot 'data/updater/game-compatibility.json') -Destination (Join-Path $dataRoot 'game-compatibility.json') -Force
}

Write-Output "Ironmon source and data copied to the distribution and local game."
