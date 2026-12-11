param(
    [Parameter(Mandatory)][string]$ProbeFile,
    [Parameter(Mandatory)][string[]]$ProbeArgs,
    [Parameter(Mandatory)][string]$GameDir,
    [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$root = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('ValleyProbe-' + [Guid]::NewGuid().ToString('N')))).FullName
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $names = 'Stardew Valley','StardewModdingAPI','StardewValley.GameData','MonoGame.Framework','xTile','BmFont','netstandard','mscorlib'
    foreach ($dll in Get-ChildItem -LiteralPath $GameDir -File -Filter '*.dll') {
        if ($dll.BaseName -in $names -or ($dll.BaseName -like 'System.*' -and $dll.BaseName -notlike '*.Native')) {
            $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName))
        }
    }
    foreach ($name in '0Harmony','SMAPI.Toolkit.CoreInterfaces','Newtonsoft.Json') {
        $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $GameDir "smapi-internal/$name.dll")))
    }
    $source = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $ProbeFile).Path)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source))
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $program = Join-Path $root 'OfflineProbe.dll'
    $compiled = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('OfflineProbe',$trees,$refs,$options)
    $stream = [IO.File]::Create($program)
    try {
        $result = $compiled.Emit($stream)
        if (!$result.Success) {
            throw (($result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine)
        }
    } finally { $stream.Dispose() }
    '{"runtimeOptions":{"tfm":"net6.0","rollForward":"LatestPatch","framework":{"name":"Microsoft.NETCore.App","version":"6.0.0"},"configProperties":{"System.Runtime.TieredCompilation":false}}}' |
        Set-Content -LiteralPath (Join-Path $root 'OfflineProbe.runtimeconfig.json') -Encoding utf8

    & $Dotnet $program $GameDir @ProbeArgs
    if ($LASTEXITCODE -ne 0) { throw 'The command-line integration test did not pass.' }
} finally {
    $temp = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\') + '\'
    $target = (Resolve-Path -LiteralPath $root).Path
    if ($target.StartsWith($temp + 'ValleyProbe-',[StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}
