param(
    [Parameter(Mandatory)][string]$GameDir,
    [string]$Dotnet = 'dotnet',
    [string]$PackageDir = (Join-Path $PSScriptRoot 'build/ValleyMapAndHud')
)

$ErrorActionPreference = 'Stop'
$temporary = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
$root = [IO.Directory]::CreateDirectory((Join-Path $temporary ('ValleyOffline-' + [Guid]::NewGuid().ToString('N')))).FullName
try {
    $package = Join-Path $root 'ValleyMapAndHud'
    Copy-Item -LiteralPath $PackageDir -Destination $package -Recurse
    '{"MenuKey":"Tab","MinimapToggleKey":"OemPipe","TooltipKey":"Space"}' |
        Set-Content -LiteralPath (Join-Path $package 'config.json') -Encoding utf8
    '{"OpenCalendarKeybind":"B","OpenQuestBoardKeybind":"H","ShowOneRange":"LeftControl"}' |
        Set-Content -LiteralPath (Join-Path $package 'hud-config.json') -Encoding utf8
    $runner = Join-Path $PSScriptRoot '../../scripts/run-offline.ps1'
    & $runner -GameDir $GameDir -Dotnet $Dotnet -ProbeFile (Join-Path $PSScriptRoot 'tests/OfflineProbe.cs') -ProbeArgs @($package)
} finally {
    if ((Resolve-Path -LiteralPath $root).Path -ieq $root -and [IO.Path]::GetDirectoryName($root) -ieq $temporary) {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
