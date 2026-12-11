param([Parameter(Mandatory)][string]$GameDir)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDir).Path
$releaseDir = Join-Path $repo 'build'
[IO.Directory]::CreateDirectory($releaseDir) | Out-Null

foreach ($name in 'ValleyGuide', 'ValleyMapAndHud') {
    $project = Join-Path $repo "mods/$name"
    & (Join-Path $project 'build.ps1') -GameDir $game | Out-Null
    $staged = Join-Path $project "build/$name"
    $manifest = Get-Content -LiteralPath (Join-Path $staged 'manifest.json') -Encoding UTF8 -Raw | ConvertFrom-Json
    $archive = Join-Path $releaseDir "$name-$($manifest.Version).zip"
    Compress-Archive -LiteralPath $staged -DestinationPath $archive -Force
    Get-Item -LiteralPath $archive
}
