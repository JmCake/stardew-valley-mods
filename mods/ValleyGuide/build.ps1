param(
    [Parameter(Mandatory)][string]$GameDir,
    [string]$OutputDir = (Join-Path $PSScriptRoot 'build/ValleyGuide')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$names = @('Stardew Valley','StardewModdingAPI','StardewValley.GameData','MonoGame.Framework','xTile','BmFont','Microsoft.Win32.Primitives','netstandard','mscorlib')
foreach ($dll in (Get-ChildItem -LiteralPath $GameDir -Filter '*.dll' -File)) {
    if (($dll.BaseName -like 'System.*' -and $dll.BaseName -notlike '*.Native') -or $dll.BaseName -in $names) {
        $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName))
    }
}
foreach ($name in @('0Harmony', 'SMAPI.Toolkit.CoreInterfaces')) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $GameDir "smapi-internal/$name.dll")))
}
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($source in (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File)) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($source.FullName), $null, $source.Name))
}
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opts = $opts.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ValleyGuide',$trees,$refs,$opts)
$buffer = [IO.MemoryStream]::new()
try {
    $result = $compilation.Emit($buffer)
    if (!$result.Success) { throw (($result.Diagnostics | ForEach-Object ToString) -join [Environment]::NewLine) }
    [IO.Directory]::CreateDirectory($OutputDir) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $OutputDir 'ValleyGuide.dll'),$buffer.ToArray())
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Destination $OutputDir -Force
    $wiki = Join-Path $PSScriptRoot 'assets/wiki-zh.zip'
    if (Test-Path -LiteralPath $wiki -PathType Leaf) {
        Copy-Item -LiteralPath $wiki,(Join-Path $PSScriptRoot 'BOOK-SOURCES.md') -Destination $OutputDir -Force
    }
} finally {
    $buffer.Dispose()
}
