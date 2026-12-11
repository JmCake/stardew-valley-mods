param(
    [Parameter(Mandatory)][string]$GameDir,
    [string]$OutputDir = (Join-Path $PSScriptRoot 'build\ValleyMapAndHud')
)
$ErrorActionPreference = 'Stop'

function Read-Translations([string]$Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        return Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
    }
    return [ordered]@{}
}

function New-TranslationClass([string]$Namespace, [System.Collections.IDictionary]$Translations, [string]$Prefix) {
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('using StardewModdingAPI;')
    $lines.Add("namespace $Namespace;")
    $lines.Add('internal static class I18n')
    $lines.Add('{')
    $lines.Add('    private static ITranslationHelper translations = null!;')
    $lines.Add('    public static void Init(ITranslationHelper helper) => translations = helper;')
    $lines.Add('    public static Translation GetByKey(string key) => translations.Get("' + $Prefix + '" + key);')
    foreach ($item in $Translations.GetEnumerator()) {
        $parts = @($item.Key -split '\.' | ForEach-Object {
            $words = @($_ -split '[-_\s]+' | Where-Object Length -gt 0)
            ($words | ForEach-Object { $_.Substring(0,1).ToUpperInvariant() + $_.Substring(1) }) -join ''
        })
        $name = $parts -join '_'
        if ($name -notmatch '^[A-Za-z_]\w*$') { continue }
        $tokens = @([regex]::Matches($item.Value, '\{\{\s*([A-Za-z_]\w*)\s*\}\}') | ForEach-Object {
            $_.Groups[1].Value
        } | Select-Object -Unique)
        $parameters = ($tokens | ForEach-Object { "object? @$_" }) -join ', '
        $key = '"' + $Prefix + $item.Key + '"'
        $argument = if ($tokens.Count) { ', new { ' + (($tokens | ForEach-Object { "@$_" }) -join ', ') + ' }' } else { '' }
        $lines.Add("    public static string $name($parameters) => translations.Get($key$argument);")
    }
    $lines.Add('}')
    return $lines -join [Environment]::NewLine
}

$map = Join-Path $PSScriptRoot 'upstream\stardew-valley-mods-npc-map-locations-3.5.2\NPCMapLocations'
$hud = Join-Path $PSScriptRoot 'upstream\UIInfoSuite2-2.3.7\UIInfoSuite2'
$mapTranslations = Join-Path $map 'i18n'
$hudTranslations = Join-Path $hud 'i18n'

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$coreNames = @('Stardew Valley','StardewModdingAPI','StardewValley.GameData','MonoGame.Framework','xTile','BmFont','CPExtBmFont','netstandard','mscorlib')
foreach ($dll in (Get-ChildItem -LiteralPath $GameDir -Filter '*.dll' -File)) {
    if ($dll.BaseName -in $coreNames -or ($dll.BaseName -like 'System.*' -and $dll.BaseName -notlike '*.Native')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName))
    }
}
foreach ($name in @('0Harmony','SMAPI.Toolkit.CoreInterfaces','Newtonsoft.Json')) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $GameDir "smapi-internal/$name.dll")))
}

$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$sourceDir = Join-Path $PSScriptRoot 'src'
foreach ($source in (Get-ChildItem -LiteralPath $sourceDir -Filter '*.cs' -File -Recurse)) {
    $relative = [IO.Path]::GetRelativePath($PSScriptRoot,$source.FullName)
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($source.FullName), $null, $relative))
}
foreach ($module in @(
    @{ Namespace = 'NPCMapLocations'; Path = $mapTranslations; Prefix = '' },
    @{ Namespace = 'UIInfoSuite2'; Path = $hudTranslations; Prefix = 'hud.' }
)) {
    $localized = New-TranslationClass $module.Namespace (Read-Translations (Join-Path $module.Path 'default.json')) $module.Prefix
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($localized, $null, "$($module.Namespace).I18n.g.cs"))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$options = $options.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ValleyMapAndHud',$trees,$references,$options)
$buffer = [IO.MemoryStream]::new()
try {
    $result = $compilation.Emit($buffer)
    if (!$result.Success) {
        throw (($result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine)
    }
    $null = [IO.Directory]::CreateDirectory($OutputDir)
    [IO.File]::WriteAllBytes((Join-Path $OutputDir 'ValleyMapAndHud.dll'),$buffer.ToArray())
} finally {
    $buffer.Dispose()
}

$assetDir = Join-Path $OutputDir 'assets'
$null = [IO.Directory]::CreateDirectory($assetDir)
foreach ($project in $map,$hud) {
    Get-ChildItem -LiteralPath (Join-Path $project 'assets') | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $assetDir -Recurse -Force
    }
}
$localesDir = Join-Path $OutputDir 'i18n'
$null = [IO.Directory]::CreateDirectory($localesDir)
$localeNames = Get-ChildItem -LiteralPath $mapTranslations,$hudTranslations -Filter '*.json' -File | Select-Object -ExpandProperty Name -Unique
foreach ($locale in $localeNames) {
    $merged = Read-Translations (Join-Path $mapTranslations $locale)
    $ui = Read-Translations (Join-Path $hudTranslations $locale)
    foreach ($entry in $ui.GetEnumerator()) {
        $merged['hud.' + $entry.Key] = $entry.Value
    }
    $merged | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $localesDir $locale) -Encoding utf8
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Destination $OutputDir -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'THIRD-PARTY.md') -Destination $OutputDir -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'upstream\stardew-valley-mods-npc-map-locations-3.5.2\LICENSE.md') -Destination (Join-Path $OutputDir 'NPCMapLocations-LICENSE.md') -Force
Get-Item -LiteralPath (Join-Path $OutputDir 'ValleyMapAndHud.dll') | Select-Object FullName,Length
