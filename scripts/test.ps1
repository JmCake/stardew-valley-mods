param(
    [Parameter(Mandatory)][string]$GameDir,
    [string]$Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$guide = Join-Path $repo 'mods/ValleyGuide'
$map = Join-Path $repo 'mods/ValleyMapAndHud'
$guidePackage = Join-Path $guide 'build/ValleyGuide'
$mapPackage = Join-Path $map 'build/ValleyMapAndHud'
$runner = Join-Path $PSScriptRoot 'run-offline.ps1'

& (Join-Path $map 'test.ps1') -GameDir $GameDir -Dotnet $Dotnet
& $runner -GameDir $GameDir -Dotnet $Dotnet -ProbeFile (Join-Path $guide 'tests/OfflinePlanProbe.cs') -ProbeArgs @($guidePackage)
& $runner -GameDir $GameDir -Dotnet $Dotnet -ProbeFile (Join-Path $guide 'tests/OfflineBookProbe.cs') -ProbeArgs @($guidePackage)
& $runner -GameDir $GameDir -Dotnet $Dotnet -ProbeFile (Join-Path $map 'tests/OfflineMapTravelProbe.cs') -ProbeArgs @($mapPackage, $guidePackage)
